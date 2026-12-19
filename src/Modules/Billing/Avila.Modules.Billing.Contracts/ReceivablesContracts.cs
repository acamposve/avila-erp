using Avila.Platform.Identity;
using Avila.Platform.Tenancy;

namespace Avila.Modules.Billing.Contracts;

public sealed record ConsumeReceivableEventCommand(
    Guid EventId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record ReceivableAllocationInput(
    Guid ReceivableId,
    decimal Amount);

public sealed record RegisterReceivableCollectionCommand(
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    DateOnly CollectionDate,
    decimal Amount,
    string Reference,
    IReadOnlyList<ReceivableAllocationInput> Allocations,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record ReceivableCreditAllocationInput(
    Guid TargetReceivableId,
    decimal Amount);

public sealed record ApplyReceivableCreditCommand(
    Guid CreditReceivableId,
    IReadOnlyList<ReceivableCreditAllocationInput> Allocations,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record ReceivableDto(
    Guid Id,
    Guid CompanyId,
    Guid PartyId,
    Guid InvoiceId,
    string InvoiceNumber,
    Guid? OrderId,
    string SourceType,
    Guid SourceId,
    string SourceNumber,
    string Currency,
    DateOnly DocumentDate,
    DateOnly? DueDate,
    string Description,
    decimal OriginalAmount,
    decimal OpenAmount,
    string Status,
    int Version);

public sealed record ReceivableCollectionAllocationDto(
    Guid Id,
    Guid ReceivableId,
    decimal Amount);

public sealed record ReceivableCollectionDto(
    Guid Id,
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    DateOnly CollectionDate,
    decimal Amount,
    string Reference,
    string SourceType,
    Guid SourceId,
    IReadOnlyList<ReceivableCollectionAllocationDto> Allocations);

public sealed record ReceivableCreditApplicationDto(
    Guid Id,
    Guid CreditReceivableId,
    Guid TargetReceivableId,
    decimal Amount);

public sealed record ReceivableCreditResultDto(
    Guid CreditReceivableId,
    decimal CreditOpenAmount,
    IReadOnlyList<ReceivableCreditApplicationDto> Applications);

public sealed record ReceivableAgingRowDto(
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    decimal Current,
    decimal Days1To30,
    decimal Days31To60,
    decimal Days61To90,
    decimal Over90,
    decimal OpenCredits,
    decimal NetOpen);

public interface IReceivablesModule
{
    Task<ReceivableDto> ConsumeOutboxEventAsync(
        IUnitOfWork unitOfWork,
        ConsumeReceivableEventCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<ReceivableCollectionDto> RegisterCollectionAsync(
        IUnitOfWork unitOfWork,
        RegisterReceivableCollectionCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<ReceivableCreditResultDto> ApplyCreditAsync(
        IUnitOfWork unitOfWork,
        ApplyReceivableCreditCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<ReceivableDto?> GetReceivableAsync(
        IUnitOfWork unitOfWork,
        Guid receivableId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReceivableDto>> GetOpenReceivablesAsync(
        IUnitOfWork unitOfWork,
        Guid? companyId = null,
        Guid? partyId = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReceivableAgingRowDto>> GetAgingAsync(
        IUnitOfWork unitOfWork,
        DateOnly asOfDate,
        Guid? companyId = null,
        Guid? partyId = null,
        CancellationToken cancellationToken = default);

    Task<decimal> GetOpenBalanceAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        Guid partyId,
        string currency,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetInvoicedOrderIdsAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        Guid partyId,
        string currency,
        CancellationToken cancellationToken = default);
}
