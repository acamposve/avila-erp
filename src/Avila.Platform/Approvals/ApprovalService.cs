using Avila.Platform.Authorization;
using Avila.Platform.Identity;
using Avila.Platform.Persistence;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Avila.Platform.Approvals;

public sealed class ApprovalRequiredException : Exception
{
    public ApprovalRequiredException(string type, decimal amount, string? currency = null)
        : base(currency is null
            ? $"Approval is required for {type} at {amount}."
            : $"Approval is required for {type} at {currency} {amount}.")
    {
        Type = type;
        Amount = amount;
        Currency = currency;
    }

    public string Type { get; }
    public decimal Amount { get; }
    public string? Currency { get; }
}

/// <summary>
/// Result of evaluating an amount against the active policy for its currency.
/// <see cref="RuleMissing"/> is explicit so callers can choose the policy for
/// their module instead of silently treating the absence as approval.
/// </summary>
public enum ApprovalEvaluation
{
    NotRequired,
    Required,
    RuleMissing
}

public sealed record ApprovalRuleDto(
    Guid Id,
    string Type,
    string? Currency,
    decimal ThresholdAmount,
    bool IsActive,
    DateTimeOffset CreatedAt)
{
    public bool PendingConfiguration => Currency is null;
}

public sealed record ApprovalRequestDto(
    Guid Id,
    string Type,
    Guid EntityId,
    decimal Amount,
    string? Currency,
    string Status,
    Guid RequestedBy,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? Reason,
    DateTimeOffset CreatedAt);

/// <summary>
/// Tenant-wide approval rules identified by type and currency. Amounts are
/// compared only in the rule's currency; there is no FX conversion. A requester
/// cannot approve their own request; missing or pending approval blocks the
/// operation. Rules without a currency are legacy pending rows and are ignored.
/// </summary>
public sealed class ApprovalService
{
    private readonly AuthorizationService _authorization;
    private readonly AuditService _audit;

    public ApprovalService(AuthorizationService authorization, AuditService audit)
    {
        _authorization = authorization;
        _audit = audit;
    }

    public async Task<Guid> ConfigureRuleAsync(
        IUnitOfWork unitOfWork,
        SessionPrincipal actor,
        string type,
        string currency,
        decimal thresholdAmount,
        CancellationToken cancellationToken = default,
        string? correlationId = null)
    {
        if (thresholdAmount < 0)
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

        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);

