using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Sales;
using Avila.Modules.Sales.Contracts;
using Avila.Platform.Approvals;
using Avila.Platform.Authorization;
using Avila.Platform.Exporting;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class SalesPricingTests
{
    private static readonly DateTimeOffset January = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset March = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset April = new(2026, 4, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OrderDate = new(2026, 2, 2, 0, 0, 0, TimeSpan.Zero);
    private readonly ProductionFixture _fixture;

    public SalesPricingTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Server_resolves_customer_list_base_list_effective_dates_and_item_fallback()
    {
        var tenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant);
        PriceListDto baseList;
        PriceListDto customerList;
        await using (var unit = await BeginAsync(tenant))
        {
            baseList = await setup.Sales.CreatePriceListAsync(
                unit,
                new CreatePriceListCommand(
                    setup.CompanyId,
                    "BASE-VES",
                    "Base VES",
                    "VES",
                    true,
                    January,
                    March,
                    "base-list",
                    "base-list"),
                actor);
            customerList = await setup.Sales.CreatePriceListAsync(
                unit,
                new CreatePriceListCommand(
                    setup.CompanyId,
                    "VIP-VES",
                    "VIP VES",
                    "VES",
                    false,
                    January,
                    March,
                    "vip-list",
                    "vip-list"),
                actor);
            await setup.Sales.SetPriceListItemAsync(
                unit,
                new SetPriceListItemCommand(baseList.Id, setup.ItemId, 130m, "base-item", "base-item"),
                actor);
            await setup.Sales.SetPriceListItemAsync(
                unit,
                new SetPriceListItemCommand(customerList.Id, setup.ItemId, 150m, "vip-item", "vip-item"),
                actor);
            await setup.Sales.AssignCustomerPriceListAsync(
                unit,
                new AssignCustomerPriceListCommand(
                    setup.CompanyId,
                    setup.CustomerPartyId,
                    "VES",
                    customerList.Id,
                    "assign-customer",
                    "assign-customer"),
                actor);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var quote = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 0m, "vip-quote"),
                actor);
            Assert.Equal(150m, quote.Lines[0].UnitPrice);
            Assert.Equal(customerList.Id, quote.Lines[0].PriceListId);
            Assert.Equal(300m, quote.Subtotal);
            Assert.Equal(48m, quote.TaxTotal);
            Assert.Equal(348m, quote.Total);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var quote = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.OtherPartyId, 2m, 0m, "base-quote"),
                actor);
            Assert.Equal(130m, quote.Lines[0].UnitPrice);
            Assert.Equal(baseList.Id, quote.Lines[0].PriceListId);
            Assert.Equal(260m, quote.Subtotal);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var quote = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 0m, "expired-quote", April),
                actor);
            Assert.Equal(100m, quote.Lines[0].UnitPrice);
            Assert.Null(quote.Lines[0].PriceListId);
            Assert.Equal(200m, quote.Subtotal);
            await unit.CommitAsync();
        }

        var pricingAuditActions = await AuditActionsAsync(tenant);
        Assert.Contains("sales.price_list.created", pricingAuditActions);
        Assert.Contains("sales.price_list.item.updated", pricingAuditActions);
        Assert.Contains("sales.customer_price_list.assigned", pricingAuditActions);

        await using (var unit = await BeginAsync(tenant))
        {
            var export = await new SalesExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenant));
            Assert.Contains(export.Records, x => x.Entity == "price_list");
            Assert.Contains(export.Records, x => x.Entity == "price_list_item");
            Assert.Contains(export.Records, x => x.Entity == "customer_price_list");
        }

        var otherTenant = Guid.NewGuid();
        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Null(await setup.Sales.GetPriceListAsync(unit, baseList.Id));
        }
    }

    [Fact]
    public async Task Base_price_lists_cannot_overlap_and_member_cannot_manage_pricing()
    {
        var tenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var member = new SessionPrincipal(Guid.NewGuid(), tenant, "member@example.test", "member");
        var setup = await SetupAsync(tenant);

        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Sales.CreatePriceListAsync(
                unit,
                new CreatePriceListCommand(
                    setup.CompanyId,
                    "BASE-VES",
                    "Base VES",
                    "VES",
                    true,
                    January,
                    March,
                    "base-list",
                    "base-list"),
                actor);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => setup.Sales.CreatePriceListAsync(
                unit,
                new CreatePriceListCommand(
                    setup.CompanyId,
                    "BASE-VES-2",
                    "Base VES 2",
                    "VES",
                    true,
                    February,
                    April,
                    "overlap-list",
                    "overlap-list"),
                actor));
            await unit.RollbackAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<AuthorizationException>(() => setup.Sales.CreatePriceListAsync(
                unit,
                new CreatePriceListCommand(
                    setup.CompanyId,
                    "MEMBER-VES",
                    "Member VES",
                    "VES",
                    false,
                    January,
                    March,
                    "member-list",
                    "member-list"),
                member));
            await unit.RollbackAsync();
        }
    }

    [Fact]
    public async Task Discount_above_threshold_requires_approval_and_blocks_confirmation()
    {
        var tenant = Guid.NewGuid();
        var owner = Owner(tenant);
        var member = new SessionPrincipal(Guid.NewGuid(), tenant, "member@example.test", "member");
        var setup = await SetupAsync(tenant);

        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Sales.ConfigureDiscountPolicyAsync(
                unit,
                new ConfigureDiscountPolicyCommand("VES", 10m, "discount-policy", "discount-policy"),
                owner);
            await new AccessScopeAdministrationService(
                    new AuthorizationService(),
                    new AuditService())
                .AssignCompanyScopeAsync(
                    unit,
                    owner,
                    member.UserId,
                    setup.CompanyId,
                    "member-company-scope",
                    "member-company-scope");
            await unit.CommitAsync();
        }

        SalesQuoteDto quote;
        await using (var unit = await BeginAsync(tenant))
        {
            quote = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 20m, "discount-quote"),
                member);
            await unit.CommitAsync();
        }

        Assert.Equal("pending", quote.DiscountApprovalStatus);
        Assert.NotNull(quote.DiscountApprovalRequestId);

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<ApprovalRequiredException>(() => setup.Sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(quote.Id, OrderDate, "blocked-confirm", "blocked-confirm"),
                owner));
            await unit.RollbackAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<AuthorizationException>(() => setup.Sales.DecideDiscountApprovalAsync(
                unit,
                new DecideDiscountApprovalCommand(quote.Id, true, "Member cannot approve", "member-approve", "member-approve"),
                member));
            await unit.RollbackAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var approved = await setup.Sales.DecideDiscountApprovalAsync(
                unit,
                new DecideDiscountApprovalCommand(quote.Id, true, "Manager approved", "owner-approve", "owner-approve"),
                owner);
            Assert.Equal("approved", approved.DiscountApprovalStatus);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var order = await setup.Sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(quote.Id, OrderDate, "approved-confirm", "approved-confirm"),
                owner);
            Assert.Equal(2m, order.Lines[0].Quantity);
            await unit.CommitAsync();
        }

        var approvalAuditActions = await AuditActionsAsync(tenant);
        Assert.Contains("approval.rule.configured", approvalAuditActions);
        Assert.Contains("approval.requested", approvalAuditActions);
        Assert.Contains("approval.approved", approvalAuditActions);
    }

    [Fact]
    public async Task Rejected_discount_approval_still_blocks_confirmation()
    {
        var tenant = Guid.NewGuid();
        var owner = Owner(tenant);
        var member = new SessionPrincipal(Guid.NewGuid(), tenant, "rejected@example.test", "member");
        var setup = await SetupAsync(tenant);
        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Sales.ConfigureDiscountPolicyAsync(
                unit,
                new ConfigureDiscountPolicyCommand("VES", 10m, "discount-policy", "discount-policy"),
                owner);
            await new AccessScopeAdministrationService(
                    new AuthorizationService(),
                    new AuditService())
                .AssignCompanyScopeAsync(
                    unit,
                    owner,
                    member.UserId,
                    setup.CompanyId,
                    "rejected-member-scope",
                    "rejected-member-scope");
            await unit.CommitAsync();
        }

        SalesQuoteDto quote;
        await using (var unit = await BeginAsync(tenant))
        {
            quote = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 20m, "rejected-quote"),
                member);
            await unit.CommitAsync();
        }

        Assert.NotNull(quote.DiscountApprovalRequestId);
        await using (var unit = await BeginAsync(tenant))
        {
            var rejected = await setup.Sales.DecideDiscountApprovalAsync(
                unit,
                new DecideDiscountApprovalCommand(quote.Id, false, "Manager rejected", "reject", "reject"),
                owner);
            Assert.Equal("rejected", rejected.DiscountApprovalStatus);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<ApprovalRequiredException>(() => setup.Sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(quote.Id, OrderDate, "rejected-confirm", "rejected-confirm"),
                owner));
            await unit.RollbackAsync();
        }
    }

    [Fact]
    public async Task Owner_with_approval_permission_can_apply_discount_without_request()
    {
        var tenant = Guid.NewGuid();
        var owner = Owner(tenant);
        var setup = await SetupAsync(tenant);
        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Sales.ConfigureDiscountPolicyAsync(
                unit,
                new ConfigureDiscountPolicyCommand("VES", 10m, "discount-policy", "discount-policy"),
                owner);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var quote = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 20m, "owner-discount"),
                owner);
            Assert.Null(quote.DiscountApprovalRequestId);
            Assert.Null(quote.DiscountApprovalStatus);
            await unit.CommitAsync();
        }
    }


    [Fact]
    public async Task Currency_rules_use_independent_thresholds_without_fx()
    {
        var tenant = Guid.NewGuid();
        var owner = Owner(tenant);
        var member = new SessionPrincipal(Guid.NewGuid(), tenant, "currency-member@example.test", "member");
        var setup = await SetupAsync(tenant);

        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Sales.ConfigureDiscountPolicyAsync(
                unit,
                new ConfigureDiscountPolicyCommand("VES", 10m, "policy-ves", "policy-ves"),
                owner);
            await setup.Sales.ConfigureDiscountPolicyAsync(
                unit,
                new ConfigureDiscountPolicyCommand("USD", 50m, "policy-usd", "policy-usd"),
                owner);
            await new AccessScopeAdministrationService(
                    new AuthorizationService(),
                    new AuditService())
                .AssignCompanyScopeAsync(
                    unit,
                    owner,
                    member.UserId,
                    setup.CompanyId,
                    "currency-member-scope",
                    "currency-member-scope");
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var vesAbove = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 20m, "ves-above"),
                member);
            Assert.Equal("pending", vesAbove.DiscountApprovalStatus);
            Assert.NotNull(vesAbove.DiscountApprovalRequestId);

            var vesBelow = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 5m, "ves-below"),
                member);
            Assert.Null(vesBelow.DiscountApprovalRequestId);

            var usdBelow = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 20m, "usd-below", currency: "USD"),
                member);
            Assert.Null(usdBelow.DiscountApprovalRequestId);

            var usdAbove = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 60m, "usd-above", currency: "USD"),
                member);
            Assert.Equal("pending", usdAbove.DiscountApprovalStatus);
            Assert.NotNull(usdAbove.DiscountApprovalRequestId);
            await unit.CommitAsync();
        }
    }

    [Fact]
    public async Task Missing_currency_rule_blocks_discounted_quote_but_not_plain_quote()
    {
        var tenant = Guid.NewGuid();
        var owner = Owner(tenant);
        var member = new SessionPrincipal(Guid.NewGuid(), tenant, "no-policy@example.test", "member");
        var setup = await SetupAsync(tenant);

        await using (var unit = await BeginAsync(tenant))
        {
            await new AccessScopeAdministrationService(
                    new AuthorizationService(),
                    new AuditService())
                .AssignCompanyScopeAsync(
                    unit,
                    owner,
                    member.UserId,
                    setup.CompanyId,
                    "no-policy-member-scope",
                    "no-policy-member-scope");
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var plain = await setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 0m, "no-discount"),
                member);
            Assert.Null(plain.DiscountApprovalRequestId);
            Assert.Null(plain.DiscountApprovalStatus);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var exception = await Assert.ThrowsAsync<DomainException>(() => setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 20m, "missing-rule-discount"),
                member));
            Assert.Equal("SALES_DISCOUNT_POLICY_NOT_CONFIGURED", exception.Message);
            await unit.RollbackAsync();
        }

        Assert.Equal(1, await CountQuotesAsync(tenant));
    }

    [Fact]
    public async Task Rule_for_another_currency_does_not_authorize_discounted_quote()
    {
        var tenant = Guid.NewGuid();
        var owner = Owner(tenant);
        var member = new SessionPrincipal(Guid.NewGuid(), tenant, "other-currency@example.test", "member");
        var setup = await SetupAsync(tenant);

        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Sales.ConfigureDiscountPolicyAsync(
                unit,
                new ConfigureDiscountPolicyCommand("VES", 10m, "policy-ves-only", "policy-ves-only"),
                owner);
            await new AccessScopeAdministrationService(
                    new AuthorizationService(),
                    new AuditService())
                .AssignCompanyScopeAsync(
                    unit,
                    owner,
                    member.UserId,
                    setup.CompanyId,
                    "other-currency-member-scope",
                    "other-currency-member-scope");
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var exception = await Assert.ThrowsAsync<DomainException>(() => setup.Sales.CreateQuoteAsync(
                unit,
                QuoteCommand(setup, setup.CustomerPartyId, 2m, 20m, "usd-without-rule", currency: "USD"),
                member));
            Assert.Equal("SALES_DISCOUNT_POLICY_NOT_CONFIGURED", exception.Message);
            await unit.RollbackAsync();
        }

        Assert.Equal(0, await CountQuotesAsync(tenant));
    }

    [Fact]
    public async Task Discount_policy_configuration_is_idempotent_per_currency()
    {
        var tenant = Guid.NewGuid();
        var owner = Owner(tenant);
        var setup = await SetupAsync(tenant);
        DiscountPolicyDto first;
        DiscountPolicyDto replay;

        await using (var unit = await BeginAsync(tenant))
        {
            first = await setup.Sales.ConfigureDiscountPolicyAsync(
                unit,
                new ConfigureDiscountPolicyCommand("VES", 10m, "policy-idempotent", "policy-idempotent"),
                owner);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            replay = await setup.Sales.ConfigureDiscountPolicyAsync(
                unit,
                new ConfigureDiscountPolicyCommand("VES", 10m, "policy-idempotent", "policy-idempotent"),
                owner);
        }

        Assert.Equal(first, replay);
        Assert.Equal("VES", replay.Currency);

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<IdempotencyConflictException>(() => setup.Sales.ConfigureDiscountPolicyAsync(
                unit,
                new ConfigureDiscountPolicyCommand("USD", 10m, "policy-idempotent", "policy-idempotent"),
                owner));
            await unit.RollbackAsync();
        }

        Assert.Equal(1, await CountApprovalRulesAsync(tenant, SalesApprovalTypes.QuoteDiscount));
    }

    private async Task<SalesSetup> SetupAsync(Guid tenant)
    {
        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var sales = new SalesOperationsModule(inventory, billing);
        var actor = Owner(tenant);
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
                    "sales-pricing-tax-setup"),
                actor);
            await unit.CommitAsync();
        }

        Guid uomId;
        Guid warehouseId;
        await using (var unit = await BeginAsync(tenant))
        {
            var uom = await inventory.CreateUnitOfMeasureAsync(
                unit,
                new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
            uomId = uom.Id;
            var warehouse = await inventory.CreateWarehouseAsync(
                unit,
                new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], "Pricing warehouse"));
            warehouseId = warehouse.Id;
            await unit.CommitAsync();
        }

        Guid itemId;
        await using (var unit = await BeginAsync(tenant))
        {
            var item = await inventory.CreateItemAsync(
                unit,
                new CreateItemCommand(
                    $"SKU-{Guid.NewGuid():N}",
                    "Pricing item",
                    100m,
                    0.16m,
                    false,
                    "SYNTHETIC",
                    null,
                    uomId));
            itemId = item.Id;
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await inventory.ReceiveStockAsync(
                unit,
                new StockReceiptCommand(
                    warehouseId,
                    itemId,
                    10m,
                    80m,
                    "VES",
                    "seed",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "sales-pricing-stock",
                    new DateOnly(2026, 1, 5)),
                default);
            await unit.CommitAsync();
        }

        return new SalesSetup(
            sales,
            inventory,
            Guid.NewGuid(),
            warehouseId,
            itemId,
            Guid.NewGuid(),
            Guid.NewGuid());
    }

    private static CreateSalesQuoteCommand QuoteCommand(
        SalesSetup setup,
        Guid partyId,
        decimal quantity,
        decimal discount,
        string key,
        DateTimeOffset? taxPoint = null,
        string currency = "VES")
        => new(
            setup.CompanyId,
            partyId,
            setup.WarehouseId,
            currency,
            taxPoint ?? February,
            [new SalesQuoteLineInput(
                1,
                setup.ItemId,
                "Pricing line",
                quantity,
                discount,
                "STANDARD",
                [new TaxRuleSelection("VAT", "VAT")])],
            key,
            $"quote-{key}");

    private async Task<long> CountQuotesAsync(Guid tenant)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM sales.quotes WHERE tenant_id = @tenant",
            connection);
        command.Parameters.AddWithValue("tenant", tenant);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private async Task<long> CountApprovalRulesAsync(Guid tenant, string type)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM platform.approval_rules WHERE tenant_id = @tenant AND type = @type",
            connection);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("type", type);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private async Task<List<string>> AuditActionsAsync(Guid tenant)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT action FROM platform.audit_events WHERE tenant_id = @tenant ORDER BY occurred_at",
            connection);
        command.Parameters.AddWithValue("tenant", tenant);
        var actions = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            actions.Add(reader.GetString(0));
        }

        return actions;
    }

    private static SessionPrincipal Owner(Guid tenant)
        => new(Guid.NewGuid(), tenant, "owner@example.test", "owner");

    private Task<IUnitOfWork> BeginAsync(Guid tenant)
        => new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant);

    private sealed record SalesSetup(
        SalesOperationsModule Sales,
        InventoryModule Inventory,
        Guid CustomerPartyId,
        Guid WarehouseId,
        Guid ItemId,
        Guid CompanyId,
        Guid OtherPartyId);
}
