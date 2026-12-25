using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class ApprovalRuleAdministrationHttpTests
{
    private readonly ProductionFixture _fixture;

    public ApprovalRuleAdministrationHttpTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Approval_rule_endpoints_enforce_rbac_validation_idempotency_and_audit()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"rule-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"rule-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        await identity.AcceptInvitationAsync(
            (await identity.InviteAsync(tenant, ownerEmail, "owner")).Token,
            "Rule Owner",
            password);
        await identity.AcceptInvitationAsync(
            (await identity.InviteAsync(tenant, memberEmail, "member")).Token,
            "Rule Member",
            password);

        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Avila", _fixture.AppConnectionString);
                builder.UseSetting("ConnectionStrings:Identity", _fixture.IdentityConnectionString);
                builder.UseSetting("Identity:MfaSecretKey", _fixture.IdentityMfaKey);
            });
        using var client = factory.CreateClient();
        var ownerToken = await LoginTokenAsync(client, ownerEmail, password, tenant);
        var memberToken = await LoginTokenAsync(client, memberEmail, password, tenant);

        var salesVesPath = "/api/v1/administration/approval-rules/sales.quote.discount/VES";
        using (var memberPut = Request(
                   HttpMethod.Put,
                   salesVesPath,
                   memberToken,
                   new { thresholdAmount = 10m },
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(memberPut);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using (var missingKey = Request(
                   HttpMethod.Put,
                   salesVesPath,
                   ownerToken,
                   new { thresholdAmount = 10m }))
        {
            using var response = await client.SendAsync(missingKey);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var invalidCurrency = Request(
                   HttpMethod.Put,
                   "/api/v1/administration/approval-rules/sales.quote.discount/ABC",
                   ownerToken,
                   new { thresholdAmount = 10m },
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(invalidCurrency);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("APPROVAL_CURRENCY_INVALID", json.RootElement.GetProperty("message").GetString());
        }

        using (var invalidType = Request(
                   HttpMethod.Put,
                   "/api/v1/administration/approval-rules/unknown.type/VES",
                   ownerToken,
                   new { thresholdAmount = 10m },
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(invalidType);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("APPROVAL_TYPE_INVALID", json.RootElement.GetProperty("message").GetString());
        }

        var configKey = Guid.NewGuid().ToString("N");
        Guid ruleId;
        using (var configure = Request(
                   HttpMethod.Put,
                   salesVesPath,
                   ownerToken,
                   new { thresholdAmount = 10m },
                   idempotencyKey: configKey))
        {
            using var response = await client.SendAsync(configure);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            ruleId = json.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("sales.quote.discount", json.RootElement.GetProperty("type").GetString());
            Assert.Equal("VES", json.RootElement.GetProperty("currency").GetString());
            Assert.Equal(10m, json.RootElement.GetProperty("thresholdAmount").GetDecimal());
            Assert.True(json.RootElement.GetProperty("isActive").GetBoolean());
            Assert.False(json.RootElement.GetProperty("pendingConfiguration").GetBoolean());
            Assert.False(json.RootElement.TryGetProperty("requiredRole", out _));
        }

        using (var replay = Request(
                   HttpMethod.Put,
                   salesVesPath,
                   ownerToken,
                   new { thresholdAmount = 10m },
                   idempotencyKey: configKey))
        {
            using var response = await client.SendAsync(replay);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(ruleId, json.RootElement.GetProperty("id").GetGuid());
        }

        using (var reusedKey = Request(
                   HttpMethod.Put,
                   "/api/v1/administration/approval-rules/sales.quote.discount/USD",
                   ownerToken,
                   new { thresholdAmount = 10m },
                   idempotencyKey: configKey))
        {
            using var response = await client.SendAsync(reusedKey);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("IDEMPOTENCY_KEY_REUSED", json.RootElement.GetProperty("error").GetString());
        }

        using (var configureUsd = Request(
                   HttpMethod.Put,
                   "/api/v1/administration/approval-rules/sales.quote.discount/USD",
                   ownerToken,
                   new { thresholdAmount = 5m },
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(configureUsd);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var configurePurchasing = Request(
                   HttpMethod.Put,
                   "/api/v1/administration/approval-rules/purchasing.purchase_order/VES",
                   ownerToken,
                   new { thresholdAmount = 100m },
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(configurePurchasing);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var configureInventory = Request(
                   HttpMethod.Put,
                   "/api/v1/administration/approval-rules/inventory.adjustment/USD",
                   ownerToken,
                   new { thresholdAmount = 0.5m },
                   idempotencyKey: Guid.NewGuid().ToString("N")))
        {
            using var response = await client.SendAsync(configureInventory);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var list = Request(
                   HttpMethod.Get,
                   "/api/v1/administration/approval-rules",
                   ownerToken))
        {
            using var response = await client.SendAsync(list);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var rules = json.RootElement.GetProperty("rules").EnumerateArray().ToList();
            Assert.Equal(4, rules.Count);
            var supportedTypes = json.RootElement.GetProperty("supportedTypes")
                .EnumerateArray()
                .Select(x => x.GetString())
                .ToList();
            Assert.Contains("sales.quote.discount", supportedTypes);
            Assert.Contains("purchasing.purchase_order", supportedTypes);
            Assert.Contains("inventory.adjustment", supportedTypes);
            Assert.Contains(
                rules,
                x => x.GetProperty("type").GetString() == "sales.quote.discount"
                     && x.GetProperty("currency").GetString() == "VES");
        }

        using (var filtered = Request(
                   HttpMethod.Get,
                   "/api/v1/administration/approval-rules?type=purchasing.purchase_order",
                   ownerToken))
        {
            using var response = await client.SendAsync(filtered);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var rule = Assert.Single(json.RootElement.GetProperty("rules").EnumerateArray());
            Assert.Equal(100m, rule.GetProperty("thresholdAmount").GetDecimal());
        }

        using (var memberList = Request(
                   HttpMethod.Get,
                   "/api/v1/administration/approval-rules",
                   memberToken))
        {
            using var response = await client.SendAsync(memberList);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal(4L, await ActionCountAsync(tenant, "approval.rule.configured"));
        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM platform.approval_rules WHERE tenant_id = @tenant AND currency IS NULL",
            tenant));
    }

    private static HttpRequestMessage Request(
        HttpMethod method,
        string path,
        string token,
        object? body = null,
        string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(method, path)
        {
            Content = body is null ? null : JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return request;
    }

    private static async Task<string> LoginTokenAsync(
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

    private async Task<long> CountAsync(string sql, Guid tenant)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", tenant);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }
}
