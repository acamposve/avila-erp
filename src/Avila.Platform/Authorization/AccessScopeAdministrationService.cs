using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Persistence;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Avila.Platform.Authorization;

public sealed record CompanyScopeAssignmentDto(
    Guid UserId,
    Guid CompanyId,
    bool Created);

public sealed record CompanyScopeListDto(
    Guid UserId,
    IReadOnlyList<Guid> CompanyIds);

/// <summary>
/// Administrative operations over tenant-scoped company access scopes.
/// Authorization is the existing <c>administration.user.manage</c> permission;
/// the scope is validated against the tenant by the caller (Administration API).
/// </summary>
public sealed class AccessScopeAdministrationService
{
    private readonly AuthorizationService _authorization;
    private readonly AuditService _audit;

    public AccessScopeAdministrationService(
        AuthorizationService authorization,
        AuditService audit)
    {
        _authorization = authorization;
        _audit = audit;
    }

    public async Task<CompanyScopeAssignmentDto> AssignCompanyScopeAsync(
        IUnitOfWork unitOfWork,
        SessionPrincipal actor,
        Guid userId,
        Guid companyId,
        string idempotencyKey,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty
            || companyId == Guid.Empty
            || string.IsNullOrWhiteSpace(idempotencyKey)
            || string.IsNullOrWhiteSpace(correlationId))
        {
            throw new DomainException("ACCESS_SCOPE_INVALID");
        }

        await _authorization.EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AdministrationUserManage,
            correlationId: correlationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            idempotencyKey,
            "administration.company_scope.assign",
            IdempotencyService.HashRequest(new
            {
                userId,
                companyId,
                scopeType = "company"
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<CompanyScopeAssignmentDto>(lease);
        }

        await LockAsync(
            unitOfWork,
            $"access-scope:{unitOfWork.TenantId:D}:{userId:D}:company:{companyId:D}",
            cancellationToken);

        CompanyScopeAssignmentDto dto;
        await using (var context = new PlatformDbContext(
                         unitOfWork.OptionsFor<PlatformDbContext>("platform")))
        {
            unitOfWork.Enlist(context);
            var scope = await context.AccessScopes.SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.UserId == userId
                     && x.ScopeType == "company"
                     && x.ScopeId == companyId,
                cancellationToken);
            var created = scope is null;
            if (created)
            {
                scope = new AccessScope
                {
                    Id = Guid.NewGuid(),
                    TenantId = unitOfWork.TenantId,
                    UserId = userId,
                    ScopeType = "company",
                    ScopeId = companyId
                };
                context.AccessScopes.Add(scope);
                await context.SaveChangesAsync(cancellationToken);
            }

            dto = new CompanyScopeAssignmentDto(userId, companyId, created);
            if (created)
            {
                await _audit.RecordAsync(
                    unitOfWork,
                    actor,
                    "administration.user.company_scope.assigned",
                    "access_scope",
                    scope!.Id,
                    before: null,
                    after: dto,
                    correlationId: correlationId,
                    cancellationToken: cancellationToken);
            }

            await IdempotencyService.CompleteAsync(
                unitOfWork,
                lease,
                dto,
                created ? 201 : 200,
                cancellationToken);
        }

        return dto;
    }

    public async Task<CompanyScopeListDto> GetCompanyScopesAsync(
        IUnitOfWork unitOfWork,
        SessionPrincipal actor,
        Guid userId,
        string? correlationId = null,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            throw new DomainException("ACCESS_SCOPE_INVALID");
        }

        await _authorization.EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AdministrationUserManage,
            correlationId: correlationId,
            cancellationToken: cancellationToken);

        await using var context = new PlatformDbContext(
            unitOfWork.OptionsFor<PlatformDbContext>("platform"));
        unitOfWork.Enlist(context);
        var companyIds = await context.AccessScopes
            .AsNoTracking()
            .Where(
                x => x.TenantId == unitOfWork.TenantId
                     && x.UserId == userId
                     && x.ScopeType == "company")
            .OrderBy(x => x.ScopeId)
            .Select(x => x.ScopeId)
            .ToListAsync(cancellationToken);
        return new CompanyScopeListDto(userId, companyIds);
    }

    private static async Task LockAsync(
        IUnitOfWork unitOfWork,
        string key,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            unitOfWork.Connection,
            unitOfWork.Transaction);
        command.Parameters.AddWithValue("key", key);
        await command.ExecuteScalarAsync(cancellationToken);
    }
}
