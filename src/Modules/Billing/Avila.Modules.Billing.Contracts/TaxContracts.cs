using Avila.Platform.Identity;
using Avila.Platform.Tenancy;

namespace Avila.Modules.Billing.Contracts;

public static class TaxValidationStatuses
{
    public const string Pending = "PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE";
    public const string Verified = "VERIFICADA";
}

public sealed record PublishTaxRuleCommand(
    string TaxType,
    string TaxCode,
    string? CategoryCode,
    decimal Rate,
    bool IsExempt,
    string LegalSource,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo,
    string IdempotencyKey,
    string CorrelationId);

public sealed record TaxRuleVersionDto(
    Guid Id,
    string TaxType,
    string TaxCode,
    string CategoryCode,
    decimal Rate,
    bool IsExempt,
    string LegalSource,
    string ValidationStatus,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo,
    int VersionNumber,
    Guid CreatedBy,
    DateTimeOffset CreatedAt);

public sealed record TaxRuleSelection(string TaxType, string TaxCode);

public sealed record TaxCalculationLineInput(
    int LineNumber,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    IReadOnlyList<TaxRuleSelection> Taxes);

public sealed record CalculateTaxCommand(
    string Currency,
    DateTimeOffset TaxPoint,
    IReadOnlyList<TaxCalculationLineInput> Lines);

public sealed record TaxComponentDto(
    string TaxType,
    string TaxCode,
    string CategoryCode,
    Guid RuleVersionId,
    int RuleVersionNumber,
    decimal Rate,
    bool IsExempt,
    decimal TaxableBase,
    decimal TaxAmount,
    string LegalSource,
    string ValidationStatus);

public sealed record TaxLineResultDto(
    int LineNumber,
    string Description,
    decimal BaseAmount,
    IReadOnlyList<TaxComponentDto> Taxes,
    decimal TaxTotal);

public sealed record TaxCalculationResultDto(
    string Currency,
    DateTimeOffset TaxPoint,
    decimal Subtotal,
    decimal TaxTotal,
    decimal Total,
    string ValidationStatus,
    IReadOnlyList<TaxLineResultDto> Lines);

public sealed record CreateTaxSnapshotCommand(
    string DocumentType,
    Guid DocumentId,
    string Currency,
    DateTimeOffset TaxPoint,
    IReadOnlyList<TaxCalculationLineInput> Lines,
    string IdempotencyKey,
    string CorrelationId);

public sealed record TaxSnapshotLineDto(
    int LineNumber,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal BaseAmount,
    string CategoryCode,
    IReadOnlyList<TaxComponentDto> Taxes);

public sealed record TaxSnapshotDto(
    Guid Id,
    string DocumentType,
    Guid DocumentId,
    string Currency,
    DateTimeOffset TaxPoint,
    decimal Subtotal,
    decimal TaxTotal,
    decimal Total,
    string ValidationStatus,
    IReadOnlyList<TaxSnapshotLineDto> Lines,
    DateTimeOffset CreatedAt);

public partial interface IBillingModule
{
    Task<TaxRuleVersionDto> PublishTaxRuleAsync(
        IUnitOfWork unitOfWork,
        PublishTaxRuleCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<TaxRuleVersionDto?> GetEffectiveTaxRuleAsync(
        IUnitOfWork unitOfWork,
        string taxType,
        string taxCode,
        string? categoryCode,
        DateTimeOffset at,
        CancellationToken cancellationToken = default);

    Task<TaxCalculationResultDto> CalculateTaxAsync(
        IUnitOfWork unitOfWork,
        CalculateTaxCommand command,
        CancellationToken cancellationToken = default);

    Task<TaxSnapshotDto> CreateTaxSnapshotAsync(
        IUnitOfWork unitOfWork,
        CreateTaxSnapshotCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<TaxSnapshotDto?> GetTaxSnapshotAsync(
        IUnitOfWork unitOfWork,
        string documentType,
        Guid documentId,
        CancellationToken cancellationToken = default);
}
