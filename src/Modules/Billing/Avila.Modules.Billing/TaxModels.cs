namespace Avila.Modules.Billing;

public sealed class TaxRuleVersion
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string TaxType { get; set; } = string.Empty;
    public string TaxCode { get; set; } = string.Empty;
    public string CategoryCode { get; set; } = string.Empty;
    public decimal Rate { get; set; }
    public bool IsExempt { get; set; }
    public string LegalSource { get; set; } = string.Empty;
    public string ValidationStatus { get; set; } = string.Empty;
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public int VersionNumber { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TaxSnapshot
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string DocumentType { get; set; } = string.Empty;
    public Guid DocumentId { get; set; }
    public string Currency { get; set; } = string.Empty;
    public DateTimeOffset TaxPoint { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public string ValidationStatus { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TaxSnapshotLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SnapshotId { get; set; }
    public int LineNumber { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal BaseAmount { get; set; }
    public string CategoryCode { get; set; } = string.Empty;
}

public sealed class TaxSnapshotTax
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SnapshotId { get; set; }
    public Guid LineId { get; set; }
    public string TaxType { get; set; } = string.Empty;
    public string TaxCode { get; set; } = string.Empty;
    public string CategoryCode { get; set; } = string.Empty;
    public Guid RuleVersionId { get; set; }
    public int RuleVersionNumber { get; set; }
    public decimal Rate { get; set; }
    public bool IsExempt { get; set; }
    public decimal TaxableBase { get; set; }
    public decimal TaxAmount { get; set; }
    public string LegalSource { get; set; } = string.Empty;
    public string ValidationStatus { get; set; } = string.Empty;
}
