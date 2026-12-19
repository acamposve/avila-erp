using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Platform.Exporting;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class TaxEngineTests
{
    private static readonly DateTimeOffset January = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly ProductionFixture _fixture;

    public TaxEngineTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Rules_resolve_by_effective_date_category_and_tenant()
    {
        var tenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var v1 = await PublishRuleAsync(
            tenant,
            actor,
            "VAT",
            "VAT",
            null,
            0.10m,
            false,
            January,
            February);
        var v2 = await PublishRuleAsync(
            tenant,
            actor,
            "VAT",
            "VAT",
            null,
            0.20m,
            false,
            February,
            null);
        var exempt = await PublishRuleAsync(
            tenant,
            actor,
            "VAT",
            "VAT",
            "EXEMPT",
            0m,
            true,
            January,
            null);

        Assert.Equal(1, v1.VersionNumber);
        Assert.Equal(2, v2.VersionNumber);
        Assert.Equal(TaxValidationStatuses.Pending, v1.ValidationStatus);
        Assert.True(exempt.IsExempt);

        await using (var unit = await BeginAsync(tenant))
        {
            var module = new BillingModule();
            var january = await module.GetEffectiveTaxRuleAsync(
                unit,
                "VAT",
                "VAT",
                "STANDARD",
                January.AddDays(10));
            var february = await module.GetEffectiveTaxRuleAsync(
                unit,
                "VAT",
                "VAT",
                "STANDARD",
                February.AddDays(10));
            var category = await module.GetEffectiveTaxRuleAsync(
                unit,
                "VAT",
                "VAT",
                "EXEMPT",
                February.AddDays(10));
            Assert.Equal(v1.Id, january!.Id);
            Assert.Equal(v2.Id, february!.Id);
            Assert.True(category!.IsExempt);
            Assert.Equal(0m, category.Rate);
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => new BillingModule().PublishTaxRuleAsync(
                unit,
                RuleCommand(
                    "VAT",
                    "VAT",
                    null,
                    0.15m,
                    false,
                    January.AddDays(10),
                    February.AddDays(1),
                    Guid.NewGuid().ToString("N")),
                actor));
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => new BillingModule().PublishTaxRuleAsync(
                unit,
                RuleCommand(
                    "VAT",
                    "VAT",
                    "EXEMPT",
                    0.05m,
                    true,
                    January,
                    null,
                    Guid.NewGuid().ToString("N")),
                actor));
        }

        await using (var unit = await BeginAsync(Guid.NewGuid()))
        {
            var other = await new BillingModule().GetEffectiveTaxRuleAsync(
                unit,
                "VAT",
                "VAT",
                null,
                January.AddDays(10));
            Assert.Null(other);
        }
    }

    [Fact]
    public async Task Calculation_snapshot_rounding_replay_and_immutability_are_deterministic()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var vat = await PublishRuleAsync(
            tenant,
            actor,
            "VAT",
            "VAT",
            null,
            0.16m,
            false,
            January,
            null);
        await PublishRuleAsync(
            tenant,
            actor,
            "VAT",
            "VAT",
            "EXEMPT",
            0m,
            true,
            January,
            null);
        var fee = await PublishRuleAsync(
            tenant,
            actor,
            "FINANCIAL",
            "FEE",
            null,
            0.03m,
            false,
            January,
            null);
        var lines = CalculationLines();

        TaxCalculationResultDto calculation;
        await using (var unit = await BeginAsync(tenant))
        {
            calculation = await new BillingModule().CalculateTaxAsync(
                unit,
                new CalculateTaxCommand("VES", January.AddDays(15), lines));
        }

        Assert.Equal(40.5000m, calculation.Subtotal);
        Assert.Equal(6.0950m, calculation.TaxTotal);
        Assert.Equal(46.5950m, calculation.Total);
        Assert.Equal(TaxValidationStatuses.Pending, calculation.ValidationStatus);
        Assert.Equal(3, calculation.Lines.Count);
        var firstVat = Assert.Single(
            calculation.Lines[0].Taxes,
            x => x.TaxType == "VAT");
        Assert.Equal(4.8000m, firstVat.TaxAmount);
        Assert.Equal(vat.Id, firstVat.RuleVersionId);
        var secondVat = Assert.Single(
            calculation.Lines[1].Taxes,
            x => x.TaxType == "VAT");
        Assert.True(secondVat.IsExempt);
        Assert.Equal(0m, secondVat.TaxAmount);
        var thirdFee = Assert.Single(
            calculation.Lines[2].Taxes,
            x => x.TaxType == "FINANCIAL");
        Assert.Equal(fee.Id, thirdFee.RuleVersionId);
        Assert.Equal(0.0150m, thirdFee.TaxAmount);

        var documentId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid().ToString("N");
        TaxSnapshotDto snapshot;
        await using (var unit = await BeginAsync(tenant))
        {
            snapshot = await new BillingModule().CreateTaxSnapshotAsync(
                unit,
                new CreateTaxSnapshotCommand(
                    "invoice",
                    documentId,
                    "VES",
                    January.AddDays(15),
                    lines,
                    idempotencyKey,
                    "tax-snapshot"),
                actor);
            await unit.CommitAsync();
        }

        Assert.Equal(snapshot.Subtotal, calculation.Subtotal);
        Assert.Equal(snapshot.TaxTotal, calculation.TaxTotal);
        Assert.Equal(snapshot.Total, calculation.Total);
        Assert.Equal(3, snapshot.Lines.Count);
        Assert.Equal(6, snapshot.Lines.Sum(x => x.Taxes.Count));
        Assert.Equal(TaxValidationStatuses.Pending, snapshot.ValidationStatus);

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await new BillingModule().CreateTaxSnapshotAsync(
                unit,
                new CreateTaxSnapshotCommand(
                    "invoice",
                    documentId,
                    "VES",
                    January.AddDays(15),
                    lines,
                    idempotencyKey,
                    "tax-snapshot"),
                actor);
            Assert.Equal(snapshot.Id, replay.Id);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var stored = await new BillingModule().GetTaxSnapshotAsync(
                unit,
                "invoice",
                documentId);
            Assert.Equal(snapshot.Id, stored!.Id);
            Assert.Equal(3, stored.Lines.Count);
        }

        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM billing.tax_snapshots WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'billing.tax_snapshot.captured'",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            var export = await new BillingExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenant));
            Assert.Contains(export.Records, x => x.Entity == "tax_rule_version");
            Assert.Contains(export.Records, x => x.Entity == "tax_snapshot");
            Assert.Contains(export.Records, x => x.Entity == "tax_snapshot_tax");
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            var export = await new BillingExportContributor().ExportAsync(
                unit,
                new TenantExportContext(otherTenant));
            Assert.DoesNotContain(export.Records, x => x.Entity == "tax_snapshot");
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Null(await new BillingModule().GetTaxSnapshotAsync(
                unit,
                "invoice",
                documentId));
            var ex = await Assert.ThrowsAsync<DomainException>(() => new BillingModule().CalculateTaxAsync(
                unit,
                new CalculateTaxCommand("VES", January.AddDays(15), lines)));
            Assert.Contains("TAX_RULE_NOT_FOUND", ex.Message);
        }

        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using (var updateRule = new NpgsqlCommand(
            "UPDATE billing.tax_rule_versions SET rate = rate WHERE id = @id",
            connection))
        {
            updateRule.Parameters.AddWithValue("id", vat.Id);
            var exception = await Assert.ThrowsAsync<PostgresException>(
                () => updateRule.ExecuteNonQueryAsync());
            Assert.Contains("append-only", exception.MessageText);
        }

        await using (var updateSnapshot = new NpgsqlCommand(
            "UPDATE billing.tax_snapshots SET total = total WHERE id = @id",
            connection))
        {
            updateSnapshot.Parameters.AddWithValue("id", snapshot.Id);
            var exception = await Assert.ThrowsAsync<PostgresException>(
                () => updateSnapshot.ExecuteNonQueryAsync());
            Assert.Contains("append-only", exception.MessageText);
        }
    }

    private static IReadOnlyList<TaxCalculationLineInput> CalculationLines()
        =>
        [
            new(
                1,
                "Standard",
                3m,
                10m,
                0m,
                "STANDARD",
                [new("VAT", "VAT"), new("FINANCIAL", "FEE")]),
            new(
                2,
                "Exempt",
                2m,
                5m,
                0m,
                "EXEMPT",
                [new("VAT", "VAT"), new("FINANCIAL", "FEE")]),
            new(
                3,
                "Rounded",
                1.5m,
                0.3333m,
                0m,
                "STANDARD",
                [new("VAT", "VAT"), new("FINANCIAL", "FEE")])
        ];

    private async Task<TaxRuleVersionDto> PublishRuleAsync(
        Guid tenant,
        SessionPrincipal actor,
        string taxType,
        string taxCode,
        string? category,
        decimal rate,
        bool isExempt,
        DateTimeOffset from,
        DateTimeOffset? to)
    {
        await using var unit = await BeginAsync(tenant);
        var rule = await new BillingModule().PublishTaxRuleAsync(
            unit,
            RuleCommand(
                taxType,
                taxCode,
                category,
                rate,
                isExempt,
                from,
                to,
                Guid.NewGuid().ToString("N")),
            actor);
        await unit.CommitAsync();
        return rule;
    }

    private static PublishTaxRuleCommand RuleCommand(
        string taxType,
        string taxCode,
        string? category,
        decimal rate,
        bool isExempt,
        DateTimeOffset from,
        DateTimeOffset? to,
        string idempotencyKey)
        => new(
            taxType,
            taxCode,
            category,
            rate,
            isExempt,
            "SYNTHETIC-TEST-SOURCE — PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE",
            from,
            to,
            idempotencyKey,
            "tax-rule-test");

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
}
