using System.Text.Json;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Sales.Contracts;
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

namespace Avila.Modules.Sales;

public sealed class SalesOperationsModule : ISalesOperationsModule
{
    private readonly IInventoryModule _inventory;
    private readonly IBillingModule _billing;

    public SalesOperationsModule(IInventoryModule inventory, IBillingModule billing)
    {
        _inventory = inventory;
        _billing = billing;
    }

    public async Task<SalesQuoteDto> CreateQuoteAsync(
        IUnitOfWork unitOfWork,
        CreateSalesQuoteCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty
            || command.PartyId == Guid.Empty
            || command.WarehouseId == Guid.Empty
            || command.TaxPoint == default
            || command.Lines is null
            || command.Lines.Count == 0
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("SALES_QUOTE_INVALID");
        }

        var currency = SalesMath.NormalizeCurrency(command.Currency);
        var lines = command.Lines
            .OrderBy(x => x.LineNumber)
            .Select(x => (
                input: x,
                quantity: SalesMath.NormalizeQuantity(x.Quantity),
                discount: SalesMath.NormalizeDiscount(x.DiscountAmount)))
            .ToList();
        if (lines.Select(x => x.input.LineNumber).Distinct().Count() != lines.Count)
        {
            throw new DomainException("SALES_QUOTE_LINE_DUPLICATED");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.SalesQuoteCreate,
            AccessScopeRef.Company(command.CompanyId),
            command.CorrelationId,
            cancellationToken);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "sales.quote.create",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                command.PartyId,
                command.WarehouseId,
                currency,
                command.TaxPoint,
                lines = lines.Select(x => new
                {
                    x.input.LineNumber,
                    x.input.ItemId,
                    x.input.Description,
                    x.quantity,
                    x.discount,
                    x.input.CategoryCode,
                    x.input.Taxes
                })
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<SalesQuoteDto>(lease);
        }

        var itemIds = lines.Select(x => x.input.ItemId).Distinct().ToList();
        var items = new Dictionary<Guid, ItemDto>();
        foreach (var itemId in itemIds)
        {
            items[itemId] = await _inventory.GetItemAsync(unitOfWork, itemId, cancellationToken)
                ?? throw new DomainException("SALES_ITEM_NOT_FOUND");
        }

        var priceResolutions = await ResolvePriceListsAsync(
            unitOfWork,
            command.CompanyId,
            command.PartyId,
            currency,
            command.TaxPoint,
            itemIds,
            cancellationToken);
        var resolvedLines = lines.Select(line =>
        {
            var item = items[line.input.ItemId];
            var resolution = priceResolutions.GetValueOrDefault(line.input.ItemId);
            var unitPrice = SalesMath.NormalizeUnitPrice(resolution?.UnitPrice ?? item.UnitPrice);
            if (line.discount > Money.Round(line.quantity * unitPrice, SalesMath.MoneyScale))
            {
                throw new DomainException("SALES_DISCOUNT_EXCEEDS_LINE");
            }

            return (input: line.input, quantity: line.quantity, discount: line.discount, unitPrice, priceListId: resolution?.PriceListId);
        }).ToList();

        var calculation = await _billing.CalculateTaxAsync(
            unitOfWork,
            new CalculateTaxCommand(
                currency,
                command.TaxPoint,
                resolvedLines.Select(x => CalculationLine(
                    x.input.LineNumber,
                    x.input.Description,
                    x.quantity,
                    x.unitPrice,
                    x.discount,
                    x.input.CategoryCode,
                    x.input.Taxes)).ToList()),
            cancellationToken);
        var calculatedByLine = calculation.Lines.ToDictionary(x => x.LineNumber);

        var quoteId = Guid.NewGuid();
        var discountTotal = resolvedLines.Sum(x => x.discount);
        Guid? approvalRequestId = null;
        if (discountTotal > 0m
            && !RolePermissions.Allows(actor.Role, Permissions.AdministrationApprovalManage))
        {
            var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
            var evaluation = await approvals.EvaluateAsync(
                unitOfWork,
                SalesApprovalTypes.QuoteDiscount,
                discountTotal,
                currency,
                cancellationToken);
            if (evaluation == ApprovalEvaluation.RuleMissing)
            {
                // DEC-026: without an explicit rule for the quote currency the
                // discount cannot be evaluated, so fail closed instead of
                // applying it or guessing a threshold from another currency.
                throw new DomainException("SALES_DISCOUNT_POLICY_NOT_CONFIGURED");
            }

            if (evaluation == ApprovalEvaluation.Required)
            {
                approvalRequestId = await approvals.RequestAsync(
                    unitOfWork,
                    actor,
                    SalesApprovalTypes.QuoteDiscount,
                    quoteId,
                    discountTotal,
                    currency,
                    "Discount above configured threshold",
                    cancellationToken);
            }
        }

        var quoteNumber = await DocumentNumberService.ReserveAsync(
            unitOfWork,
            DocumentScope.Company(command.CompanyId),
            "quote",
            "Q",
            cancellationToken);
        var quote = new Quote
        {
            Id = quoteId,
            TenantId = unitOfWork.TenantId,
            CompanyId = command.CompanyId,
            PartyId = command.PartyId,
            WarehouseId = command.WarehouseId,
            Number = quoteNumber,
            Status = "draft",
            Currency = currency,
            TaxPoint = command.TaxPoint,
            TaxValidationStatus = calculation.ValidationStatus,
            Subtotal = calculation.Subtotal,
            TaxTotal = calculation.TaxTotal,
            Total = calculation.Total,
            DiscountApprovalRequestId = approvalRequestId
        };
        foreach (var line in resolvedLines)
        {
            var calculated = calculatedByLine[line.input.LineNumber];
            quote.Lines.Add(new QuoteLine
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                QuoteId = quoteId,
                ItemId = line.input.ItemId,
                Description = line.input.Description,
                Quantity = line.quantity,
                UnitPrice = line.unitPrice,
                PriceListId = line.priceListId,
                TaxRate = 0m,
                LineNumber = line.input.LineNumber,
                DiscountAmount = line.discount,
                CategoryCode = line.input.CategoryCode,
                TaxesJson = JsonSerializer.Serialize(line.input.Taxes),
                TaxTotal = calculated.TaxTotal,
                LineTotal = calculated.BaseAmount
            });
        }

        await using (var context = Context(unitOfWork))
        {
            context.Quotes.Add(quote);
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToQuoteDto(quote, approvalRequestId is null ? null : "pending");
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "sales.quote.created",
            "quote",
            quote.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "sales.quote.created",
            new { quote = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<SalesOrderDto> ConfirmOrderAsync(
        IUnitOfWork unitOfWork,
        ConfirmSalesOrderCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.QuoteId == Guid.Empty
            || command.TaxPoint == default
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("SALES_ORDER_CONFIRMATION_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.SalesOrderManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "sales.order.confirm",
            IdempotencyService.HashRequest(new { command.QuoteId, command.TaxPoint }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<SalesOrderDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"sales-quote|{command.QuoteId:D}",
            cancellationToken);
        Quote quote;
        await using (var context = Context(unitOfWork))
        {
            quote = await context.Quotes
                .Include(x => x.Lines)
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.Id == command.QuoteId,
                    cancellationToken)
                ?? throw new DomainException("SALES_QUOTE_NOT_FOUND");
        }

        if (quote.Status != "draft")
        {
            throw new DomainException("SALES_QUOTE_NOT_DRAFT");
        }

        if (quote.DiscountApprovalRequestId.HasValue)
        {
            var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
            var discountTotal = quote.Lines.Sum(x => x.DiscountAmount);
            await approvals.EnsureRequestApprovedAsync(
                unitOfWork,
                quote.DiscountApprovalRequestId.Value,
                SalesApprovalTypes.QuoteDiscount,
                discountTotal,
                quote.Currency,
                cancellationToken);
        }

        if (quote.WarehouseId is null || quote.WarehouseId == Guid.Empty)
        {
            throw new DomainException("SALES_QUOTE_WAREHOUSE_REQUIRED");
        }

        var orderId = Guid.NewGuid();
        var orderNumber = await DocumentNumberService.ReserveAsync(
            unitOfWork,
            DocumentScope.Company(quote.CompanyId),
            "order",
            "O",
            cancellationToken);
        var calculationLines = quote.Lines
            .OrderBy(x => x.LineNumber)
            .Select(line => CalculationLine(
                line.LineNumber,
                line.Description,
                line.Quantity,
                line.UnitPrice,
                line.DiscountAmount,
                line.CategoryCode,
                DeserializeTaxes(line.TaxesJson)))
            .ToList();
        var snapshot = await _billing.CreateTaxSnapshotAsync(
            unitOfWork,
            new CreateTaxSnapshotCommand(
                "sales_order",
                orderId,
                quote.Currency,
                command.TaxPoint,
                calculationLines,
                $"sales-order-tax:{orderId:N}",
                command.CorrelationId),
            actor,
            cancellationToken);
        var snapshotByLine = snapshot.Lines.ToDictionary(x => x.LineNumber);
        var orderTotal = snapshot.Total;

        await LockSourceAsync(
            unitOfWork,
            $"sales-credit|{quote.CompanyId:D}|{quote.PartyId:D}|{quote.Currency}",
            cancellationToken);
        await using (var context = Context(unitOfWork))
        {
            var profile = await context.CustomerCreditProfiles
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.CompanyId == quote.CompanyId
                         && x.PartyId == quote.PartyId
                         && x.Currency == quote.Currency,
                    cancellationToken);
            if (profile is not null)
            {
                var exposure = await context.Orders
                    .Where(x => x.TenantId == unitOfWork.TenantId
                                && x.CompanyId == quote.CompanyId
                                && x.PartyId == quote.PartyId
                                && x.Currency == quote.Currency
                                && x.Status == "confirmed")
                    .Select(x => (decimal?)x.Total)
                    .SumAsync(cancellationToken) ?? 0m;
                SalesMath.EnsureCreditLimit(exposure, orderTotal, profile.CreditLimit);
            }
        }

        var order = new Order
        {
            Id = orderId,
            TenantId = unitOfWork.TenantId,
            CompanyId = quote.CompanyId,
            PartyId = quote.PartyId,
            QuoteId = quote.Id,
            WarehouseId = quote.WarehouseId,
            Number = orderNumber,
            Status = "confirmed",
            Subtotal = snapshot.Subtotal,
            TaxTotal = snapshot.TaxTotal,
            Total = snapshot.Total,
            Currency = quote.Currency,
            TaxPoint = command.TaxPoint,
            TaxValidationStatus = snapshot.ValidationStatus,
            TaxSnapshotId = snapshot.Id
        };
        foreach (var line in quote.Lines.OrderBy(x => x.LineNumber))
        {
            var calculated = snapshotByLine[line.LineNumber];
            order.Lines.Add(new OrderLine
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                OrderId = orderId,
                ItemId = line.ItemId,
                Description = line.Description,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                PriceListId = line.PriceListId,
                TaxRate = 0m,
                LineNumber = line.LineNumber,
                DiscountAmount = line.DiscountAmount,
                CategoryCode = line.CategoryCode,
                TaxesJson = line.TaxesJson,
                TaxTotal = calculated.Taxes.Sum(x => x.TaxAmount),
                LineTotal = calculated.BaseAmount
            });
        }

        await using (var context = Context(unitOfWork))
        {
            context.Orders.Add(order);
            await context.SaveChangesAsync(cancellationToken);
        }

        var reservations = new List<OrderReservation>();
        foreach (var line in order.Lines)
        {
            var item = await _inventory.GetItemAsync(unitOfWork, line.ItemId, cancellationToken)
                ?? throw new DomainException("SALES_ITEM_NOT_FOUND");
            if (item.IsService)
            {
                continue;
            }

            var reservation = await _inventory.ReserveStockAsync(
                unitOfWork,
                new ReserveStockCommand(
                    quote.WarehouseId.Value,
                    line.ItemId,
                    line.Quantity,
                    "sales_order",
                    order.Id,
                    line.Id,
                    $"sales-order-reservation:{order.Id:N}:{line.Id:N}",
                    command.CorrelationId),
                cancellationToken);
            reservations.Add(new OrderReservation
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                OrderId = order.Id,
                OrderLineId = line.Id,
                ReservationId = reservation.Id,
                WarehouseId = quote.WarehouseId.Value,
                ItemId = line.ItemId,
                Quantity = line.Quantity,
                Status = "active"
            });
        }

        if (reservations.Count > 0)
        {
            await using var context = Context(unitOfWork);
            context.OrderReservations.AddRange(reservations);
            await context.SaveChangesAsync(cancellationToken);
        }

        await using (var context = Context(unitOfWork))
        {
            var trackedQuote = await context.Quotes.SingleAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == quote.Id,
                cancellationToken);
            trackedQuote.Status = "ordered";
            trackedQuote.Version++;
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToOrderDto(order, reservations);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "sales.order.confirmed",
            "order",
            order.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "sales.order.confirmed",
            new { order = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<SalesOrderDto> CancelOrderAsync(
        IUnitOfWork unitOfWork,
        CancelSalesOrderCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.OrderId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.Reason)
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("SALES_ORDER_CANCEL_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.SalesOrderManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "sales.order.cancel",
            IdempotencyService.HashRequest(new { command.OrderId, command.Reason }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<SalesOrderDto>(lease);
        }

        await LockSourceAsync(unitOfWork, $"sales-order|{command.OrderId:D}", cancellationToken);
        Order order;
        List<OrderReservation> reservations;
        await using (var context = Context(unitOfWork))
        {
            order = await context.Orders
                .Include(x => x.Lines)
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.Id == command.OrderId,
                    cancellationToken)
                ?? throw new DomainException("SALES_ORDER_NOT_FOUND");
            reservations = await context.OrderReservations
                .Where(x => x.TenantId == unitOfWork.TenantId && x.OrderId == order.Id)
                .ToListAsync(cancellationToken);
        }

        if (order.Status != "confirmed")
        {
            throw new DomainException("SALES_ORDER_NOT_CANCELLABLE");
        }

        foreach (var reservation in reservations.Where(x => x.Status == "active"))
        {
            await _inventory.ReleaseReservationAsync(
                unitOfWork,
                new ReleaseStockReservationCommand(
                    reservation.ReservationId,
                    $"sales-order-cancel:{order.Id:N}:{reservation.Id:N}",
                    command.CorrelationId),
                cancellationToken);
            reservation.Status = "released";
            reservation.ReleasedAt = DateTimeOffset.UtcNow;
        }

        await using (var context = Context(unitOfWork))
        {
            var trackedOrder = await context.Orders.SingleAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == order.Id,
                cancellationToken);
            trackedOrder.Status = "cancelled";
            trackedOrder.Version++;
            if (reservations.Count > 0)
            {
                context.OrderReservations.UpdateRange(reservations);
            }
            await context.SaveChangesAsync(cancellationToken);
            order.Status = trackedOrder.Status;
            order.Version = trackedOrder.Version;
        }

        var dto = ToOrderDto(order, reservations);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "sales.order.cancelled",
            "order",
            order.Id,
            before: new { Status = "confirmed" },
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "sales.order.cancelled",
            new { order = dto, reason = command.Reason.Trim() },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<CreditLimitDto> SetCreditLimitAsync(
        IUnitOfWork unitOfWork,
        SetCustomerCreditLimitCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty
            || command.PartyId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("SALES_CREDIT_LIMIT_INVALID");
        }

        var currency = SalesMath.NormalizeCurrency(command.Currency);
        var limit = SalesMath.NormalizeCreditLimit(command.CreditLimit);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.SalesCreditManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "sales.credit_limit.set",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                command.PartyId,
                currency,
                limit
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<CreditLimitDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"sales-credit|{command.CompanyId:D}|{command.PartyId:D}|{currency}",
            cancellationToken);
        CreditLimitDto dto;
        await using (var context = Context(unitOfWork))
        {
            var profile = await context.CustomerCreditProfiles
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.CompanyId == command.CompanyId
                         && x.PartyId == command.PartyId
                         && x.Currency == currency,
                    cancellationToken);
            if (profile is null)
            {
                profile = new CustomerCreditProfile
                {
                    Id = Guid.NewGuid(),
                    TenantId = unitOfWork.TenantId,
                    CompanyId = command.CompanyId,
                    PartyId = command.PartyId,
                    Currency = currency,
                    CreditLimit = limit
                };
                context.CustomerCreditProfiles.Add(profile);
            }
            else
            {
                profile.CreditLimit = limit;
                profile.UpdatedAt = DateTimeOffset.UtcNow;
                profile.Version++;
            }

            await context.SaveChangesAsync(cancellationToken);
            dto = ToCreditLimitDto(profile);
        }

        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "sales.credit_limit.updated",
            "customer_credit_profile",
            dto.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "sales.credit_limit.updated",
            new { creditLimit = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<PriceListDto> CreatePriceListAsync(
        IUnitOfWork unitOfWork,
        CreatePriceListCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.Code)
            || string.IsNullOrWhiteSpace(command.Name)
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("SALES_PRICE_LIST_INVALID");
        }

        var currency = SalesMath.NormalizeCurrency(command.Currency);
        var code = command.Code.Trim().ToUpperInvariant();
        var name = command.Name.Trim();
        if (code.Length > 32 || name.Length > 120)
        {
            throw new DomainException("SALES_PRICE_LIST_INVALID");
        }

        if (command.EffectiveFrom == default
            || (command.EffectiveTo.HasValue && command.EffectiveTo.Value <= command.EffectiveFrom))
        {
            throw new DomainException("SALES_PRICE_LIST_EFFECTIVE_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.SalesPriceManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "sales.price_list.create",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                code,
                name,
                currency,
                command.IsBase,
                command.EffectiveFrom,
                command.EffectiveTo
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<PriceListDto>(lease);
        }

        if (command.IsBase)
        {
            await LockSourceAsync(
                unitOfWork,
                $"sales-price-list-base|{command.CompanyId:D}|{currency}",
                cancellationToken);
        }

        PriceListDto dto;
        await using (var context = Context(unitOfWork))
        {
            if (await context.PriceLists.AnyAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.CompanyId == command.CompanyId
                         && x.Code == code,
                    cancellationToken))
            {
                throw new DomainException("SALES_PRICE_LIST_CODE_EXISTS");
            }

            if (command.IsBase)
            {
                var overlapQuery = context.PriceLists.Where(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.CompanyId == command.CompanyId
                         && x.Currency == currency
                         && x.IsBase);
                overlapQuery = command.EffectiveTo.HasValue
                    ? overlapQuery.Where(x => x.EffectiveFrom < command.EffectiveTo.Value
                                              && (x.EffectiveTo == null || x.EffectiveTo > command.EffectiveFrom))
                    : overlapQuery.Where(x => x.EffectiveTo == null || x.EffectiveTo > command.EffectiveFrom);
                if (await overlapQuery.AnyAsync(cancellationToken))
                {
                    throw new DomainException("SALES_PRICE_LIST_OVERLAP");
                }
            }

            var list = new PriceList
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                CompanyId = command.CompanyId,
                Code = code,
                Name = name,
                Currency = currency,
                IsBase = command.IsBase,
                EffectiveFrom = command.EffectiveFrom,
                EffectiveTo = command.EffectiveTo
            };
            context.PriceLists.Add(list);
            await context.SaveChangesAsync(cancellationToken);
            dto = ToPriceListDto(list, []);
        }

        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "sales.price_list.created",
            "price_list",
            dto.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<PriceListItemDto> SetPriceListItemAsync(
        IUnitOfWork unitOfWork,
        SetPriceListItemCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.PriceListId == Guid.Empty
            || command.ItemId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("SALES_PRICE_LIST_ITEM_INVALID");
        }

        var unitPrice = SalesMath.NormalizeUnitPrice(command.UnitPrice);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.SalesPriceManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "sales.price_list.item.set",
            IdempotencyService.HashRequest(new
            {
                command.PriceListId,
                command.ItemId,
                unitPrice
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<PriceListItemDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"sales-price-list|{command.PriceListId:D}",
            cancellationToken);
        _ = await _inventory.GetItemAsync(unitOfWork, command.ItemId, cancellationToken)
            ?? throw new DomainException("SALES_ITEM_NOT_FOUND");

        PriceListItemDto dto;
        PriceListItemDto? before = null;
        await using (var context = Context(unitOfWork))
        {
            var list = await context.PriceLists.SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == command.PriceListId,
                cancellationToken) ?? throw new DomainException("SALES_PRICE_LIST_NOT_FOUND");
            var item = await context.PriceListItems.SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.PriceListId == command.PriceListId
                     && x.ItemId == command.ItemId,
                cancellationToken);
            if (item is null)
            {
                item = new PriceListItem
                {
                    Id = Guid.NewGuid(),
                    TenantId = unitOfWork.TenantId,
                    PriceListId = command.PriceListId,
                    ItemId = command.ItemId,
                    UnitPrice = unitPrice
                };
                context.PriceListItems.Add(item);
            }
            else
            {
                before = ToPriceListItemDto(item);
                item.UnitPrice = unitPrice;
            }

            list.Version++;
            await context.SaveChangesAsync(cancellationToken);
            dto = ToPriceListItemDto(item);
        }

        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "sales.price_list.item.updated",
            "price_list_item",
            dto.Id,
            before,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<CustomerPriceListDto> AssignCustomerPriceListAsync(
        IUnitOfWork unitOfWork,
        AssignCustomerPriceListCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty
            || command.PartyId == Guid.Empty
            || command.PriceListId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("SALES_CUSTOMER_PRICE_LIST_INVALID");
        }

        var currency = SalesMath.NormalizeCurrency(command.Currency);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.SalesPriceManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "sales.customer_price_list.assign",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                command.PartyId,
                currency,
                command.PriceListId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<CustomerPriceListDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"sales-customer-price-list|{command.CompanyId:D}|{command.PartyId:D}|{currency}",
            cancellationToken);
        CustomerPriceListDto dto;
        CustomerPriceListDto? before = null;
        await using (var context = Context(unitOfWork))
        {
            _ = await context.PriceLists.AsNoTracking().SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.Id == command.PriceListId
                     && x.CompanyId == command.CompanyId
                     && x.Currency == currency,
                cancellationToken) ?? throw new DomainException("SALES_PRICE_LIST_NOT_FOUND");
            var assignment = await context.CustomerPriceLists.SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.CompanyId == command.CompanyId
                     && x.PartyId == command.PartyId
                     && x.Currency == currency,
                cancellationToken);
            if (assignment is null)
            {
                assignment = new CustomerPriceList
                {
                    Id = Guid.NewGuid(),
                    TenantId = unitOfWork.TenantId,
                    CompanyId = command.CompanyId,
                    PartyId = command.PartyId,
                    Currency = currency,
                    PriceListId = command.PriceListId
                };
                context.CustomerPriceLists.Add(assignment);
            }
            else
            {
                before = ToCustomerPriceListDto(assignment);
                assignment.PriceListId = command.PriceListId;
                assignment.Version++;
                assignment.UpdatedAt = DateTimeOffset.UtcNow;
            }

            await context.SaveChangesAsync(cancellationToken);
            dto = ToCustomerPriceListDto(assignment);
        }

        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "sales.customer_price_list.assigned",
            "customer_price_list",
            dto.Id,
            before,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<PriceListDto?> GetPriceListAsync(
        IUnitOfWork unitOfWork,
        Guid priceListId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var list = await context.PriceLists
            .AsNoTracking()
            .Include(x => x.Items)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == priceListId,
                cancellationToken);
        return list is null
            ? null
            : ToPriceListDto(list, list.Items.OrderBy(x => x.ItemId).ToList());
    }

    public async Task<CustomerPriceListDto?> GetCustomerPriceListAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        Guid partyId,
        string currency,
        CancellationToken cancellationToken = default)
    {
        var normalizedCurrency = SalesMath.NormalizeCurrency(currency);
        await using var context = Context(unitOfWork);
        var assignment = await context.CustomerPriceLists
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.CompanyId == companyId
                     && x.PartyId == partyId
                     && x.Currency == normalizedCurrency,
                cancellationToken);
        return assignment is null ? null : ToCustomerPriceListDto(assignment);
    }

    public async Task<DiscountPolicyDto> ConfigureDiscountPolicyAsync(
        IUnitOfWork unitOfWork,
        ConfigureDiscountPolicyCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("SALES_DISCOUNT_POLICY_INVALID");
        }

        var currency = SalesMath.NormalizeCurrency(command.Currency);
        if (command.ThresholdAmount < 0m)
        {
            throw new DomainException("SALES_DISCOUNT_POLICY_INVALID");
        }

        var threshold = Money.Round(command.ThresholdAmount, SalesMath.MoneyScale);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AdministrationApprovalManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "sales.discount_policy.configure",
            IdempotencyService.HashRequest(new { currency, threshold }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<DiscountPolicyDto>(lease);
        }

        await new ApprovalService(new AuthorizationService(), new AuditService()).ConfigureRuleAsync(
            unitOfWork,
            actor,
            SalesApprovalTypes.QuoteDiscount,
            currency,
            threshold,
            cancellationToken);
        var dto = new DiscountPolicyDto(SalesApprovalTypes.QuoteDiscount, currency, threshold);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<SalesQuoteDto> DecideDiscountApprovalAsync(
        IUnitOfWork unitOfWork,
        DecideDiscountApprovalCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.QuoteId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.Reason)
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("SALES_DISCOUNT_APPROVAL_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AdministrationApprovalManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "sales.discount_approval.decide",
            IdempotencyService.HashRequest(new
            {
                command.QuoteId,
                command.Approve,
                command.Reason
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<SalesQuoteDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"sales-quote|{command.QuoteId:D}",
            cancellationToken);
        Quote quote;
        await using (var context = Context(unitOfWork))
        {
            quote = await context.Quotes
                .Include(x => x.Lines)
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.Id == command.QuoteId,
                    cancellationToken)
                ?? throw new DomainException("SALES_QUOTE_NOT_FOUND");
        }

        if (!quote.DiscountApprovalRequestId.HasValue)
        {
            throw new DomainException("SALES_DISCOUNT_APPROVAL_NOT_PENDING");
        }

        var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
        await approvals.DecideAsync(
            unitOfWork,
            actor,
            quote.DiscountApprovalRequestId.Value,
            command.Approve,
            command.Reason.Trim(),
            cancellationToken);
        var status = (await approvals.GetRequestAsync(
            unitOfWork,
            quote.DiscountApprovalRequestId.Value,
            cancellationToken))?.Status;
        var dto = ToQuoteDto(quote, status);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<SalesQuoteDto?> GetQuoteAsync(
        IUnitOfWork unitOfWork,
        Guid quoteId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var quote = await context.Quotes
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == quoteId,
                cancellationToken);
        if (quote is null)
        {
            return null;
        }

        string? approvalStatus = null;
        if (quote.DiscountApprovalRequestId.HasValue)
        {
            var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
            approvalStatus = (await approvals.GetRequestAsync(
                unitOfWork,
                quote.DiscountApprovalRequestId.Value,
                cancellationToken))?.Status;
        }

        return ToQuoteDto(quote, approvalStatus);
    }

    public async Task<SalesOrderDto?> GetOrderAsync(
        IUnitOfWork unitOfWork,
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var order = await context.Orders
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == orderId,
                cancellationToken);
        if (order is null)
        {
            return null;
        }

        var reservations = await context.OrderReservations
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.OrderId == order.Id)
            .ToListAsync(cancellationToken);
        return ToOrderDto(order, reservations);
    }

    public async Task<CreditLimitDto?> GetCreditLimitAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        Guid partyId,
        string currency,
        CancellationToken cancellationToken = default)
    {
        var normalizedCurrency = SalesMath.NormalizeCurrency(currency);
        await using var context = Context(unitOfWork);
        var profile = await context.CustomerCreditProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.CompanyId == companyId
                     && x.PartyId == partyId
                     && x.Currency == normalizedCurrency,
                cancellationToken);
        return profile is null ? null : ToCreditLimitDto(profile);
    }

    private static async Task<Dictionary<Guid, PriceResolution>> ResolvePriceListsAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        Guid partyId,
        string currency,
        DateTimeOffset taxPoint,
        IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var assignment = await context.CustomerPriceLists
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.CompanyId == companyId
                     && x.PartyId == partyId
                     && x.Currency == currency,
                cancellationToken);
        PriceList? assignedList = null;
        if (assignment is not null)
        {
            assignedList = await context.PriceLists
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.CompanyId == companyId
                         && x.Currency == currency
                         && x.Id == assignment.PriceListId
                         && x.EffectiveFrom <= taxPoint
                         && (x.EffectiveTo == null || x.EffectiveTo > taxPoint),
                    cancellationToken);
        }

        var baseList = await context.PriceLists
            .AsNoTracking()
            .Where(
                x => x.TenantId == unitOfWork.TenantId
                     && x.CompanyId == companyId
                     && x.Currency == currency
                     && x.IsBase
                     && x.EffectiveFrom <= taxPoint
                     && (x.EffectiveTo == null || x.EffectiveTo > taxPoint))
            .OrderByDescending(x => x.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);

        var listIds = new List<Guid>();
        if (assignedList is not null)
        {
            listIds.Add(assignedList.Id);
        }

        if (baseList is not null && !listIds.Contains(baseList.Id))
        {
            listIds.Add(baseList.Id);
        }

        if (listIds.Count == 0)
        {
            return [];
        }

        var ids = itemIds.ToList();
        var prices = await context.PriceListItems
            .AsNoTracking()
            .Where(
                x => x.TenantId == unitOfWork.TenantId
                     && listIds.Contains(x.PriceListId)
                     && ids.Contains(x.ItemId))
            .ToListAsync(cancellationToken);
        var result = new Dictionary<Guid, PriceResolution>();
        foreach (var itemId in ids)
        {
            if (assignedList is not null)
            {
                var assignedPrice = prices.FirstOrDefault(
                    x => x.PriceListId == assignedList.Id && x.ItemId == itemId);
                if (assignedPrice is not null)
                {
                    result[itemId] = new PriceResolution(assignedPrice.UnitPrice, assignedList.Id);
                    continue;
                }
            }

            if (baseList is not null)
            {
                var basePrice = prices.FirstOrDefault(
                    x => x.PriceListId == baseList.Id && x.ItemId == itemId);
                if (basePrice is not null)
                {
                    result[itemId] = new PriceResolution(basePrice.UnitPrice, baseList.Id);
                }
            }
        }

        return result;
    }

    private static PriceListDto ToPriceListDto(PriceList list, IReadOnlyList<PriceListItem> items)
        => new(
            list.Id,
            list.CompanyId,
            list.Code,
            list.Name,
            list.Currency,
            list.IsBase,
            list.EffectiveFrom,
            list.EffectiveTo,
            list.Version,
            items
                .OrderBy(x => x.ItemId)
                .Select(ToPriceListItemDto)
                .ToList());

    private static PriceListItemDto ToPriceListItemDto(PriceListItem item)
        => new(item.Id, item.PriceListId, item.ItemId, item.UnitPrice);

    private static CustomerPriceListDto ToCustomerPriceListDto(CustomerPriceList assignment)
        => new(
            assignment.Id,
            assignment.CompanyId,
            assignment.PartyId,
            assignment.Currency,
            assignment.PriceListId,
            assignment.Version);

    private sealed record PriceResolution(decimal UnitPrice, Guid? PriceListId);

    private static SalesQuoteDto ToQuoteDto(Quote quote, string? discountApprovalStatus)
        => new(
            quote.Id,
            quote.CompanyId,
            quote.PartyId,
            quote.WarehouseId ?? Guid.Empty,
            quote.Number,
            quote.Status,
            quote.Currency,
            quote.TaxPoint ?? quote.CreatedAt,
            quote.Subtotal,
            quote.TaxTotal,
            quote.Total,
            quote.TaxValidationStatus,
            quote.DiscountApprovalRequestId,
            discountApprovalStatus,
            quote.Lines
                .OrderBy(x => x.LineNumber)
                .Select(x => new SalesQuoteLineDto(
                    x.Id,
                    x.LineNumber,
                    x.ItemId,
                    x.Description,
                    x.Quantity,
                    x.UnitPrice,
                    x.PriceListId,
                    x.DiscountAmount,
                    x.CategoryCode,
                    x.LineTotal,
                    x.TaxTotal,
                    DeserializeTaxes(x.TaxesJson)))
                .ToList(),
            quote.Version);

    private static SalesOrderDto ToOrderDto(Order order, IReadOnlyList<OrderReservation> reservations)
    {
        var byLine = reservations.ToDictionary(x => x.OrderLineId, x => x.ReservationId);
        return new SalesOrderDto(
            order.Id,
            order.CompanyId,
            order.PartyId,
            order.QuoteId,
            order.WarehouseId ?? Guid.Empty,
            order.Number,
            order.Status,
            order.Currency,
            order.TaxPoint ?? order.CreatedAt,
            order.Subtotal,
            order.TaxTotal,
            order.Total,
            order.TaxValidationStatus,
            order.TaxSnapshotId,
            order.Lines
                .OrderBy(x => x.LineNumber)
                .Select(x => new SalesOrderLineDto(
                    x.Id,
                    x.LineNumber,
                    x.ItemId,
                    x.Description,
                    x.Quantity,
                    x.UnitPrice,
                    x.PriceListId,
                    x.DiscountAmount,
                    x.CategoryCode,
                    x.LineTotal,
                    x.TaxTotal,
                    DeserializeTaxes(x.TaxesJson),
                    byLine.GetValueOrDefault(x.Id)))
                .ToList(),
            order.Version);
    }

    private static CreditLimitDto ToCreditLimitDto(CustomerCreditProfile profile)
        => new(
            profile.Id,
            profile.CompanyId,
            profile.PartyId,
            profile.Currency,
            profile.CreditLimit,
            profile.Version);

    private static TaxCalculationLineInput CalculationLine(
        int lineNumber,
        string description,
        decimal quantity,
        decimal unitPrice,
        decimal discount,
        string? categoryCode,
        IReadOnlyList<TaxRuleSelection> taxes)
        => new(
            lineNumber,
            description,
            quantity,
            unitPrice,
            discount,
            categoryCode,
            taxes);

    private static IReadOnlyList<TaxRuleSelection> DeserializeTaxes(string json)
        => string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<IReadOnlyList<TaxRuleSelection>>(json) ?? [];

    private static SalesDbContext Context(IUnitOfWork unitOfWork)
    {
        var context = new SalesDbContext(unitOfWork.OptionsFor<SalesDbContext>("sales"));
        unitOfWork.Enlist(context);
        return context;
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
}
