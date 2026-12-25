using System.Text.Json;
using Avila.Platform.Approvals;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Persistence;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class ApprovalRuleAdministrationTests
{
    private readonly ProductionFixture _fixture;

    public ApprovalRuleAdministrationTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Administrator_configures_all_types_per_currency_and_audits_changes()
    {
        var tenant = Guid.NewGuid();
        var owner = Principal(tenant, "owner");
        var service = Administration();
        var configurations = new (string Type, string Currency, decimal Threshold)[]
        {
            (ApprovalTypes.SalesQuoteDiscount, "VES", 10m),
            (ApprovalTypes.SalesQuoteDiscount, "USD", 5m),
            (ApprovalTypes.PurchasingPurchaseOrder, "VES", 100m),
            (ApprovalTypes.PurchasingPurchaseOrder, "USD", 20m),
            (ApprovalTypes.InventoryAdjustment, "VES", 1m),
            (ApprovalTypes.InventoryAdjustment, "USD", 0.5m)
        };
        Guid salesVesId = Guid.Empty;

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            foreach (var configuration in configurations)
            {
                var key = $"{configuration.Type}-{configuration.Currency}";
                var dto = await service.ConfigureRuleAsync(
                    unitOfWork,
                    owner,
                    configuration.Type,
                    configuration.Currency,
                    configuration.Threshold,
                    key,
                    key);
                Assert.Equal(configuration.Type, dto.Type);
                Assert.Equal(configuration.Currency, dto.Currency);
                Assert.Equal(configuration.Threshold, dto.ThresholdAmount);
                Assert.True(dto.IsActive);
                Assert.False(dto.PendingConfiguration);
                if (configuration.Type == ApprovalTypes.SalesQuoteDiscount
                    && configuration.Currency == "VES")
                {
                    salesVesId = dto.Id;
                }
            }

            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            var updated = await service.ConfigureRuleAsync(
                unitOfWork,
                owner,
                ApprovalTypes.SalesQuoteDiscount,
                "VES",
                15m,
                "sales-ves-update",
                "sales-ves-update");
            Assert.Equal(salesVesId, updated.Id);
            Assert.Equal(15m, updated.ThresholdAmount);
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            var list = await service.GetRulesAsync(unitOfWork, owner);
            Assert.Equal(6, list.Rules.Count);
            Assert.Equal(ApprovalTypes.Supported, list.SupportedTypes);
            Assert.All(list.Rules, rule =>
            {
                Assert.NotNull(rule.Currency);
                Assert.True(rule.IsActive);
                Assert.False(rule.PendingConfiguration);
            });

            var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
            Assert.Equal(
                ApprovalEvaluation.NotRequired,
                await approvals.EvaluateAsync(unitOfWork, ApprovalTypes.SalesQuoteDiscount, 14.99m, "VES"));
            Assert.Equal(
                ApprovalEvaluation.Required,
                await approvals.EvaluateAsync(unitOfWork, ApprovalTypes.SalesQuoteDiscount, 15m, "VES"));
            Assert.Equal(
                ApprovalEvaluation.Required,
                await approvals.EvaluateAsync(unitOfWork, ApprovalTypes.PurchasingPurchaseOrder, 20m, "USD"));
            Assert.Equal(
                ApprovalEvaluation.NotRequired,
                await approvals.EvaluateAsync(unitOfWork, ApprovalTypes.InventoryAdjustment, 0.49m, "USD"));
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = Context(unitOfWork);
            var events = await context.AuditEvents
                .Where(x => x.TenantId == tenant && x.Action == "approval.rule.configured")
                .ToListAsync();
            Assert.Equal(7, events.Count);
            var update = Assert.Single(events, x => x.EntityId == salesVesId && x.BeforeJson is not null);
            Assert.Equal("sales-ves-update", update.CorrelationId);
            using var before = JsonDocument.Parse(update.BeforeJson!);
            using var after = JsonDocument.Parse(update.AfterJson!);
            Assert.Equal(10m, before.RootElement.GetProperty("ThresholdAmount").GetDecimal());
            Assert.Equal(15m, after.RootElement.GetProperty("ThresholdAmount").GetDecimal());
            Assert.Equal("VES", after.RootElement.GetProperty("Currency").GetString());
            Assert.True(after.RootElement.GetProperty("IsActive").GetBoolean());
        }
    }

    [Fact]
    public async Task Member_cannot_configure_or_read_rules_while_admin_role_can()
    {
        var tenant = Guid.NewGuid();
        var member = Principal(tenant, "member");
        var administrator = Principal(tenant, "admin");
        var service = Administration();

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<AuthorizationException>(() => service.ConfigureRuleAsync(
                unitOfWork,
                member,
                ApprovalTypes.SalesQuoteDiscount,
                "VES",
                10m,
                "member-rule",
                "member-rule"));
            await unitOfWork.RollbackAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<AuthorizationException>(
                () => service.GetRulesAsync(unitOfWork, member));
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            var dto = await service.ConfigureRuleAsync(
                unitOfWork,
                administrator,
                ApprovalTypes.SalesQuoteDiscount,
                "VES",
                10m,
                "admin-rule",
                "admin-rule");
            Assert.Equal("VES", dto.Currency);
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = Context(unitOfWork);
            Assert.Equal(
                1,
                await context.ApprovalRules.CountAsync(x => x.TenantId == tenant));
        }
    }

    [Fact]
    public async Task Unknown_currency_type_or_threshold_is_rejected()
    {
        var tenant = Guid.NewGuid();
        var owner = Principal(tenant, "owner");
        var service = Administration();

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            foreach (var currency in new[] { "ABC", "ZZZ", "XXX", "XTS", "US" })
            {
                var exception = await Assert.ThrowsAsync<DomainException>(() => service.ConfigureRuleAsync(
                    unitOfWork,
                    owner,
                    ApprovalTypes.SalesQuoteDiscount,
                    currency,
                    10m,
                    $"bad-currency-{currency}",
                    $"bad-currency-{currency}"));
                Assert.Equal("APPROVAL_CURRENCY_INVALID", exception.Message);
            }

            var typeException = await Assert.ThrowsAsync<DomainException>(() => service.ConfigureRuleAsync(
                unitOfWork,
                owner,
                "unknown.type",
                "VES",
                10m,
                "bad-type",
                "bad-type"));
            Assert.Equal("APPROVAL_TYPE_INVALID", typeException.Message);

            var thresholdException = await Assert.ThrowsAsync<DomainException>(() => service.ConfigureRuleAsync(
                unitOfWork,
                owner,
                ApprovalTypes.SalesQuoteDiscount,
                "VES",
                -1m,
                "bad-threshold",
                "bad-threshold"));
            Assert.Equal("APPROVAL_THRESHOLD_INVALID", thresholdException.Message);
            await unitOfWork.RollbackAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = Context(unitOfWork);
            Assert.Equal(0, await context.ApprovalRules.CountAsync(x => x.TenantId == tenant));
        }
    }

    [Fact]
    public async Task Rule_configuration_is_idempotent_and_changes_the_request_hash()
    {
        var tenant = Guid.NewGuid();
        var owner = Principal(tenant, "owner");
        var service = Administration();
        ApprovalRuleDto first;

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            first = await service.ConfigureRuleAsync(
                unitOfWork,
                owner,
                ApprovalTypes.PurchasingPurchaseOrder,
                "USD",
                100m,
                "idempotent-rule",
                "idempotent-rule");
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            var replay = await service.ConfigureRuleAsync(
                unitOfWork,
                owner,
                ApprovalTypes.PurchasingPurchaseOrder,
                "USD",
                100m,
                "idempotent-rule",
                "idempotent-rule");
            Assert.Equal(first, replay);
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<IdempotencyConflictException>(() => service.ConfigureRuleAsync(
                unitOfWork,
                owner,
                ApprovalTypes.PurchasingPurchaseOrder,
                "USD",
                101m,
                "idempotent-rule",
                "idempotent-rule"));
            await unitOfWork.RollbackAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = Context(unitOfWork);
            Assert.Equal(1, await context.ApprovalRules.CountAsync(x => x.TenantId == tenant));
            Assert.Equal(
                1,
                await context.AuditEvents.CountAsync(
                    x => x.TenantId == tenant && x.Action == "approval.rule.configured"));
        }
    }

    [Fact]
    public async Task Legacy_rule_without_currency_is_listed_as_pending_and_not_activated()
    {
        var tenant = Guid.NewGuid();
        var owner = Principal(tenant, "owner");
        var service = Administration();
        var legacyId = Guid.NewGuid();

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = Context(unitOfWork);
            context.ApprovalRules.Add(new ApprovalRule
            {
                Id = legacyId,
                TenantId = tenant,
                Type = ApprovalTypes.InventoryAdjustment,
                Currency = null,
                ThresholdAmount = 5m,
                IsActive = false
            });
            await context.SaveChangesAsync();
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            var list = await service.GetRulesAsync(unitOfWork, owner);
            var legacy = Assert.Single(list.Rules);
            Assert.Equal(legacyId, legacy.Id);
            Assert.Null(legacy.Currency);
            Assert.False(legacy.IsActive);
            Assert.True(legacy.PendingConfiguration);
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.ConfigureRuleAsync(
                unitOfWork,
                owner,
                ApprovalTypes.InventoryAdjustment,
                "VES",
                5m,
                "configure-inventory-ves",
                "configure-inventory-ves");
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            var list = await service.GetRulesAsync(unitOfWork, owner);
            Assert.Equal(2, list.Rules.Count);
            var legacy = Assert.Single(list.Rules, x => x.Id == legacyId);
            Assert.Null(legacy.Currency);
            Assert.False(legacy.IsActive);
            Assert.True(legacy.PendingConfiguration);
            var configured = Assert.Single(list.Rules, x => x.Currency == "VES");
            Assert.True(configured.IsActive);
            Assert.Equal(5m, configured.ThresholdAmount);
        }
    }

    [Fact]
    public async Task Configuration_is_tenant_scoped()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var ownerA = Principal(tenantA, "owner");
        var ownerB = Principal(tenantB, "owner");
        var service = Administration();

        await using (var unitOfWork = await BeginAsync(tenantA))
        {
            await service.ConfigureRuleAsync(
                unitOfWork,
                ownerA,
                ApprovalTypes.PurchasingPurchaseOrder,
                "VES",
                100m,
                "tenant-a-rule",
                "tenant-a-rule");
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenantB))
        {
            await service.ConfigureRuleAsync(
                unitOfWork,
                ownerB,
                ApprovalTypes.PurchasingPurchaseOrder,
                "VES",
                200m,
                "tenant-b-rule",
                "tenant-b-rule");
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenantA))
        {
            var rules = (await service.GetRulesAsync(unitOfWork, ownerA)).Rules;
            var rule = Assert.Single(rules);
            Assert.Equal(100m, rule.ThresholdAmount);
            var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
            Assert.Equal(
                ApprovalEvaluation.Required,
                await approvals.EvaluateAsync(unitOfWork, ApprovalTypes.PurchasingPurchaseOrder, 150m, "VES"));
        }

        await using (var unitOfWork = await BeginAsync(tenantB))
        {
            var rules = (await service.GetRulesAsync(unitOfWork, ownerB)).Rules;
            var rule = Assert.Single(rules);
            Assert.Equal(200m, rule.ThresholdAmount);
            var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
            Assert.Equal(
                ApprovalEvaluation.NotRequired,
                await approvals.EvaluateAsync(unitOfWork, ApprovalTypes.PurchasingPurchaseOrder, 150m, "VES"));
        }
    }

    private static ApprovalRuleAdministrationService Administration()
        => new(new AuthorizationService(), new AuditService());

    private static SessionPrincipal Principal(Guid tenant, string role)
        => new(Guid.NewGuid(), tenant, $"{role}-{Guid.NewGuid():N}@example.test", role);

    private static PlatformDbContext Context(IUnitOfWork unitOfWork)
    {
        var context = new PlatformDbContext(unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);
        return context;
    }

    private async Task<IUnitOfWork> BeginAsync(Guid tenant)
        => await new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant);
}
