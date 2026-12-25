using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Purchasing.Contracts;
using Avila.Platform.Approvals;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Numbering;
using Avila.Platform.Outbox;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Avila.Modules.Purchasing;

public sealed class PurchasingModule : IPurchasingModule
{
    private const string ApprovalType = ApprovalTypes.PurchasingPurchaseOrder;
    private readonly IInventoryModule _inventory;
    private readonly IBillingModule _billing;

    public PurchasingModule(IInventoryModule inventory, IBillingModule billing)
    {
        _inventory = inventory;
        _billing = billing;
    }

    public async Task<SupplierDto> CreateSupplierAsync(
        IUnitOfWork unitOfWork,
        CreateSupplierCommand command,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.Code) || string.IsNullOrWhiteSpace(command.Name)
            || string.IsNullOrWhiteSpace(command.TaxId))
        {
            throw new DomainException("PURCHASING_SUPPLIER_INVALID");
        }

        var currency = PurchasingMath.NormalizeCurrency(command.Currency);
        await using var context = Context(unitOfWork);
        var duplicate = await context.Suppliers.AnyAsync(
            x => x.TenantId == unitOfWork.TenantId
                 && (x.Code == command.Code.Trim() || x.TaxId == command.TaxId.Trim()),
            cancellationToken);
        if (duplicate)
        {
            throw new DomainException("PURCHASING_SUPPLIER_DUPLICATED");
        }

        var supplier = new SupplierProfile
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            Code = command.Code.Trim(),
            Name = command.Name.Trim(),
            TaxId = command.TaxId.Trim(),
            Currency = currency,
            PaymentTerms = command.PaymentTerms?.Trim()
        };
        context.Suppliers.Add(supplier);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(supplier);
    }

    public async Task<PurchaseOrderDto> CreatePurchaseOrderAsync(
        IUnitOfWork unitOfWork,
        CreatePurchaseOrderCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty || command.SupplierId == Guid.Empty)
        {
            throw new DomainException("PURCHASING_ORDER_KEYS_REQUIRED");
        }

        if (command.Lines is null || command.Lines.Count == 0)
        {
            throw new DomainException("PURCHASING_ORDER_LINES_INVALID");
        }

        var currency = PurchasingMath.NormalizeCurrency(command.Currency);
        if (command.OrderDate == default || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("PURCHASING_ORDER_INPUT_INVALID");
        }

        ValidateSource(command.SourceType, command.SourceId, command.IdempotencyKey);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.PurchasingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "purchasing.purchase_order.create",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                command.SupplierId,
                currency,
                command.OrderDate,
                command.Lines,
                command.SourceType,
                command.SourceId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<PurchaseOrderDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"purchase-order|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        var existing = await FindPurchaseOrderBySourceAsync(unitOfWork, command, cancellationToken);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
            return existing;
        }

        await using var context = Context(unitOfWork);
        var supplier = await context.Suppliers.SingleOrDefaultAsync(
            x => x.TenantId == unitOfWork.TenantId
                 && x.Id == command.SupplierId
                 && x.IsActive,
            cancellationToken) ?? throw new DomainException("PURCHASING_SUPPLIER_NOT_FOUND");
        if (!string.Equals(supplier.Currency, currency, StringComparison.Ordinal))
        {
            throw new DomainException("PURCHASING_SUPPLIER_CURRENCY_MISMATCH");
        }

        var lineNumbers = command.Lines.Select(x => x.LineNumber).ToList();
        if (lineNumbers.Distinct().Count() != lineNumbers.Count
            || lineNumbers.Any(x => x <= 0)
            || command.Lines.Any(x => x.ItemId == Guid.Empty))
        {
            throw new DomainException("PURCHASING_ORDER_LINES_INVALID");
        }

        var poId = Guid.NewGuid();
        var lineEntities = new List<PurchaseOrderLine>();
        var taxLines = new List<TaxCalculationLineInput>();
        foreach (var line in command.Lines)
        {
            if (string.IsNullOrWhiteSpace(line.Description) || line.Description.Trim().Length > 240)
            {
                throw new DomainException("PURCHASING_ORDER_DESCRIPTION_INVALID");
            }

            if (line.Taxes is null || line.Taxes.Count == 0)
            {
                throw new DomainException("PURCHASING_TAX_SELECTION_REQUIRED");
            }

            var item = await _inventory.GetItemAsync(unitOfWork, line.ItemId, cancellationToken)
                ?? throw new DomainException("PURCHASING_ITEM_NOT_FOUND");
            if (item.IsService)
            {
                throw new DomainException("PURCHASING_SERVICE_ITEM_NOT_SUPPORTED");
            }

            var conversionFactor = 1m;
            if (line.UnitOfMeasureId.HasValue
                && item.UnitOfMeasureId.HasValue
                && line.UnitOfMeasureId.Value != item.UnitOfMeasureId.Value)
            {
                conversionFactor = await _inventory.ConvertQuantityAsync(
                    unitOfWork,
                    line.UnitOfMeasureId.Value,
                    item.UnitOfMeasureId.Value,
                    1m,
                    cancellationToken);
            }

            var quantity = PurchasingMath.NormalizeQuantity(line.Quantity);
            var unitCost = PurchasingMath.NormalizeAmount(line.UnitCost);
            var discount = PurchasingMath.NormalizeAmount(line.DiscountAmount);
            var lineId = Guid.NewGuid();
            lineEntities.Add(new PurchaseOrderLine
            {
                Id = lineId,
                TenantId = unitOfWork.TenantId,
                PurchaseOrderId = poId,
                LineNumber = line.LineNumber,
                ItemId = line.ItemId,
                Description = line.Description.Trim(),
                Quantity = quantity,
                UnitOfMeasureId = line.UnitOfMeasureId,
                ConversionFactor = conversionFactor,
                UnitCost = unitCost,
                DiscountAmount = discount,
                CategoryCode = NormalizeCategory(line.CategoryCode)
            });
            taxLines.Add(new TaxCalculationLineInput(
                line.LineNumber,
                line.Description.Trim(),
                quantity,
                unitCost,
                discount,
                NormalizeCategory(line.CategoryCode),
                line.Taxes.Select(x => new TaxRuleSelection(
                    NormalizeCode(x.TaxType),
                    NormalizeCode(x.TaxCode))).ToList()));
        }

        var taxSnapshot = await _billing.CreateTaxSnapshotAsync(
            unitOfWork,
            new CreateTaxSnapshotCommand(
                "purchase_order",
                poId,
                currency,
                command.OrderDate,
                taxLines,
                $"po-tax:{poId:D}",
                command.CorrelationId),
            actor,
            cancellationToken);
        var taxByLine = taxSnapshot.Lines.ToDictionary(x => x.LineNumber);
        foreach (var line in lineEntities)
        {
            var taxLine = taxByLine[line.LineNumber];
            line.LineTotal = taxLine.BaseAmount;
            line.NetUnitCost = PurchasingMath.BaseUnitCost(line.LineTotal, line.Quantity);
        }

        var number = await DocumentNumberService.ReserveAsync(
            unitOfWork,
            DocumentScope.Company(command.CompanyId),
            "purchase_order",
            "PO",
            cancellationToken);
        var order = new PurchaseOrder
        {
            Id = poId,
            TenantId = unitOfWork.TenantId,
            CompanyId = command.CompanyId,
            SupplierId = command.SupplierId,
            Number = number,
            Currency = currency,
            OrderDate = command.OrderDate,
            Subtotal = taxSnapshot.Subtotal,
            TaxTotal = taxSnapshot.TaxTotal,
            Total = taxSnapshot.Total,
            TaxSnapshotId = taxSnapshot.Id,
            RequestedBy = actor.UserId,
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            CorrelationId = command.CorrelationId.Trim()
        };
        var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
        // DEC-026: approval rules are matched by the order currency. Absence of a
        // rule preserves this module's existing opt-in approval semantics; only
        // quote discounts are authorized to fail closed.
        var evaluation = await approvals.EvaluateAsync(
            unitOfWork,
            ApprovalType,
            order.Total,
            currency,
            cancellationToken);
        if (evaluation == ApprovalEvaluation.Required)
        {
            order.Status = "pending_approval";
            order.ApprovalRequestId = await approvals.RequestAsync(
                unitOfWork,
                actor,
                ApprovalType,
                order.Id,
                order.Total,
                currency,
                $"Purchase order {number}",
                cancellationToken);
        }
        else
        {
            order.Status = "approved";
            order.ApprovedBy = actor.UserId;
            order.ApprovedAt = DateTimeOffset.UtcNow;
        }

        order.Lines = lineEntities;
        context.PurchaseOrders.Add(order);
        await context.SaveChangesAsync(cancellationToken);

        var dto = ToDto(order);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "purchasing.purchase_order.created",
            "purchase_order",
            order.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "purchasing.purchase-order.created",
            new { purchaseOrder = dto },
            command.CorrelationId,
            cancellationToken);
        if (order.Status == "approved")
        {
            await new OutboxWriter().EnqueueAsync(
                unitOfWork,
                "purchasing.purchase-order.approved",
                new { purchaseOrder = dto },
                command.CorrelationId,
                cancellationToken);
        }

        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<PurchaseOrderDto> DecidePurchaseOrderAsync(
        IUnitOfWork unitOfWork,
        DecidePurchaseOrderCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.Reason)
            || string.IsNullOrWhiteSpace(command.CorrelationId)
            || string.IsNullOrWhiteSpace(command.IdempotencyKey))
        {
            throw new DomainException("PURCHASING_APPROVAL_INPUT_INVALID");
        }

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "purchasing.purchase_order.decide",
            IdempotencyService.HashRequest(new
            {
                command.PurchaseOrderId,
                command.Approve,
                command.Reason
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<PurchaseOrderDto>(lease);
        }

        await using var context = Context(unitOfWork);
        var order = await context.PurchaseOrders
            .FromSqlInterpolated(
                $"""
                 SELECT *
                 FROM purchasing.purchase_orders
                 WHERE id = {command.PurchaseOrderId}
                   AND tenant_id = {unitOfWork.TenantId}
                 FOR UPDATE
                 """)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("PURCHASING_ORDER_NOT_FOUND");
        await context.Entry(order).Collection(x => x.Lines).LoadAsync(cancellationToken);
        if (order.Status != "pending_approval" || !order.ApprovalRequestId.HasValue)
        {
            throw new DomainException("PURCHASING_ORDER_NOT_PENDING_APPROVAL");
        }

        var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
        await approvals.DecideAsync(
            unitOfWork,
            actor,
            order.ApprovalRequestId.Value,
            command.Approve,
            command.Reason.Trim(),
            cancellationToken);
        order.Status = command.Approve ? "approved" : "rejected";
        order.ApprovedBy = command.Approve ? actor.UserId : null;
        order.ApprovedAt = command.Approve ? DateTimeOffset.UtcNow : null;
        order.Version++;
        await context.SaveChangesAsync(cancellationToken);

        var dto = ToDto(order);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            command.Approve
                ? "purchasing.purchase_order.approved"
                : "purchasing.purchase_order.rejected",
            "purchase_order",
            order.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            command.Approve
                ? "purchasing.purchase-order.approved"
                : "purchasing.purchase-order.rejected",
            new { purchaseOrder = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<GoodsReceiptDto> PostGoodsReceiptAsync(
        IUnitOfWork unitOfWork,
        CreateGoodsReceiptCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.PurchaseOrderId == Guid.Empty || command.WarehouseId == Guid.Empty
            || command.BusinessDate == default || command.Lines is null || command.Lines.Count == 0)
        {
            throw new DomainException("PURCHASING_RECEIPT_INVALID");
        }

        ValidateSource(command.SourceType, command.SourceId, command.IdempotencyKey);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.PurchasingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "purchasing.goods_receipt.post",
            IdempotencyService.HashRequest(new
            {
                command.PurchaseOrderId,
                command.WarehouseId,
                command.BusinessDate,
                command.Lines,
                command.SourceType,
                command.SourceId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<GoodsReceiptDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"goods-receipt|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        var existing = await FindGoodsReceiptBySourceAsync(unitOfWork, command, cancellationToken);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
            return existing;
        }

        await LockPurchaseOrderAsync(unitOfWork, command.PurchaseOrderId, cancellationToken);
        await using var context = Context(unitOfWork);
        var order = await context.PurchaseOrders
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == command.PurchaseOrderId,
                cancellationToken)
            ?? throw new DomainException("PURCHASING_ORDER_NOT_FOUND");
        if (order.Status is not ("approved" or "partially_received"))
        {
            throw new DomainException("PURCHASING_ORDER_NOT_RECEIVABLE");
        }

        if (command.Lines.Select(x => x.PurchaseOrderLineId).Distinct().Count() != command.Lines.Count)
        {
            throw new DomainException("PURCHASING_RECEIPT_DUPLICATED_LINE");
        }

        var receiptId = Guid.NewGuid();
        var receiptLines = new List<GoodsReceiptLine>();
        foreach (var input in command.Lines)
        {
            var orderLine = order.Lines.SingleOrDefault(x => x.Id == input.PurchaseOrderLineId)
                ?? throw new DomainException("PURCHASING_ORDER_LINE_NOT_FOUND");
            var quantity = PurchasingMath.NormalizeQuantity(input.Quantity);
            if (orderLine.ReceivedQuantity + quantity > orderLine.Quantity)
            {
                throw new DomainException("PURCHASING_OVER_RECEIPT");
            }

            var baseQuantity = PurchasingMath.BaseQuantity(quantity, orderLine.ConversionFactor);
            var totalCost = PurchasingMath.LineTotal(quantity, orderLine.NetUnitCost);
            var baseUnitCost = PurchasingMath.BaseUnitCost(totalCost, baseQuantity);
            var receiptLineId = Guid.NewGuid();
            var movement = await _inventory.ReceiveStockAsync(
                unitOfWork,
                new StockReceiptCommand(
                    command.WarehouseId,
                    orderLine.ItemId,
                    baseQuantity,
                    baseUnitCost,
                    order.Currency,
                    "purchase_receipt",
                    receiptId,
                    receiptLineId,
                    $"grn:{receiptId:D}:{receiptLineId:D}",
                    command.CorrelationId,
                    command.BusinessDate,
                    input.LotId),
                cancellationToken);
            orderLine.ReceivedQuantity += quantity;
            orderLine.Version++;
            receiptLines.Add(new GoodsReceiptLine
            {
                Id = receiptLineId,
                TenantId = unitOfWork.TenantId,
                GoodsReceiptId = receiptId,
                PurchaseOrderLineId = orderLine.Id,
                ItemId = orderLine.ItemId,
                LotId = input.LotId,
                Quantity = quantity,
                BaseQuantity = baseQuantity,
                UnitOfMeasureId = orderLine.UnitOfMeasureId,
                ConversionFactor = orderLine.ConversionFactor,
                UnitCost = orderLine.NetUnitCost,
                BaseUnitCost = baseUnitCost,
                TotalCost = totalCost,
                StockTotalCost = movement.TotalCost
            });
        }

        order.Status = order.Lines.All(x => x.ReceivedQuantity >= x.Quantity)
            ? "received"
            : "partially_received";
        order.Version++;
        var number = await DocumentNumberService.ReserveAsync(
            unitOfWork,
            DocumentScope.Company(order.CompanyId),
            "goods_receipt",
            "GRN",
            cancellationToken);
        var receipt = new GoodsReceipt
        {
            Id = receiptId,
            TenantId = unitOfWork.TenantId,
            PurchaseOrderId = order.Id,
            SupplierId = order.SupplierId,
            WarehouseId = command.WarehouseId,
            Number = number,
            Currency = order.Currency,
            BusinessDate = command.BusinessDate,
            TotalCost = receiptLines.Sum(x => x.TotalCost),
            ReceivedBy = actor.UserId,
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            CorrelationId = command.CorrelationId.Trim(),
            Lines = receiptLines
        };
        context.GoodsReceipts.Add(receipt);
        await context.SaveChangesAsync(cancellationToken);

        var dto = ToDto(receipt);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "purchasing.goods_receipt.posted",
            "goods_receipt",
            receipt.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "purchasing.goods-receipt.posted",
            new
            {
                receipt = dto,
                apHook = new
                {
                    supplierId = receipt.SupplierId,
                    purchaseOrderId = receipt.PurchaseOrderId,
                    amount = receipt.TotalCost,
                    receipt.Currency
                },
                costing = receiptLines.Select(x => new
                {
                    x.ItemId,
                    x.LotId,
                    x.BaseQuantity,
                    x.BaseUnitCost,
                    x.StockTotalCost
                })
            },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<PurchaseReturnDto> PostPurchaseReturnAsync(
        IUnitOfWork unitOfWork,
        CreatePurchaseReturnCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.PurchaseOrderId == Guid.Empty || command.WarehouseId == Guid.Empty
            || command.BusinessDate == default || command.Lines is null || command.Lines.Count == 0)
        {
            throw new DomainException("PURCHASING_RETURN_INVALID");
        }

        ValidateSource(command.SourceType, command.SourceId, command.IdempotencyKey);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.PurchasingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "purchasing.purchase_return.post",
            IdempotencyService.HashRequest(new
            {
                command.PurchaseOrderId,
                command.WarehouseId,
                command.BusinessDate,
                command.Lines,
                command.SourceType,
                command.SourceId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<PurchaseReturnDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"purchase-return|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        var existing = await FindPurchaseReturnBySourceAsync(unitOfWork, command, cancellationToken);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
            return existing;
        }

        await LockPurchaseOrderAsync(unitOfWork, command.PurchaseOrderId, cancellationToken);
        await using var context = Context(unitOfWork);
        var order = await context.PurchaseOrders
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == command.PurchaseOrderId,
                cancellationToken)
            ?? throw new DomainException("PURCHASING_ORDER_NOT_FOUND");
        if (command.Lines.Select(x => x.GoodsReceiptLineId).Distinct().Count() != command.Lines.Count)
        {
            throw new DomainException("PURCHASING_RETURN_DUPLICATED_LINE");
        }

        var returnId = Guid.NewGuid();
        var returnLines = new List<PurchaseReturnLine>();
        foreach (var input in command.Lines)
        {
            var receiptLine = await context.GoodsReceiptLines
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.Id == input.GoodsReceiptLineId,
                    cancellationToken)
                ?? throw new DomainException("PURCHASING_RECEIPT_LINE_NOT_FOUND");
            var sourceReceipt = await context.GoodsReceipts
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.Id == receiptLine.GoodsReceiptId,
                    cancellationToken)
                ?? throw new DomainException("PURCHASING_RECEIPT_NOT_FOUND");
            if (sourceReceipt.PurchaseOrderId != order.Id
                || sourceReceipt.WarehouseId != command.WarehouseId)
            {
                throw new DomainException("PURCHASING_RETURN_SOURCE_MISMATCH");
            }

            var quantity = PurchasingMath.NormalizeQuantity(input.Quantity);
            if (receiptLine.ReturnedQuantity + quantity > receiptLine.Quantity)
            {
                throw new DomainException("PURCHASING_OVER_RETURN");
            }

            var baseQuantity = PurchasingMath.BaseQuantity(quantity, receiptLine.ConversionFactor);
            var returnLineId = Guid.NewGuid();
            await _inventory.IssueStockAsync(
                unitOfWork,
                new StockIssueCommand(
                    command.WarehouseId,
                    receiptLine.ItemId,
                    baseQuantity,
                    "purchase_return",
                    returnId,
                    returnLineId,
                    $"return:{returnId:D}:{returnLineId:D}",
                    command.CorrelationId,
                    command.BusinessDate,
                    receiptLine.LotId),
                cancellationToken);
            receiptLine.ReturnedQuantity += quantity;
            receiptLine.Version++;
            var orderLine = order.Lines.SingleOrDefault(x => x.Id == receiptLine.PurchaseOrderLineId);
            if (orderLine is not null)
            {
                orderLine.ReturnedQuantity += quantity;
                orderLine.Version++;
            }

            returnLines.Add(new PurchaseReturnLine
            {
                Id = returnLineId,
                TenantId = unitOfWork.TenantId,
                PurchaseReturnId = returnId,
                GoodsReceiptLineId = receiptLine.Id,
                ItemId = receiptLine.ItemId,
                LotId = receiptLine.LotId,
                Quantity = quantity,
                BaseQuantity = baseQuantity,
                UnitCost = receiptLine.UnitCost,
                TotalCost = PurchasingMath.LineTotal(quantity, receiptLine.UnitCost)
            });
        }

        var number = await DocumentNumberService.ReserveAsync(
            unitOfWork,
            DocumentScope.Company(order.CompanyId),
            "purchase_return",
            "PR",
            cancellationToken);
        var purchaseReturn = new PurchaseReturn
        {
            Id = returnId,
            TenantId = unitOfWork.TenantId,
            PurchaseOrderId = order.Id,
            SupplierId = order.SupplierId,
            WarehouseId = command.WarehouseId,
            Number = number,
            Currency = order.Currency,
            BusinessDate = command.BusinessDate,
            TotalCost = returnLines.Sum(x => x.TotalCost),
            RequestedBy = actor.UserId,
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            CorrelationId = command.CorrelationId.Trim(),
            Lines = returnLines
        };
        context.PurchaseReturns.Add(purchaseReturn);
        await context.SaveChangesAsync(cancellationToken);

        var dto = ToDto(purchaseReturn);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "purchasing.purchase_return.posted",
            "purchase_return",
            purchaseReturn.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "purchasing.purchase-return.posted",
            new
            {
                purchaseReturn = dto,
                apHook = new
                {
                    supplierId = purchaseReturn.SupplierId,
                    purchaseOrderId = purchaseReturn.PurchaseOrderId,
                    amount = -purchaseReturn.TotalCost,
                    purchaseReturn.Currency
                }
            },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<PurchaseOrderDto?> GetPurchaseOrderAsync(
        IUnitOfWork unitOfWork,
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var order = await context.PurchaseOrders
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == purchaseOrderId,
                cancellationToken);
        return order is null ? null : ToDto(order);
    }

    public async Task<GoodsReceiptDto?> GetGoodsReceiptAsync(
        IUnitOfWork unitOfWork,
        Guid goodsReceiptId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var receipt = await context.GoodsReceipts
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == goodsReceiptId,
                cancellationToken);
        return receipt is null ? null : ToDto(receipt);
    }

    public async Task<PurchaseReturnDto?> GetPurchaseReturnAsync(
        IUnitOfWork unitOfWork,
        Guid purchaseReturnId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var purchaseReturn = await context.PurchaseReturns
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == purchaseReturnId,
                cancellationToken);
        return purchaseReturn is null ? null : ToDto(purchaseReturn);
    }

    private static PurchasingDbContext Context(IUnitOfWork unitOfWork)
    {
        var context = new PurchasingDbContext(
            unitOfWork.OptionsFor<PurchasingDbContext>("purchasing"));
        unitOfWork.Enlist(context);
        return context;
    }

    private static SupplierDto ToDto(SupplierProfile supplier)
        => new(
            supplier.Id,
            supplier.Code,
            supplier.Name,
            supplier.TaxId,
            supplier.Currency,
            supplier.PaymentTerms,
            supplier.IsActive,
            supplier.Version);

    private static PurchaseOrderDto ToDto(PurchaseOrder order)
        => new(
            order.Id,
            order.SupplierId,
            order.Number,
            order.Status,
            order.Currency,
            order.OrderDate,
            order.Subtotal,
            order.TaxTotal,
            order.Total,
            order.TaxSnapshotId,
            order.ApprovalRequestId,
            order.Lines.OrderBy(x => x.LineNumber).Select(x => new PurchaseOrderLineDto(
                x.Id,
                x.LineNumber,
                x.ItemId,
                x.Description,
                x.Quantity,
                x.UnitOfMeasureId,
                x.UnitCost,
                x.NetUnitCost,
                x.ConversionFactor,
                x.DiscountAmount,
                x.LineTotal,
                x.CategoryCode,
                x.ReceivedQuantity,
                x.ReturnedQuantity)).ToList());

    private static GoodsReceiptDto ToDto(GoodsReceipt receipt)
        => new(
            receipt.Id,
            receipt.PurchaseOrderId,
            receipt.SupplierId,
            receipt.WarehouseId,
            receipt.Number,
            receipt.Status,
            receipt.Currency,
            receipt.BusinessDate,
            receipt.TotalCost,
            receipt.Lines.Select(x => new GoodsReceiptLineDto(
                x.Id,
                x.PurchaseOrderLineId,
                x.ItemId,
                x.LotId,
                x.Quantity,
                x.BaseQuantity,
                x.UnitOfMeasureId,
                x.ConversionFactor,
                x.UnitCost,
                x.BaseUnitCost,
                x.TotalCost,
                x.StockTotalCost,
                x.ReturnedQuantity)).ToList());

    private static PurchaseReturnDto ToDto(PurchaseReturn purchaseReturn)
        => new(
            purchaseReturn.Id,
            purchaseReturn.PurchaseOrderId,
            purchaseReturn.SupplierId,
            purchaseReturn.WarehouseId,
            purchaseReturn.Number,
            purchaseReturn.Status,
            purchaseReturn.Currency,
            purchaseReturn.BusinessDate,
            purchaseReturn.TotalCost,
            purchaseReturn.Lines.Select(x => new PurchaseReturnLineDto(
                x.Id,
                x.GoodsReceiptLineId,
                x.ItemId,
                x.LotId,
                x.Quantity,
                x.BaseQuantity,
                x.UnitCost,
                x.TotalCost)).ToList());

    private static async Task<PurchaseOrderDto?> FindPurchaseOrderBySourceAsync(
        IUnitOfWork unitOfWork,
        CreatePurchaseOrderCommand command,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var order = await context.PurchaseOrders
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == command.SourceType.Trim()
                     && x.SourceId == command.SourceId,
                cancellationToken);
        return order is null ? null : ToDto(order);
    }

    private static async Task<GoodsReceiptDto?> FindGoodsReceiptBySourceAsync(
        IUnitOfWork unitOfWork,
        CreateGoodsReceiptCommand command,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var receipt = await context.GoodsReceipts
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == command.SourceType.Trim()
                     && x.SourceId == command.SourceId,
                cancellationToken);
        return receipt is null ? null : ToDto(receipt);
    }

    private static async Task<PurchaseReturnDto?> FindPurchaseReturnBySourceAsync(
        IUnitOfWork unitOfWork,
        CreatePurchaseReturnCommand command,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var purchaseReturn = await context.PurchaseReturns
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == command.SourceType.Trim()
                     && x.SourceId == command.SourceId,
                cancellationToken);
        return purchaseReturn is null ? null : ToDto(purchaseReturn);
    }

    private static async Task LockPurchaseOrderAsync(
        IUnitOfWork unitOfWork,
        Guid purchaseOrderId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT id
            FROM purchasing.purchase_orders
            WHERE id = @id AND tenant_id = @tenant
            FOR UPDATE
            """,
            unitOfWork.Connection,
            unitOfWork.Transaction);
        command.Parameters.AddWithValue("id", purchaseOrderId);
        command.Parameters.AddWithValue("tenant", unitOfWork.TenantId);
        if (await command.ExecuteScalarAsync(cancellationToken) is null)
        {
            throw new DomainException("PURCHASING_ORDER_NOT_FOUND");
        }
    }

    private static async Task LockSourceAsync(
        IUnitOfWork unitOfWork,
        string key,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            unitOfWork.Connection,
            unitOfWork.Transaction);
        command.Parameters.AddWithValue("key", $"{unitOfWork.TenantId:D}|{key}");
        await command.ExecuteScalarAsync(cancellationToken);
    }

    private static void ValidateSource(string? sourceType, Guid sourceId, string? idempotencyKey)
    {
        if (sourceId == Guid.Empty
            || string.IsNullOrWhiteSpace(sourceType)
            || sourceType.Trim().Length > 64
            || string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new DomainException("PURCHASING_SOURCE_INVALID");
        }
    }

    private static string NormalizeCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException("PURCHASING_TAX_CODE_INVALID");
        }

        return value.Trim().ToUpperInvariant();
    }

    private static string NormalizeCategory(string? value)
        => string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToUpperInvariant();
}
