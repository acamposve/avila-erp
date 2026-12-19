using Avila.Modules.Administration;
using Avila.Modules.Administration.Contracts;
using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Sales;
using Avila.Modules.Sales.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Exporting;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class FiscalBillingTests
{
    private static readonly DateTimeOffset January = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OrderDate = new(2026, 2, 2, 0, 0, 0, TimeSpan.Zero);
    private readonly ProductionFixture _fixture;

    public FiscalBillingTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Invoice_preserves_snapshot_and_notes_preserve_reversal_semantics()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant, completeFiscalProfile: true);
        var (order, eventId) = await CreateConfirmedOrderAsync(setup, actor, tenant, 2m, 100m);

        var invoiceKey = Guid.NewGuid().ToString("N");
        var invoiceCommand = new ConsumeSalesOrderEventCommand(eventId, invoiceKey, "issue-invoice");
        InvoiceDto invoice;
        await using (var unit = await BeginAsync(tenant))
        {
            invoice = await setup.Fiscal.IssueInvoiceFromSalesOrderEventAsync(unit, invoiceCommand, actor);
            await unit.CommitAsync();
        }

        Assert.Equal("issued", invoice.Status);
        Assert.Equal(order.TaxSnapshotId, invoice.TaxSnapshotId);
        Assert.Equal(232m, invoice.Total);
        Assert.Equal(200m, invoice.Subtotal);
        Assert.Equal(32m, invoice.TaxTotal);
        Assert.Single(invoice.Lines);
        Assert.NotNull(invoice.Lines[0].ReservationId);
        Assert.False(string.IsNullOrWhiteSpace(invoice.Number));

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await setup.Fiscal.IssueInvoiceFromSalesOrderEventAsync(unit, invoiceCommand, actor);
            Assert.Equal(invoice.Id, replay.Id);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Null(await setup.Fiscal.GetInvoiceAsync(unit, invoice.Id));
            await Assert.ThrowsAsync<DomainException>(() => setup.Fiscal.IssueInvoiceFromSalesOrderEventAsync(
                unit,
                new ConsumeSalesOrderEventCommand(
                    eventId,
                    Guid.NewGuid().ToString("N"),
                    "cross-tenant-invoice"),
                Owner(otherTenant)));
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var reservation = await setup.Inventory.GetStockReservationAsync(
                unit,
                invoice.Lines[0].ReservationId!.Value);
            Assert.Equal("active", reservation!.Status);
            var stored = await setup.Fiscal.GetInvoiceAsync(unit, invoice.Id);
            Assert.Equal(invoice.Id, stored!.Id);
        }

        var firstCreditKey = Guid.NewGuid().ToString("N");
        var firstCreditCommand = new IssueCreditNoteCommand(
            invoice.Id,
            [new CreditNoteLineInput(invoice.Lines[0].Id, 1m)],
            "Partial return",
            firstCreditKey,
            "issue-credit-one");
        CreditNoteDto firstCredit;
        await using (var unit = await BeginAsync(tenant))
        {
            firstCredit = await setup.Fiscal.IssueCreditNoteAsync(unit, firstCreditCommand, actor);
            await unit.CommitAsync();
        }

        Assert.Equal(100m, firstCredit.Subtotal);
        Assert.Equal(16m, firstCredit.TaxTotal);
        Assert.Equal(116m, firstCredit.Total);
        Assert.Equal(invoice.TaxSnapshotId, firstCredit.TaxSnapshotId);

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await setup.Fiscal.IssueCreditNoteAsync(unit, firstCreditCommand, actor);
            Assert.Equal(firstCredit.Id, replay.Id);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var finalCredit = await setup.Fiscal.IssueCreditNoteAsync(
                unit,
                new IssueCreditNoteCommand(
                    invoice.Id,
                    [new CreditNoteLineInput(invoice.Lines[0].Id, 1m)],
                    "Final return",
                    Guid.NewGuid().ToString("N"),
                    "issue-credit-final"),
                actor);
            Assert.Equal(116m, finalCredit.Total);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => setup.Fiscal.IssueCreditNoteAsync(
                unit,
                new IssueCreditNoteCommand(
                    invoice.Id,
                    [new CreditNoteLineInput(invoice.Lines[0].Id, 1m)],
                    "Over-credit",
                    Guid.NewGuid().ToString("N"),
                    "issue-credit-over"),
                actor));
        }

        DebitNoteDto debit;
        var debitKey = Guid.NewGuid().ToString("N");
        var debitCommand = new IssueDebitNoteCommand(
            invoice.Id,
            "Additional freight",
            OrderDate,
            [new DebitNoteLineInput(1, null, "Freight", 1m, 50m, 0m, "STANDARD", [new TaxRuleSelection("VAT", "VAT")])],
            debitKey,
            "issue-debit");
        await using (var unit = await BeginAsync(tenant))
        {
            debit = await setup.Fiscal.IssueDebitNoteAsync(unit, debitCommand, actor);
            await unit.CommitAsync();
        }

        Assert.Equal(50m, debit.Subtotal);
        Assert.Equal(8m, debit.TaxTotal);
        Assert.Equal(58m, debit.Total);
        Assert.NotEqual(invoice.TaxSnapshotId, debit.TaxSnapshotId);
        Assert.Equal("PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE", debit.TaxValidationStatus);

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await setup.Fiscal.IssueDebitNoteAsync(unit, debitCommand, actor);
            Assert.Equal(debit.Id, replay.Id);
            await unit.CommitAsync();
        }

        var storedInvoice = await GetInvoiceAsync(setup, tenant, invoice.Id);
        Assert.Equal(232m, storedInvoice!.Total);
        Assert.Equal("issued", storedInvoice.Status);
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'billing.invoice.issued'",
            tenant));
        Assert.Equal(2L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'billing.credit_note.issued'",
            tenant));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'billing.debit_note.issued'",
            tenant));
        Assert.Equal(2L, await CountAsync(
            "SELECT COUNT(*) FROM billing.credit_notes WHERE tenant_id = @tenant",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            var export = await new BillingExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenant));
            Assert.Contains(export.Records, x => x.Entity == "invoice");
            Assert.Contains(export.Records, x => x.Entity == "invoice_line");
            Assert.Contains(export.Records, x => x.Entity == "credit_note");
            Assert.Contains(export.Records, x => x.Entity == "debit_note");
        }
    }

    [Fact]
    public async Task Invoice_is_rejected_when_company_fiscal_profile_is_incomplete()
    {
        var tenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant, completeFiscalProfile: false);
        var (_, eventId) = await CreateConfirmedOrderAsync(setup, actor, tenant, 1m, 100m);

        await using (var unit = await BeginAsync(tenant))
        {
            var exception = await Assert.ThrowsAsync<DomainException>(() => setup.Fiscal.IssueInvoiceFromSalesOrderEventAsync(
                unit,
                new ConsumeSalesOrderEventCommand(
                    eventId,
                    Guid.NewGuid().ToString("N"),
                    "incomplete-profile"),
                actor));
            Assert.Contains("FISCAL_PROFILE_INCOMPLETE", exception.Message);
        }

        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM billing.invoices WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM billing.billing_event_consumptions WHERE tenant_id = @tenant",
            tenant));
    }

    private async Task<InvoiceDto?> GetInvoiceAsync(FiscalSetup setup, Guid tenant, Guid invoiceId)
    {
        await using var unit = await BeginAsync(tenant);
        return await setup.Fiscal.GetInvoiceAsync(unit, invoiceId);
    }

    private async Task<(SalesOrderDto Order, Guid EventId)> CreateConfirmedOrderAsync(
        FiscalSetup setup,
        SessionPrincipal actor,
        Guid tenant,
        decimal quantity,
        decimal price)
    {
        var quoteKey = Guid.NewGuid().ToString("N");
        SalesQuoteDto quote;
        await using (var unit = await BeginAsync(tenant))
        {
            quote = await setup.Sales.CreateQuoteAsync(
                unit,
                new CreateSalesQuoteCommand(
                    setup.CompanyId,
                    setup.PartyId,
                    setup.WarehouseId,
                    "VES",
                    February,
                    [new SalesQuoteLineInput(1, setup.ItemId, "Fiscal item", quantity, price, 0m, "STANDARD", [new TaxRuleSelection("VAT", "VAT")])],
                    quoteKey,
                    "fiscal-quote"),
                actor);
            await unit.CommitAsync();
        }

        SalesOrderDto order;
        await using (var unit = await BeginAsync(tenant))
        {
            order = await setup.Sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(quote.Id, OrderDate, Guid.NewGuid().ToString("N"), "fiscal-confirm"),
                actor);
            await unit.CommitAsync();
        }

        var eventId = await FindOutboxEventAsync(tenant, "sales.order.confirmed");
        return (order, eventId);
    }

    private async Task<FiscalSetup> SetupAsync(Guid tenant, bool completeFiscalProfile)
    {
        var administration = new AdministrationModule();
        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var sales = new SalesOperationsModule(inventory, billing);
        var fiscal = new FiscalBillingModule(administration);
        var actor = Owner(tenant);
        Guid companyId;
        Guid partyId;
        await using (var unit = await BeginAsync(tenant))
        {
            var company = await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand(
                    "Fiscal Company",
                    $"J-{Guid.NewGuid():N}"[..14],
                    "Caracas",
                    completeFiscalProfile));
            var party = await administration.CreatePartyAsync(
                unit,
                new CreatePartyCommand(
                    "Fiscal Customer",
                    $"V-{Guid.NewGuid():N}"[..14],
                    true,
                    false));
            companyId = company.Id;
            partyId = party.Id;
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await billing.PublishTaxRuleAsync(
                unit,
                new PublishTaxRuleCommand(
                    "VAT",
                    "VAT",
                    "STANDARD",
                    0.16m,
                    false,
                    "SYNTHETIC-TEST-SOURCE",
                    January,
                    null,
                    Guid.NewGuid().ToString("N"),
                    "fiscal-tax-setup"),
                actor);
            await unit.CommitAsync();
        }

        Guid uomId;
        Guid warehouseId;
        Guid itemId;
        await using (var unit = await BeginAsync(tenant))
        {
            var uom = await inventory.CreateUnitOfMeasureAsync(
                unit,
                new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
            uomId = uom.Id;
            var warehouse = await inventory.CreateWarehouseAsync(
                unit,
                new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], "Fiscal warehouse"));
            warehouseId = warehouse.Id;
            var item = await inventory.CreateItemAsync(
                unit,
                new CreateItemCommand(
                    $"SKU-{Guid.NewGuid():N}",
                    "Fiscal item",
                    100m,
                    0.16m,
                    false,
                    "SYNTHETIC",
                    null,
                    uomId));
            itemId = item.Id;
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
                    "fiscal-stock",
                    new DateOnly(2026, 1, 5)),
                default);
            await unit.CommitAsync();
        }

        return new FiscalSetup(
            administration,
            inventory,
            billing,
            sales,
            fiscal,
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

    private sealed record FiscalSetup(
        AdministrationModule Administration,
        InventoryModule Inventory,
        BillingModule Billing,
        SalesOperationsModule Sales,
        FiscalBillingModule Fiscal,
        Guid CompanyId,
        Guid PartyId,
        Guid WarehouseId,
        Guid ItemId);
}
