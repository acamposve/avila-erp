using System.Text.Json;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Sales.Contracts;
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
                unitPrice: SalesMath.NormalizeUnitPrice(x.UnitPrice),
                discount: SalesMath.NormalizeDiscount(x.DiscountAmount)))
            .ToList();
        if (lines.Select(x => x.input.LineNumber).Distinct().Count() != lines.Count)
        {
            throw new DomainException("SALES_QUOTE_LINE_DUPLICATED");
        }

        foreach (var line in lines)
        {
            if (line.discount > Money.Round(line.quantity * line.unitPrice, SalesMath.MoneyScale))
            {
                throw new DomainException("SALES_DISCOUNT_EXCEEDS_LINE");
            }
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.SalesQuoteCreate,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);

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
                    x.unitPrice,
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

        var calculation = await _billing.CalculateTaxAsync(
            unitOfWork,
            new CalculateTaxCommand(
                currency,
                command.TaxPoint,
                lines.Select(x => CalculationLine(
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
            Total = calculation.Total
        };
        foreach (var line in lines)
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

        var dto = ToQuoteDto(quote);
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
        return quote is null ? null : ToQuoteDto(quote);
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

    private static SalesQuoteDto ToQuoteDto(Quote quote)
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
            quote.Lines
                .OrderBy(x => x.LineNumber)
                .Select(x => new SalesQuoteLineDto(
                    x.Id,
                    x.LineNumber,
                    x.ItemId,
                    x.Description,
                    x.Quantity,
                    x.UnitPrice,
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
