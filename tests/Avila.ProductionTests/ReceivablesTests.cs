using Avila.Modules.Administration;
using Avila.Modules.Administration.Contracts;
using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Sales;
using Avila.Modules.Sales.Contracts;
using Avila.Platform.Exporting;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class ReceivablesTests
{
    private static readonly DateTimeOffset January = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OrderDate = new(2026, 2, 2, 0, 0, 0, TimeSpan.Zero);
    private readonly ProductionFixture _fixture;

    public ReceivablesTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Billing_events_create_receivables_collections_and_credit_applications()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant);

        var quote = await CreateQuoteAsync(setup, actor, tenant);
        var (order, invoice, creditNote, debitNote) = await CreateBillingEventsAsync(setup, actor, tenant, quote.Id);
        var invoiceEvent = await FindOutboxEventAsync(tenant, "billing.invoice.issued");
        var creditEvent = await FindOutboxEventAsync(tenant, "billing.credit_note.issued");
        var debitEvent = await FindOutboxEventAsync(tenant, "billing.debit_note.issued");

        ReceivableDto invoiceReceivable;
        ReceivableDto creditReceivable;
        ReceivableDto debitReceivable;
        await using (var unit = await BeginAsync(tenant))
        {
            invoiceReceivable = await setup.Receivables.ConsumeOutboxEventAsync(
                unit,
                new ConsumeReceivableEventCommand(invoiceEvent, Guid.NewGuid().ToString("N"), "consume-invoice"),
                actor);
            creditReceivable = await setup.Receivables.ConsumeOutboxEventAsync(
                unit,
                new ConsumeReceivableEventCommand(creditEvent, Guid.NewGuid().ToString("N"), "consume-credit"),
                actor);
            debitReceivable = await setup.Receivables.ConsumeOutboxEventAsync(
                unit,
                new ConsumeReceivableEventCommand(debitEvent, Guid.NewGuid().ToString("N"), "consume-debit"),
                actor);
            await unit.CommitAsync();
        }

        Assert.Equal(232m, invoiceReceivable.OriginalAmount);
        Assert.Equal(order.Id, invoiceReceivable.OrderId);
        Assert.Equal(-116m, creditReceivable.OriginalAmount);
        Assert.Equal(58m, debitReceivable.OriginalAmount);
        Assert.All(new[] { invoiceReceivable, creditReceivable, debitReceivable }, x =>
        {
            Assert.Equal(setup.CompanyId, x.CompanyId);
            Assert.Equal(setup.PartyId, x.PartyId);
            Assert.Equal("VES", x.Currency);
        });

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await setup.Receivables.ConsumeOutboxEventAsync(
                unit,
                new ConsumeReceivableEventCommand(invoiceEvent, Guid.NewGuid().ToString("N"), "consume-invoice-replay"),
                actor);
            Assert.Equal(invoiceReceivable.Id, replay.Id);
            Assert.Equal(174m, await setup.Receivables.GetOpenBalanceAsync(
                unit,
                setup.CompanyId,
                setup.PartyId,
                "VES"));
            var aging = await setup.Receivables.GetAgingAsync(unit, new DateOnly(2026, 3, 20));
            var row = Assert.Single(aging);
            Assert.Equal(290m, row.Days31To60);
            Assert.Equal(116m, row.OpenCredits);
            Assert.Equal(174m, row.NetOpen);
            var orderIds = await setup.Receivables.GetInvoicedOrderIdsAsync(
                unit,
                setup.CompanyId,
                setup.PartyId,
                "VES");
            Assert.Contains(order.Id, orderIds);
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Null(await setup.Receivables.GetReceivableAsync(unit, invoiceReceivable.Id));
            await Assert.ThrowsAsync<DomainException>(() => setup.Receivables.ConsumeOutboxEventAsync(
                unit,
                new ConsumeReceivableEventCommand(invoiceEvent, Guid.NewGuid().ToString("N"), "cross-tenant"),
                Owner(otherTenant)));
        }

        var collectionKey = Guid.NewGuid().ToString("N");
        var collectionCommand = CollectionCommand(
            setup,
            invoiceReceivable,
            100m,
            collectionKey,
            "collection-partial");
        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Receivables.RegisterCollectionAsync(unit, collectionCommand, actor);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await setup.Receivables.RegisterCollectionAsync(unit, collectionCommand, actor);
            Assert.Equal(100m, replay.Amount);
            await unit.CommitAsync();
        }

        Assert.Equal(132m, (await GetReceivableAsync(setup, tenant, invoiceReceivable.Id))!.OpenAmount);

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => setup.Receivables.RegisterCollectionAsync(
                unit,
                CollectionCommand(
                    setup,
                    invoiceReceivable,
                    200m,
                    Guid.NewGuid().ToString("N"),
                    "overpayment"),
                actor));
        }

        Assert.Equal(132m, (await GetReceivableAsync(setup, tenant, invoiceReceivable.Id))!.OpenAmount);

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => setup.Receivables.RegisterCollectionAsync(
                unit,
                CollectionCommand(
                    setup,
                    invoiceReceivable,
                    20m,
                    Guid.NewGuid().ToString("N"),
                    "wrong-currency",
                    "USD"),
                actor));
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var applied = await setup.Receivables.ApplyCreditAsync(
                unit,
                new ApplyReceivableCreditCommand(
                    creditReceivable.Id,
                    [new ReceivableCreditAllocationInput(invoiceReceivable.Id, 116m)],
                    "credit-application",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "apply-credit"),
                actor);
            Assert.Equal(0m, applied.CreditOpenAmount);
            await unit.CommitAsync();
        }

        Assert.Equal(16m, (await GetReceivableAsync(setup, tenant, invoiceReceivable.Id))!.OpenAmount);
        Assert.Equal(0m, (await GetReceivableAsync(setup, tenant, creditReceivable.Id))!.OpenAmount);

        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Receivables.RegisterCollectionAsync(
                unit,
                CollectionCommand(
                    setup,
                    invoiceReceivable,
                    16m,
                    Guid.NewGuid().ToString("N"),
                    "collection-final"),
                actor);
            await unit.CommitAsync();
        }

        Assert.Equal("settled", (await GetReceivableAsync(setup, tenant, invoiceReceivable.Id))!.Status);
        Assert.Equal(58m, (await GetReceivableAsync(setup, tenant, debitReceivable.Id))!.OpenAmount);
        await using (var unit = await BeginAsync(tenant))
        {
            Assert.Equal(58m, await setup.Receivables.GetOpenBalanceAsync(
                unit,
                setup.CompanyId,
                setup.PartyId,
                "VES"));
            var export = await new BillingExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenant));
            Assert.Contains(export.Records, x => x.Entity == "receivable");
            Assert.Contains(export.Records, x => x.Entity == "receivable_collection");
            Assert.Contains(export.Records, x => x.Entity == "receivable_allocation");
            Assert.Contains(export.Records, x => x.Entity == "receivable_credit_application");
        }

        Assert.Equal(3L, await CountAsync(
            "SELECT COUNT(*) FROM billing.receivable_event_consumptions WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(2L, await CountAsync(
            "SELECT COUNT(*) FROM billing.receivable_collections WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM billing.receivable_credit_applications WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(3L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'receivables.open_item.created'",
            tenant));
        Assert.Equal(2L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'receivables.collection.registered'",
            tenant));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'receivables.credit.applied'",
            tenant));
    }

    private static RegisterReceivableCollectionCommand CollectionCommand(
        ReceivablesSetup setup,
        ReceivableDto receivable,
        decimal amount,
        string key,
        string correlation,
        string currency = "VES")
        => new(
            setup.CompanyId,
            setup.PartyId,
            currency,
            new DateOnly(2026, 3, 20),
            amount,
            "Customer collection",
            [new ReceivableAllocationInput(receivable.Id, amount)],
            "collection",
            Guid.NewGuid(),
            key,
            correlation);

    private async Task<ReceivableDto?> GetReceivableAsync(ReceivablesSetup setup, Guid tenant, Guid receivableId)
    {
        await using var unit = await BeginAsync(tenant);
        return await setup.Receivables.GetReceivableAsync(unit, receivableId);
    }

    private async Task<SalesQuoteDto> CreateQuoteAsync(ReceivablesSetup setup, SessionPrincipal actor, Guid tenant)
    {
        await using var unit = await BeginAsync(tenant);
        var quote = await setup.Sales.CreateQuoteAsync(
            unit,
            new CreateSalesQuoteCommand(
                setup.CompanyId,
                setup.PartyId,
                setup.WarehouseId,
                "VES",
                February,
                [new SalesQuoteLineInput(1, setup.ItemId, "AR item", 2m, 100m, 0m, "STANDARD", [new TaxRuleSelection("VAT", "VAT")])],
                Guid.NewGuid().ToString("N"),
                "ar-quote"),
            actor);
        await unit.CommitAsync();
        return quote;
    }

    private async Task<(SalesOrderDto Order, InvoiceDto Invoice, CreditNoteDto Credit, DebitNoteDto Debit)> CreateBillingEventsAsync(
        ReceivablesSetup setup,
        SessionPrincipal actor,
        Guid tenant,
        Guid quoteId)
    {
        SalesOrderDto order;
        await using (var unit = await BeginAsync(tenant))
        {
            order = await setup.Sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(quoteId, OrderDate, Guid.NewGuid().ToString("N"), "ar-confirm"),
                actor);
            await unit.CommitAsync();
        }

        var salesEvent = await FindOutboxEventAsync(tenant, "sales.order.confirmed");
        InvoiceDto invoice;
        await using (var unit = await BeginAsync(tenant))
        {
            invoice = await setup.Fiscal.IssueInvoiceFromSalesOrderEventAsync(
                unit,
                new ConsumeSalesOrderEventCommand(salesEvent, Guid.NewGuid().ToString("N"), "ar-invoice"),
                actor);
            await unit.CommitAsync();
        }

        CreditNoteDto credit;
        await using (var unit = await BeginAsync(tenant))
        {
            credit = await setup.Fiscal.IssueCreditNoteAsync(
                unit,
                new IssueCreditNoteCommand(
                    invoice.Id,
                    [new CreditNoteLineInput(invoice.Lines[0].Id, 1m)],
                    "AR partial return",
                    Guid.NewGuid().ToString("N"),
                    "ar-credit"),
                actor);
            await unit.CommitAsync();
        }

        DebitNoteDto debit;
        await using (var unit = await BeginAsync(tenant))
        {
            debit = await setup.Fiscal.IssueDebitNoteAsync(
                unit,
                new IssueDebitNoteCommand(
                    invoice.Id,
                    "AR additional charge",
                    OrderDate,
                    [new DebitNoteLineInput(1, null, "Freight", 1m, 50m, 0m, "STANDARD", [new TaxRuleSelection("VAT", "VAT")])],
                    Guid.NewGuid().ToString("N"),
                    "ar-debit"),
                actor);
            await unit.CommitAsync();
        }

        return (order, invoice, credit, debit);
    }

    private async Task<ReceivablesSetup> SetupAsync(Guid tenant)
    {
        var administration = new AdministrationModule();
        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var sales = new SalesOperationsModule(inventory, billing);
        var fiscal = new FiscalBillingModule(administration);
        var receivables = new ReceivablesModule();
        var actor = Owner(tenant);
        Guid companyId;
        Guid partyId;
        await using (var unit = await BeginAsync(tenant))
        {
            companyId = (await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand("AR Company", $"J-{Guid.NewGuid():N}"[..14], "Caracas", true))).Id;
            partyId = (await administration.CreatePartyAsync(
                unit,
                new CreatePartyCommand($"V-{Guid.NewGuid():N}"[..14], "AR Customer", true, false))).Id;
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await billing.PublishTaxRuleAsync(
                unit,
                new PublishTaxRuleCommand("VAT", "VAT", "STANDARD", 0.16m, false, "SYNTHETIC-TEST-SOURCE", January, null, Guid.NewGuid().ToString("N"), "ar-tax"),
                actor);
            await unit.CommitAsync();
        }

        Guid warehouseId;
        Guid itemId;
        await using (var unit = await BeginAsync(tenant))
        {
            var uom = await inventory.CreateUnitOfMeasureAsync(
                unit,
                new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
            warehouseId = (await inventory.CreateWarehouseAsync(
                unit,
                new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], "AR warehouse"))).Id;
            itemId = (await inventory.CreateItemAsync(
                unit,
                new CreateItemCommand($"SKU-{Guid.NewGuid():N}", "AR item", 100m, 0.16m, false, "SYNTHETIC", null, uom.Id))).Id;
            await inventory.ReceiveStockAsync(
                unit,
                new StockReceiptCommand(
                    warehouseId,
                    itemId,
                    5m,
                    80m,
                    "VES",
                    "seed",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "ar-stock",
                    new DateOnly(2026, 1, 5)),
                default);
            await unit.CommitAsync();
        }

        return new ReceivablesSetup(
            administration,
            inventory,
            billing,
            sales,
            fiscal,
            receivables,
            companyId,
            partyId,
            warehouseId,
            itemId);
    }

    private async Task<Guid> FindOutboxEventAsync(Guid tenant, string eventType)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT id FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = @event ORDER BY occurred_at LIMIT 1",
            connection);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("event", eventType);
        return (Guid)(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("Outbox event not found."));
    }

    private static SessionPrincipal Owner(Guid tenant)
        => new(Guid.NewGuid(), tenant, "owner@example.test", "owner");

    private Task<IUnitOfWork> BeginAsync(Guid tenant)
        => new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant);

    private async Task<long> CountAsync(string sql, Guid tenant)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", tenant);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private sealed record ReceivablesSetup(
        AdministrationModule Administration,
        InventoryModule Inventory,
        BillingModule Billing,
        SalesOperationsModule Sales,
        FiscalBillingModule Fiscal,
        ReceivablesModule Receivables,
        Guid CompanyId,
        Guid PartyId,
        Guid WarehouseId,
        Guid ItemId);
}
