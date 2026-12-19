using System.Text.Json;
using Avila.Platform.Exporting;
using Avila.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Billing;

public sealed class BillingExportContributor : ITenantExportContributor
{
    public string ModuleKey => "billing";
    public int Order => 30;
    public int SchemaVersion => 3;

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

        var invoices = await db.Invoices
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(invoices.Select(x => new TenantExportRecord(
            "invoice", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PartyId,
                x.OrderId,
                x.OrderNumber,
                x.Number,
                x.Status,
                x.Currency,
                x.TaxSnapshotId,
                x.TaxPoint,
                x.Subtotal,
                x.TaxTotal,
                x.Total,
                x.TaxValidationStatus,
                x.CreatedBy,
                x.CorrelationId,
                x.CreatedAt
            }))));

        var invoiceLines = await db.InvoiceLines
            .OrderBy(x => x.InvoiceId)
            .ThenBy(x => x.LineNumber)
            .ToListAsync(cancellationToken);
        records.AddRange(invoiceLines.Select(x => new TenantExportRecord(
            "invoice_line", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.InvoiceId,
                x.LineNumber,
                x.OrderLineId,
                x.ReservationId,
                x.ItemId,
                x.Description,
                x.Quantity,
                x.UnitPrice,
                x.DiscountAmount,
                x.CategoryCode,
                x.BaseAmount,
                x.TaxTotal,
                x.TotalAmount
            }))));

        var creditNotes = await db.CreditNotes
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(creditNotes.Select(x => new TenantExportRecord(
            "credit_note", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PartyId,
                x.InvoiceId,
                x.InvoiceNumber,
                x.Number,
                x.Status,
                x.Currency,
                x.Reason,
                x.TaxSnapshotId,
                x.TaxValidationStatus,
                x.Subtotal,
                x.TaxTotal,
                x.Total,
                x.CreatedBy,
                x.CorrelationId,
                x.CreatedAt
            }))));

        var creditNoteLines = await db.CreditNoteLines
            .OrderBy(x => x.CreditNoteId)
            .ThenBy(x => x.LineNumber)
            .ToListAsync(cancellationToken);
        records.AddRange(creditNoteLines.Select(x => new TenantExportRecord(
            "credit_note_line", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CreditNoteId,
                x.InvoiceLineId,
                x.LineNumber,
                x.ItemId,
                x.Description,
                x.Quantity,
                x.UnitPrice,
                x.BaseAmount,
                x.TaxTotal,
                x.TotalAmount
            }))));

        var debitNotes = await db.DebitNotes
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(debitNotes.Select(x => new TenantExportRecord(
            "debit_note", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PartyId,
                x.InvoiceId,
                x.InvoiceNumber,
                x.Number,
                x.Status,
                x.Currency,
                x.Reason,
                x.TaxPoint,
                x.TaxSnapshotId,
                x.TaxValidationStatus,
                x.Subtotal,
                x.TaxTotal,
                x.Total,
                x.CreatedBy,
                x.CorrelationId,
                x.CreatedAt
            }))));

        var debitNoteLines = await db.DebitNoteLines
            .OrderBy(x => x.DebitNoteId)
            .ThenBy(x => x.LineNumber)
            .ToListAsync(cancellationToken);
        records.AddRange(debitNoteLines.Select(x => new TenantExportRecord(
            "debit_note_line", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.DebitNoteId,
                x.LineNumber,
                x.ItemId,
                x.Description,
                x.Quantity,
                x.UnitPrice,
                x.DiscountAmount,
                x.CategoryCode,
                x.BaseAmount,
                x.TaxTotal,
                x.TotalAmount
            }))));

        var consumptions = await db.BillingEventConsumptions
            .OrderBy(x => x.ConsumedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(consumptions.Select(x => new TenantExportRecord(
            "billing_event_consumption", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.EventId,
                x.EventType,
                x.DocumentId,
                x.DocumentType,
                x.ConsumedAt
            }))));

        var receivables = await db.Receivables
            .OrderBy(x => x.DocumentDate)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(receivables.Select(x => new TenantExportRecord(
            "receivable", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PartyId,
                x.InvoiceId,
                x.InvoiceNumber,
                x.OrderId,
                x.SourceType,
                x.SourceId,
                x.SourceNumber,
                x.EventId,
                x.Currency,
                x.DocumentDate,
                x.DueDate,
                x.Description,
                x.OriginalAmount,
                x.OpenAmount,
                x.Status,
                x.Version
            }))));

        var collections = await db.ReceivableCollections
            .OrderBy(x => x.CollectionDate)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(collections.Select(x => new TenantExportRecord(
            "receivable_collection", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PartyId,
                x.Currency,
                x.CollectionDate,
                x.Amount,
                x.Reference,
                x.SourceType,
                x.SourceId,
                x.CreatedBy,
                x.CorrelationId,
                x.Status,
                x.Version
            }))));

        var allocations = await db.ReceivableAllocations
            .OrderBy(x => x.CollectionId)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(allocations.Select(x => new TenantExportRecord(
            "receivable_allocation", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CollectionId,
                x.ReceivableId,
                x.Amount
            }))));

        var creditApplications = await db.ReceivableCreditApplications
            .OrderBy(x => x.CreditReceivableId)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(creditApplications.Select(x => new TenantExportRecord(
            "receivable_credit_application", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CreditReceivableId,
                x.TargetReceivableId,
                x.Amount,
                x.SourceType,
                x.SourceId
            }))));

        var receivableConsumptions = await db.ReceivableEventConsumptions
            .OrderBy(x => x.ConsumedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(receivableConsumptions.Select(x => new TenantExportRecord(
            "receivable_event_consumption", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.EventId,
                x.EventType,
                x.ReceivableId,
                x.ConsumedAt
            }))));

        return new TenantExportSection(ModuleKey, SchemaVersion, records);
    }
}