        var rule = await context.ApprovalRules
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.Type == normalizedType
                     && x.Currency == normalizedCurrency,
                cancellationToken);

        object? before = rule is null
            ? null
            : new { rule.Type, rule.Currency, rule.ThresholdAmount, rule.IsActive };

        if (rule is null)
        {
            rule = new ApprovalRule
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                Type = normalizedType,
                Currency = normalizedCurrency,
                ThresholdAmount = threshold
            };
            context.ApprovalRules.Add(rule);
        }
        else
        {
            rule.ThresholdAmount = threshold;
            rule.IsActive = true;
        }

        await context.SaveChangesAsync(cancellationToken);

        await _audit.RecordAsync(
            unitOfWork,
            actor,
            "approval.rule.configured",
            "approval_rule",
            rule.Id,
            before: before,
            after: new { rule.Type, rule.Currency, rule.ThresholdAmount, rule.IsActive },
            correlationId: correlationId ?? rule.Id.ToString("N"),
            cancellationToken);

        return rule.Id;
    }

    public async Task<Guid> RequestAsync(
        IUnitOfWork unitOfWork,
        SessionPrincipal actor,
        string type,
        Guid entityId,
        decimal amount,
        string currency,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || amount < 0)
        {
            throw new DomainException("Approval reason and non-negative amount are required.");
        }

        var normalizedType = ApprovalTypes.Normalize(type);
        var normalizedCurrency = CurrencyCode.Normalize(currency, "APPROVAL_CURRENCY_INVALID");

        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);

        var request = new ApprovalRequest
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            Type = normalizedType,
            EntityId = entityId,
            Amount = amount,
            Currency = normalizedCurrency,
            Status = "pending",
            RequestedBy = actor.UserId,
            Reason = reason.Trim()
        };

        context.ApprovalRequests.Add(request);
        await context.SaveChangesAsync(cancellationToken);

        await _audit.RecordAsync(
            unitOfWork,
            actor,
            "approval.requested",
            "approval_request",
            request.Id,
            before: null,
            after: new { request.Type, request.EntityId, request.Amount, request.Currency, request.Reason },
            correlationId: request.Id.ToString("N"),
            cancellationToken);

        return request.Id;
    }

    public async Task DecideAsync(
        IUnitOfWork unitOfWork,
        SessionPrincipal actor,
        Guid requestId,
        bool approve,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("An approval decision requires a reason.");
        }

        await _authorization.EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AdministrationApprovalManage,
            cancellationToken: cancellationToken);

        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);

        var request = await context.ApprovalRequests
            .SingleOrDefaultAsync(x => x.Id == requestId, cancellationToken);

        if (request is null || request.Status != "pending")
        {
            throw new DomainException("Approval request is not pending.");
        }

        if (request.RequestedBy == actor.UserId)
        {
            throw new DomainException("A requester cannot approve their own request.");
        }

        request.Status = approve ? "approved" : "rejected";
        request.DecidedBy = actor.UserId;
        request.DecidedAt = DateTimeOffset.UtcNow;
        request.Reason = reason.Trim();
        await context.SaveChangesAsync(cancellationToken);

        await _audit.RecordAsync(
            unitOfWork,
            actor,
            approve ? "approval.approved" : "approval.rejected",
            "approval_request",
            request.Id,
            before: new { Status = "pending" },
            after: new { request.Status, request.DecidedBy, request.Reason },
            correlationId: request.Id.ToString("N"),
            cancellationToken);
    }

    public async Task EnsureApprovedAsync(
        IUnitOfWork unitOfWork,
        string type,
        Guid entityId,
        decimal amount,
        string currency,
        CancellationToken cancellationToken = default)
    {
        var normalizedType = ApprovalTypes.Normalize(type);
        var normalizedCurrency = CurrencyCode.Normalize(currency, "APPROVAL_CURRENCY_INVALID");
        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);

        var rule = await context.ApprovalRules
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.Type == normalizedType
                     && x.Currency == normalizedCurrency
                     && x.IsActive,
                cancellationToken);

        if (rule is null || amount < rule.ThresholdAmount)
        {
            return;
        }

        var approved = await context.ApprovalRequests.AnyAsync(
            x => x.TenantId == unitOfWork.TenantId
                 && x.Type == normalizedType
                 && x.EntityId == entityId
                 && x.Amount == amount
                 && x.Currency == normalizedCurrency
                 && x.Status == "approved",
            cancellationToken);

        if (!approved)
        {
            throw new ApprovalRequiredException(normalizedType, amount, normalizedCurrency);
        }
    }

    public async Task<ApprovalEvaluation> EvaluateAsync(
        IUnitOfWork unitOfWork,
        string type,
        decimal amount,
        string currency,
        CancellationToken cancellationToken = default)
    {
        if (amount < 0m)
        {
            throw new DomainException("APPROVAL_AMOUNT_INVALID");
        }

        var normalizedType = ApprovalTypes.Normalize(type);
        var normalizedCurrency = CurrencyCode.Normalize(currency, "APPROVAL_CURRENCY_INVALID");
        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);

        var rule = await context.ApprovalRules
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.Type == normalizedType
                     && x.Currency == normalizedCurrency
                     && x.IsActive,
                cancellationToken);

        if (rule is null)
        {
            return ApprovalEvaluation.RuleMissing;
        }

        return amount >= rule.ThresholdAmount
            ? ApprovalEvaluation.Required
            : ApprovalEvaluation.NotRequired;
    }

    public async Task<ApprovalRuleDto?> GetRuleAsync(
        IUnitOfWork unitOfWork,
        Guid ruleId,
        CancellationToken cancellationToken = default)
    {
        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);
        var rule = await context.ApprovalRules
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == ruleId,
                cancellationToken);
        return rule is null ? null : ToRuleDto(rule);
    }

    public async Task<IReadOnlyList<ApprovalRuleDto>> GetRulesAsync(
        IUnitOfWork unitOfWork,
        string? type = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedType = type is null ? null : ApprovalTypes.Normalize(type);
        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);
        var query = context.ApprovalRules
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId);
        if (normalizedType is not null)
        {
            query = query.Where(x => x.Type == normalizedType);
        }

        var rules = await query
            .OrderBy(x => x.Type)
            .ThenBy(x => x.Currency)
            .ToListAsync(cancellationToken);
        return rules.Select(ToRuleDto).ToList();
    }

    public async Task<ApprovalRequestDto?> GetRequestAsync(
        IUnitOfWork unitOfWork,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);

        var request = await context.ApprovalRequests
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == requestId,
                cancellationToken);
        return request is null
            ? null
            : new ApprovalRequestDto(
                request.Id,
                request.Type,
                request.EntityId,
                request.Amount,
                request.Currency,
                request.Status,
                request.RequestedBy,
                request.DecidedBy,
                request.DecidedAt,
                request.Reason,
                request.CreatedAt);
    }

    public async Task EnsureRequestApprovedAsync(
        IUnitOfWork unitOfWork,
        Guid requestId,
        string type,
        decimal amount,
        string currency,
        CancellationToken cancellationToken = default)
    {
        if (amount < 0m)
        {
            throw new DomainException("Approval request identity is invalid.");
        }

        var normalizedType = ApprovalTypes.Normalize(type);
        var normalizedCurrency = CurrencyCode.Normalize(currency, "APPROVAL_CURRENCY_INVALID");
        var request = await GetRequestAsync(unitOfWork, requestId, cancellationToken)
            ?? throw new DomainException("APPROVAL_REQUEST_NOT_FOUND");
        if (!string.Equals(request.Type, normalizedType, StringComparison.Ordinal)
            || request.Amount != amount
            || !string.Equals(request.Currency, normalizedCurrency, StringComparison.Ordinal))
        {
            throw new DomainException("APPROVAL_REQUEST_MISMATCH");
        }

        if (request.Status != "approved")
        {
            throw new ApprovalRequiredException(request.Type, request.Amount, request.Currency);
        }
    }

    private static ApprovalRuleDto ToRuleDto(ApprovalRule rule)
        => new(
            rule.Id,
            rule.Type,
            rule.Currency,
            rule.ThresholdAmount,
            rule.IsActive,
            rule.CreatedAt);
}
