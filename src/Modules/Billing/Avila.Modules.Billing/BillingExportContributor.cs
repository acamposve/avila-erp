using System.Text.Json;
using Avila.Platform.Exporting;
using Avila.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Billing;

public sealed class BillingExportContributor : ITenantExportContributor
{
    public string ModuleKey => "billing";
    public int Order => 30;
    public int SchemaVersion => 1;

    public async Task<TenantExportSection> ExportAsync(
        IUnitOfWork unitOfWork,
        TenantExportContext context,
        CancellationToken cancellationToken = default)
    {
        await using var db = new BillingDbContext(
            unitOfWork.OptionsFor<BillingDbContext>("billing"));
        unitOfWork.Enlist(db);

        var records = new List<TenantExportRecord>();
        var drafts = await db.InvoiceDrafts
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(drafts.Select(x => new TenantExportRecord(
            "invoice_draft", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.OrderId,
                x.PartyId,
                x.Status,
                x.Subtotal,
                x.TaxTotal,
                x.Total,
                x.Currency,
                x.CreatedAt
            }))));

        var draftLines = await db.InvoiceDraftLines
            .OrderBy(x => x.InvoiceDraftId)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(draftLines.Select(x => new TenantExportRecord(
            "invoice_draft_line", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.InvoiceDraftId,
                x.ItemId,
                x.Description,
                x.Quantity,
                x.UnitPrice,
                x.TaxRate,
                x.LineTotal
            }))));

        var rules = await db.TaxRuleVersions
            .OrderBy(x => x.TaxType)
            .ThenBy(x => x.TaxCode)
            .ThenBy(x => x.CategoryCode)
            .ThenBy(x => x.VersionNumber)
            .ToListAsync(cancellationToken);
        records.AddRange(rules.Select(x => new TenantExportRecord(
            "tax_rule_version", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.TaxType,
                x.TaxCode,
                x.CategoryCode,
                x.Rate,
                x.IsExempt,
                x.LegalSource,
                x.ValidationStatus,
                x.EffectiveFrom,
                x.EffectiveTo,
                x.VersionNumber,
                x.CreatedBy,
                x.CreatedAt
            }))));

        var snapshots = await db.TaxSnapshots
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(snapshots.Select(x => new TenantExportRecord(
            "tax_snapshot", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.DocumentType,
                x.DocumentId,
                x.Currency,
                x.TaxPoint,
                x.Subtotal,
                x.TaxTotal,
                x.Total,
                x.ValidationStatus,
                x.CorrelationId,
                x.CreatedAt
            }))));

        var snapshotLines = await db.TaxSnapshotLines
            .OrderBy(x => x.SnapshotId)
            .ThenBy(x => x.LineNumber)
            .ToListAsync(cancellationToken);
        records.AddRange(snapshotLines.Select(x => new TenantExportRecord(
            "tax_snapshot_line", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.SnapshotId,
                x.LineNumber,
                x.Description,
                x.Quantity,
                x.UnitPrice,
                x.DiscountAmount,
                x.BaseAmount,
                x.CategoryCode
            }))));

        var snapshotTaxes = await db.TaxSnapshotTaxes
            .OrderBy(x => x.SnapshotId)
            .ThenBy(x => x.LineId)
            .ThenBy(x => x.TaxType)
            .ThenBy(x => x.TaxCode)
            .ToListAsync(cancellationToken);
        records.AddRange(snapshotTaxes.Select(x => new TenantExportRecord(
            "tax_snapshot_tax", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.SnapshotId,
                x.LineId,
                x.TaxType,
                x.TaxCode,
                x.CategoryCode,
                x.RuleVersionId,
                x.RuleVersionNumber,
                x.Rate,
                x.IsExempt,
                x.TaxableBase,
                x.TaxAmount,
                x.LegalSource,
                x.ValidationStatus
            }))));

        return new TenantExportSection(ModuleKey, SchemaVersion, records);
    }
}
