using Avila.Platform.Identity;
using Avila.Platform.Tenancy;

namespace Avila.Modules.Purchasing.Contracts;

public sealed record CreatePayableAdjustmentCommand(
    Guid SupplierId,
    Guid? PurchaseOrderId,
    string Currency,
    DateOnly DocumentDate,
    DateOnly? DueDate,
    decimal Amount,
    string Reason,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PayableAllocationInput(Guid PayableId, decimal Amount);

public sealed record RegisterPayablePaymentCommand(
    Guid SupplierId,
    string Currency,
    DateOnly PaymentDate,
    decimal Amount,
    string Reference,
    IReadOnlyList<PayableAllocationInput> Allocations,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PayableCreditAllocationInput(Guid TargetPayableId, decimal Amount);

public sealed record ApplyPayableCreditCommand(
    Guid CreditPayableId,
    IReadOnlyList<PayableCreditAllocationInput> Allocations,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record ConsumePayableEventCommand(
    Guid EventId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PayableDto(
    Guid Id,
    Guid SupplierId,
    Guid? PurchaseOrderId,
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

public sealed record PayablePaymentAllocationDto(
    Guid Id,
    Guid PayableId,
    decimal Amount);

public sealed record PayablePaymentDto(
    Guid Id,
    Guid SupplierId,
    string Currency,
    DateOnly PaymentDate,
    decimal Amount,
    string Reference,
    string SourceType,
    Guid SourceId,
    IReadOnlyList<PayablePaymentAllocationDto> Allocations);

public sealed record PayableCreditApplicationDto(
    Guid Id,
    Guid CreditPayableId,
    Guid TargetPayableId,
    decimal Amount);

public sealed record PayableCreditResultDto(
    Guid CreditPayableId,
    decimal CreditOpenAmount,
    IReadOnlyList<PayableCreditApplicationDto> Applications);

public sealed record PayableAgingRowDto(
    Guid SupplierId,
    string SupplierName,
    decimal Current,
    decimal Days1To30,
    decimal Days31To60,
    decimal Days61To90,
    decimal Over90,
    decimal OpenCredits,
    decimal NetOpen);

public interface IPayablesModule
{
    Task<PayableDto> CreateAdjustmentAsync(
        IUnitOfWork unitOfWork,
        CreatePayableAdjustmentCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<PayablePaymentDto> RegisterPaymentAsync(
        IUnitOfWork unitOfWork,
        RegisterPayablePaymentCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<PayableCreditResultDto> ApplyCreditAsync(
        IUnitOfWork unitOfWork,
        ApplyPayableCreditCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<PayableDto> ConsumeOutboxEventAsync(
        IUnitOfWork unitOfWork,
        ConsumePayableEventCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<PayableDto?> GetPayableAsync(
        IUnitOfWork unitOfWork,
        Guid payableId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PayableDto>> GetOpenPayablesAsync(
        IUnitOfWork unitOfWork,
        Guid? supplierId = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PayableAgingRowDto>> GetAgingAsync(
        IUnitOfWork unitOfWork,
        DateOnly asOfDate,
        Guid? supplierId = null,
        CancellationToken cancellationToken = default);
}
