using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Platform.Approvals;

public sealed record ApprovalRuleListDto(
    IReadOnlyList<ApprovalRuleDto> Rules,
    IReadOnlyList<string> SupportedTypes);

/// <summary>
/// Central administrative configuration of tenant-wide approval rules. The
/// rule storage and configuration logic remain in <see cref="ApprovalService"/>;
/// this service adds the public RBAC and idempotency boundary shared by every
/// module, instead of duplicating configuration endpoints per module.
/// </summary>
public sealed class ApprovalRuleAdministrationService
{
    private readonly AuthorizationService _authorization;
    private readonly ApprovalService _approvals;

    public ApprovalRuleAdministrationService(
        AuthorizationService authorization,
        AuditService audit)
    {
        _authorization = authorization;
        _approvals = new ApprovalService(authorization, audit);
    }

    public async Task<ApprovalRuleDto> ConfigureRuleAsync(
        IUnitOfWork unitOfWork,
        SessionPrincipal actor,
        string type,
        string currency,
        decimal thresholdAmount,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey)
            || string.IsNullOrWhiteSpace(correlationId))
        {
            throw new DomainException("APPROVAL_RULE_INVALID");
        }

        if (thresholdAmount < 0m)
        {
            throw new DomainException("APPROVAL_THRESHOLD_INVALID");
        }

        var normalizedType = ApprovalTypes.Normalize(type);
        var normalizedCurrency = CurrencyCode.Normalize(currency, "APPROVAL_CURRENCY_INVALID");
        var threshold = Money.Round(thresholdAmount);

        await _authorization.EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AdministrationApprovalManage,
            correlationId: correlationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            idempotencyKey,
            "administration.approval_rule.configure",
            IdempotencyService.HashRequest(new
            {
                type = normalizedType,
                currency = normalizedCurrency,
                threshold
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<ApprovalRuleDto>(lease);
        }

        var ruleId = await _approvals.ConfigureRuleAsync(
            unitOfWork,
            actor,
            normalizedType,
            normalizedCurrency,
            threshold,
            cancellationToken,
            correlationId);
        var dto = await _approvals.GetRuleAsync(unitOfWork, ruleId, cancellationToken)
            ?? throw new DomainException("APPROVAL_RULE_NOT_FOUND");
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<ApprovalRuleListDto> GetRulesAsync(
        IUnitOfWork unitOfWork,
        SessionPrincipal actor,
        string? type = null,
        string? correlationId = null,
        CancellationToken cancellationToken = default)
    {
        await _authorization.EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AdministrationApprovalManage,
            correlationId: correlationId,
            cancellationToken: cancellationToken);
        var rules = await _approvals.GetRulesAsync(unitOfWork, type, cancellationToken);
        return new ApprovalRuleListDto(rules, ApprovalTypes.Supported);
    }
}
