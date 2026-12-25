using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Avila.Modules.Administration;
using Avila.Modules.Administration.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class AccessScopeAdministrationTests
{
    private readonly ProductionFixture _fixture;

    public AccessScopeAdministrationTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Owner_assigns_and_queries_company_scope_with_idempotency_and_audit()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"scope-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"scope-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "Scope Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        var memberMembership = await identity.AcceptInvitationAsync(memberInvite.Token, "Scope Member", password);

        var administration = new AdministrationModule();
        Guid companyId;
        Guid otherCompanyId;
        await using (var unit = await BeginAsync(tenant))
        {
            var company = await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand("Scope Co", $"J-{Guid.NewGuid():N}"[..10], "Av. Test", true));
            var otherCompany = await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand("Other Scope Co", $"J-{Guid.NewGuid():N}"[..10], "Av. Test", true));
            companyId = company.Id;
            otherCompanyId = otherCompany.Id;
            await unit.CommitAsync();
        }

        using var factory = Factory();
        using var client = factory.CreateClient();
        var ownerToken = await LoginOwnerAsync(client, ownerEmail, password, tenant);
        var memberToken = await LoginOwnerAsync(client, memberEmail, password, tenant);
        var path = $"/api/v1/administration/users/{memberMembership.UserId}/company-scopes/{companyId}";

        using (var memberAssign = Request(
                   HttpMethod.Put,
                   path,
                   memberToken,
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(memberAssign);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using (var missing = Request(HttpMethod.Put, path, ownerToken))
        {
            using var response = await client.SendAsync(missing);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        var assignKey = Guid.NewGuid().ToString("N");
        using (var assign = Request(HttpMethod.Put, path, ownerToken, idempotencyKey: assignKey))
        {
            using var response = await client.SendAsync(assign);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(memberMembership.UserId, json.RootElement.GetProperty("userId").GetGuid());
            Assert.Equal(companyId, json.RootElement.GetProperty("companyId").GetGuid());
            Assert.True(json.RootElement.GetProperty("created").GetBoolean());
        }

        using (var replay = Request(HttpMethod.Put, path, ownerToken, idempotencyKey: assignKey))
        {
            using var response = await client.SendAsync(replay);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.True(json.RootElement.GetProperty("created").GetBoolean());
        }

        using (var existing = Request(
                   HttpMethod.Put,
                   path,
                   ownerToken,
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(existing);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.False(json.RootElement.GetProperty("created").GetBoolean());
        }

        var otherPath = $"/api/v1/administration/users/{memberMembership.UserId}/company-scopes/{otherCompanyId}";
        using (var reusedKey = Request(HttpMethod.Put, otherPath, ownerToken, idempotencyKey: assignKey))
        {
            using var response = await client.SendAsync(reusedKey);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("IDEMPOTENCY_KEY_REUSED", json.RootElement.GetProperty("error").GetString());
        }

        using (var query = Request(
                   HttpMethod.Get,
                   $"/api/v1/administration/users/{memberMembership.UserId}/company-scopes",
                   ownerToken))
        {
            using var response = await client.SendAsync(query);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var companyIds = json.RootElement.GetProperty("companyIds")
                .EnumerateArray()
                .Select(x => x.GetGuid())
                .ToList();
            Assert.Contains(companyId, companyIds);
            Assert.DoesNotContain(otherCompanyId, companyIds);
        }

        using (var memberQuery = Request(
                   HttpMethod.Get,
                   $"/api/v1/administration/users/{memberMembership.UserId}/company-scopes",
                   memberToken))
        {
            using var response = await client.SendAsync(memberQuery);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal(1L, await CountAsync(
            """
            SELECT COUNT(*)
            FROM platform.access_scopes
            WHERE tenant_id = @tenant
              AND user_id = @user
              AND scope_type = 'company'
              AND scope_id = @company
            """,
            tenant,
            memberMembership.UserId,
            companyId));
        Assert.Equal(1L, await ActionCountAsync(
            tenant,
            "administration.user.company_scope.assigned"));
    }

    [Fact]
    public async Task Scope_assignment_rejects_non_member_and_cross_tenant_targets()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var ownerAEmail = $"scope-owner-a-{Guid.NewGuid():N}@example.test";
        var ownerBEmail = $"scope-owner-b-{Guid.NewGuid():N}@example.test";
        var memberAEmail = $"scope-member-a-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);

        var ownerA = await identity.AcceptInvitationAsync(
            (await identity.InviteAsync(tenantA, ownerAEmail, "owner")).Token,
            "Scope Owner A",
            password);
        var ownerB = await identity.AcceptInvitationAsync(
            (await identity.InviteAsync(tenantB, ownerBEmail, "owner")).Token,
            "Scope Owner B",
            password);
        var memberA = await identity.AcceptInvitationAsync(
            (await identity.InviteAsync(tenantA, memberAEmail, "member")).Token,
            "Scope Member A",
            password);

        var administration = new AdministrationModule();
        Guid companyA;
        Guid companyB;
        await using (var unit = await BeginAsync(tenantA))
        {
            companyA = (await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand("A Co", $"J-{Guid.NewGuid():N}"[..10], "Av. A", true))).Id;
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenantB))
        {
            companyB = (await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand("B Co", $"J-{Guid.NewGuid():N}"[..10], "Av. B", true))).Id;
            await unit.CommitAsync();
        }

        using var factory = Factory();
        using var client = factory.CreateClient();
        var ownerAToken = await LoginOwnerAsync(client, ownerAEmail, password, tenantA);
        var ownerBToken = await LoginOwnerAsync(client, ownerBEmail, password, tenantB);
        var memberAToken = await LoginOwnerAsync(client, memberAEmail, password, tenantA);

        using (var crossCompany = Request(
                   HttpMethod.Put,
                   $"/api/v1/administration/users/{memberA.UserId}/company-scopes/{companyB}",
                   ownerAToken,
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(crossCompany);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        using (var crossTenantUser = Request(
                   HttpMethod.Put,
                   $"/api/v1/administration/users/{memberA.UserId}/company-scopes/{companyB}",
                   ownerBToken,
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(crossTenantUser);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        using (var ownerTarget = Request(
                   HttpMethod.Put,
                   $"/api/v1/administration/users/{ownerA.UserId}/company-scopes/{companyA}",
                   ownerAToken,
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(ownerTarget);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var assign = Request(
                   HttpMethod.Put,
                   $"/api/v1/administration/users/{memberA.UserId}/company-scopes/{companyA}",
                   ownerAToken,
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(assign);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        using (var crossTenantQuery = Request(
                   HttpMethod.Get,
                   $"/api/v1/administration/users/{memberA.UserId}/company-scopes",
                   ownerBToken))
        {
            using var response = await client.SendAsync(crossTenantQuery);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Empty(json.RootElement.GetProperty("companyIds").EnumerateArray());
        }

        using (var tenantQuery = Request(
                   HttpMethod.Get,
                   $"/api/v1/administration/users/{memberA.UserId}/company-scopes",
                   ownerAToken))
        {
            using var response = await client.SendAsync(tenantQuery);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Contains(
                companyA,
                json.RootElement.GetProperty("companyIds").EnumerateArray().Select(x => x.GetGuid()));
        }
    }

    private WebApplicationFactory<Program> Factory()
        => new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Avila", _fixture.AppConnectionString);
                builder.UseSetting("ConnectionStrings:Identity", _fixture.IdentityConnectionString);
                builder.UseSetting("Identity:MfaSecretKey", _fixture.IdentityMfaKey);
            });

    private Task<IUnitOfWork> BeginAsync(Guid tenant)
        => new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant);

    private static HttpRequestMessage Request(
        HttpMethod method,
        string path,
        string token,
        string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return request;
    }

    private static async Task<string> LoginOwnerAsync(
        HttpClient client,
        string email,
        string password,
        Guid tenant)
    {
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password, tenantId = tenant });
        login.EnsureSuccessStatusCode();
        using var loginJson = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        if (loginJson.RootElement.TryGetProperty("token", out var directToken)
            && directToken.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(directToken.GetString()))
        {
            return directToken.GetString()!;
        }

        var challengeId = loginJson.RootElement.GetProperty("mfaChallengeId").GetGuid();

        var begin = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/enroll/begin",
            new { challengeId, code = string.Empty });
        begin.EnsureSuccessStatusCode();
        using var beginJson = JsonDocument.Parse(await begin.Content.ReadAsStringAsync());
        var secret = beginJson.RootElement.GetProperty("secret").GetString()!;

        var complete = await client.PostAsJsonAsync(
            "/api/v1/auth/mfa/enroll/complete",
            new { challengeId, code = Totp.Code(secret) });
        complete.EnsureSuccessStatusCode();
        using var completeJson = JsonDocument.Parse(await complete.Content.ReadAsStringAsync());
        return completeJson.RootElement.GetProperty("token").GetString()!;
    }

    private async Task<long> CountAsync(
        string sql,
        Guid tenant,
        Guid userId,
        Guid companyId)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("user", userId);
        command.Parameters.AddWithValue("company", companyId);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private async Task<long> ActionCountAsync(Guid tenant, string action)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM platform.audit_events WHERE tenant_id = @tenant AND action = @action",
            connection);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("action", action);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }
}
