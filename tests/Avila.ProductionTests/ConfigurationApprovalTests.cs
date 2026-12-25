using Avila.Platform.Approvals;
using Avila.Platform.Authorization;
using Avila.Platform.Configuration;
using Avila.Platform.Identity;
using Avila.Platform.Persistence;
using Avila.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class ConfigurationApprovalTests
{
    private readonly ProductionFixture _fixture;

    public ConfigurationApprovalTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Setting_versions_select_by_effective_date_and_preserve_history()
    {
        var tenant = Guid.NewGuid();
        var owner = new SessionPrincipal(Guid.NewGuid(), tenant, "owner@example.test", "owner");
        var service = Configuration();

        var v1 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var v2 = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var v3 = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.PublishAsync(unitOfWork, owner, "tax.rate", "0.16", "internal-test", v1, v2);
            await service.PublishAsync(unitOfWork, owner, "tax.rate", "0.17", "internal-test", v2, v3);
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            var march = await service.GetEffectiveAsync(unitOfWork, "tax.rate", new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero));
            var july = await service.GetEffectiveAsync(unitOfWork, "tax.rate", new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero));
            Assert.Equal("0.16", march?.Value);
            Assert.Equal("0.17", july?.Value);

            var history = await service.GetHistoryAsync(unitOfWork, "tax.rate");
            Assert.Equal(2, history.Count);
            Assert.Equal(["internal-test", "internal-test"], history.Select(x => x.Source).ToArray());
        }

        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var update = new NpgsqlCommand(
            "UPDATE platform.setting_versions SET value = 'tampered' WHERE key = 'tax.rate'",
            connection);
        var exception = await Assert.ThrowsAsync<PostgresException>(
            async () => await update.ExecuteNonQueryAsync());
        Assert.Equal("42501", exception.SqlState);
    }

    [Fact]
    public async Task Member_cannot_publish_settings()
    {
        var tenant = Guid.NewGuid();
        var member = new SessionPrincipal(Guid.NewGuid(), tenant, "member@example.test", "member");
        var service = Configuration();

        await using var unitOfWork = await BeginAsync(tenant);
        await Assert.ThrowsAsync<AuthorizationException>(() => service.PublishAsync(
            unitOfWork,
            member,
            "tax.rate",
            "0.16",
            "internal-test",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddDays(1)));
        await unitOfWork.RollbackAsync();
    }

    [Fact]
    public async Task Missing_approval_blocks_operation_and_segregation_is_enforced()
    {
        var tenant = Guid.NewGuid();
        var requester = new SessionPrincipal(Guid.NewGuid(), tenant, "requester@example.test", "owner");
        var approver = new SessionPrincipal(Guid.NewGuid(), tenant, "approver@example.test", "owner");
        var entityId = Guid.NewGuid();
        var service = Approvals();

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.ConfigureRuleAsync(unitOfWork, requester, "purchase", "USD", 1000m);
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<ApprovalRequiredException>(() => service.EnsureApprovedAsync(
                unitOfWork,
                "purchase",
                Guid.NewGuid(),
                1500m,
                "USD"));
            await Assert.ThrowsAsync<ApprovalRequiredException>(() => service.EnsureApprovedAsync(
                unitOfWork,
                "purchase",
                Guid.NewGuid(),
                1500m,
                "USD"));
        }

        Guid requestId;
        await using (var unitOfWork = await BeginAsync(tenant))
        {
            requestId = await service.RequestAsync(
                unitOfWork,
                requester,
                "purchase",
                entityId,
                1500m,
                "USD",
                "Over threshold");
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<Avila.SharedKernel.DomainException>(() => service.DecideAsync(
                unitOfWork,
                requester,
                requestId,
                true,
                "Self approval"));
            await unitOfWork.RollbackAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.DecideAsync(unitOfWork, approver, requestId, true, "Approved by second owner");
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.EnsureApprovedAsync(unitOfWork, "purchase", entityId, 1500m, "USD");
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = new PlatformDbContext(
                unitOfWork.OptionsFor<PlatformDbContext>("platform"));
            unitOfWork.Enlist(context);
            var actions = await context.AuditEvents.Select(x => x.Action).ToListAsync();
            Assert.Contains("approval.requested", actions);
            Assert.Contains("approval.approved", actions);
        }
    }

    [Fact]
    public async Task Setting_and_approval_changes_are_audited()
    {
        var tenant = Guid.NewGuid();
        var owner = new SessionPrincipal(Guid.NewGuid(), tenant, "owner@example.test", "owner");
        var service = Configuration();

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.SetPreferenceAsync(unitOfWork, owner, "locale", "es-VE");
            await service.PublishAsync(
                unitOfWork,
                owner,
                "inventory.cost.method",
                "average",
                "internal-test",
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddDays(30));
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = new PlatformDbContext(
                unitOfWork.OptionsFor<PlatformDbContext>("platform"));
            unitOfWork.Enlist(context);
            var actions = await context.AuditEvents.Select(x => x.Action).ToListAsync();
            Assert.Contains("tenant.preference.updated", actions);
            Assert.Contains("setting.version.published", actions);
        }
    }

    [Fact]
    public async Task Approval_without_currency_rule_reports_missing_and_does_not_require_approval()
    {
        var tenant = Guid.NewGuid();
        var service = Approvals();

        await using var unitOfWork = await BeginAsync(tenant);
        Assert.Equal(
            ApprovalEvaluation.RuleMissing,
            await service.EvaluateAsync(unitOfWork, "purchase", 500m, "USD"));
        await service.EnsureApprovedAsync(unitOfWork, "purchase", Guid.NewGuid(), 500m, "USD");
    }

    [Fact]
    public async Task Currency_thresholds_are_independent_and_tenant_scoped()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var owner = new SessionPrincipal(Guid.NewGuid(), tenant, "owner@example.test", "owner");
        var otherOwner = new SessionPrincipal(Guid.NewGuid(), otherTenant, "other@example.test", "owner");
        var service = Approvals();

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.ConfigureRuleAsync(unitOfWork, owner, "purchase", "VES", 1000m);
            await service.ConfigureRuleAsync(unitOfWork, owner, "purchase", "USD", 100m);
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(otherTenant))
        {
            await service.ConfigureRuleAsync(unitOfWork, otherOwner, "purchase", "VES", 50m);
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            Assert.Equal(
                ApprovalEvaluation.NotRequired,
                await service.EvaluateAsync(unitOfWork, "purchase", 999.99m, "VES"));
            Assert.Equal(
                ApprovalEvaluation.Required,
                await service.EvaluateAsync(unitOfWork, "purchase", 1000m, "VES"));
            Assert.Equal(
                ApprovalEvaluation.NotRequired,
                await service.EvaluateAsync(unitOfWork, "purchase", 99.99m, "USD"));
            Assert.Equal(
                ApprovalEvaluation.Required,
                await service.EvaluateAsync(unitOfWork, "purchase", 100m, "USD"));
            Assert.Equal(
                ApprovalEvaluation.RuleMissing,
                await service.EvaluateAsync(unitOfWork, "purchase", 100m, "EUR"));
        }

        await using (var unitOfWork = await BeginAsync(otherTenant))
        {
            Assert.Equal(
                ApprovalEvaluation.Required,
                await service.EvaluateAsync(unitOfWork, "purchase", 200m, "VES"));
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            Assert.Equal(
                ApprovalEvaluation.NotRequired,
                await service.EvaluateAsync(unitOfWork, "purchase", 200m, "VES"));
        }
    }

    [Fact]
    public async Task Legacy_rule_without_currency_is_pending_and_ignored()
    {
        var tenant = Guid.NewGuid();
        var owner = new SessionPrincipal(Guid.NewGuid(), tenant, "owner@example.test", "owner");
        var service = Approvals();
        var legacyId = Guid.NewGuid();

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = new PlatformDbContext(
                unitOfWork.OptionsFor<PlatformDbContext>("platform"));
            unitOfWork.Enlist(context);
            context.ApprovalRules.Add(new ApprovalRule
            {
                Id = legacyId,
                TenantId = tenant,
                Type = "purchase",
                Currency = null,
                ThresholdAmount = 1m,
                IsActive = false
            });
            await context.SaveChangesAsync();
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.ConfigureRuleAsync(unitOfWork, owner, "purchase", "VES", 500m);
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            Assert.Equal(
                ApprovalEvaluation.RuleMissing,
                await service.EvaluateAsync(unitOfWork, "purchase", 600m, "USD"));
            Assert.Equal(
                ApprovalEvaluation.Required,
                await service.EvaluateAsync(unitOfWork, "purchase", 500m, "VES"));

            await using var context = new PlatformDbContext(
                unitOfWork.OptionsFor<PlatformDbContext>("platform"));
            unitOfWork.Enlist(context);
            var legacy = await context.ApprovalRules.SingleAsync(x => x.Id == legacyId);
            Assert.Null(legacy.Currency);
            Assert.False(legacy.IsActive);
            var configured = await context.ApprovalRules.SingleAsync(
                x => x.Type == "purchase" && x.Currency == "VES");
            Assert.Equal(500m, configured.ThresholdAmount);
            Assert.True(configured.IsActive);
            Assert.Equal(2, await context.ApprovalRules.CountAsync(x => x.Type == "purchase"));
        }
    }

    [Fact]
    public async Task Rule_without_currency_cannot_be_active()
    {
        var tenant = Guid.NewGuid();

        await using var unitOfWork = await BeginAsync(tenant);
        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);
        context.ApprovalRules.Add(new ApprovalRule
        {
            Id = Guid.NewGuid(),
            TenantId = tenant,
            Type = "purchase",
            Currency = null,
            ThresholdAmount = 10m,
            IsActive = true
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        await unitOfWork.RollbackAsync();
    }

    [Fact]
    public async Task Duplicate_currency_rule_is_rejected_by_database()
    {
        var tenant = Guid.NewGuid();
        var owner = new SessionPrincipal(Guid.NewGuid(), tenant, "owner@example.test", "owner");
        var service = Approvals();

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.ConfigureRuleAsync(unitOfWork, owner, "purchase", "VES", 100m);
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = new PlatformDbContext(
                unitOfWork.OptionsFor<PlatformDbContext>("platform"));
            unitOfWork.Enlist(context);
            context.ApprovalRules.Add(new ApprovalRule
            {
                Id = Guid.NewGuid(),
                TenantId = tenant,
                Type = "purchase",
                Currency = "VES",
                ThresholdAmount = 200m,
                IsActive = true
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
            await unitOfWork.RollbackAsync();
        }
    }

    [Fact]
    public async Task Rule_configuration_updates_the_same_currency_rule()
    {
        var tenant = Guid.NewGuid();
        var owner = new SessionPrincipal(Guid.NewGuid(), tenant, "owner@example.test", "owner");
        var service = Approvals();
        Guid first;
        Guid second;

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            first = await service.ConfigureRuleAsync(unitOfWork, owner, "purchase", "VES", 100m);
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            second = await service.ConfigureRuleAsync(unitOfWork, owner, "purchase", "VES", 200m);
            await unitOfWork.CommitAsync();
        }

        Assert.Equal(first, second);
        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await using var context = new PlatformDbContext(
                unitOfWork.OptionsFor<PlatformDbContext>("platform"));
            unitOfWork.Enlist(context);
            var rule = await context.ApprovalRules.SingleAsync(x => x.Type == "purchase");
            Assert.Equal("VES", rule.Currency);
            Assert.Equal(200m, rule.ThresholdAmount);
        }
    }

    [Fact]
    public async Task Approval_request_must_match_currency_and_amount()
    {
        var tenant = Guid.NewGuid();
        var requester = new SessionPrincipal(Guid.NewGuid(), tenant, "requester@example.test", "owner");
        var approver = new SessionPrincipal(Guid.NewGuid(), tenant, "approver@example.test", "owner");
        var service = Approvals();
        var entityId = Guid.NewGuid();

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.ConfigureRuleAsync(unitOfWork, requester, "purchase", "USD", 1000m);
            await service.ConfigureRuleAsync(unitOfWork, requester, "purchase", "VES", 1000m);
            await unitOfWork.CommitAsync();
        }

        Guid requestId;
        await using (var unitOfWork = await BeginAsync(tenant))
        {
            requestId = await service.RequestAsync(
                unitOfWork,
                requester,
                "purchase",
                entityId,
                1500m,
                "USD",
                "Over threshold");
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.DecideAsync(unitOfWork, approver, requestId, true, "Approved");
            await unitOfWork.CommitAsync();
        }

        await using (var unitOfWork = await BeginAsync(tenant))
        {
            await service.EnsureApprovedAsync(unitOfWork, "purchase", entityId, 1500m, "USD");
            await Assert.ThrowsAsync<ApprovalRequiredException>(() => service.EnsureApprovedAsync(
                unitOfWork,
                "purchase",
                entityId,
                1500m,
                "VES"));
            await service.EnsureRequestApprovedAsync(
                unitOfWork,
                requestId,
                "purchase",
                1500m,
                "USD");
            await Assert.ThrowsAsync<Avila.SharedKernel.DomainException>(() => service.EnsureRequestApprovedAsync(
                unitOfWork,
                requestId,
                "purchase",
                1500m,
                "VES"));
        }
    }

    private ConfigurationService Configuration()
        => new(new AuthorizationService(), new AuditService());

    private ApprovalService Approvals()
        => new(new AuthorizationService(), new AuditService());

    private async Task<IUnitOfWork> BeginAsync(Guid tenant)
        => await new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant);
}
