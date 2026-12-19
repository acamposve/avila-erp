using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Avila.Platform.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class TaxEngineHttpTests
{
    private const string RuleBody = """
        {
          "taxType": "VAT",
          "taxCode": "VAT",
          "categoryCode": "STANDARD",
          "rate": 0.16,
          "isExempt": false,
          "legalSource": "SYNTHETIC-TEST-SOURCE",
          "effectiveFrom": "2026-01-01T00:00:00Z",
          "effectiveTo": null
        }
        """;

    private const string CalculationBody = """
        {
          "currency": "VES",
          "taxPoint": "2026-02-01T00:00:00Z",
          "lines": [
            {
              "lineNumber": 1,
              "description": "Synthetic line",
              "quantity": 1,
              "unitPrice": 10,
              "discountAmount": 0,
              "categoryCode": "STANDARD",
              "taxes": [{ "taxType": "VAT", "taxCode": "VAT" }]
            }
          ]
        }
        """;

    private readonly ProductionFixture _fixture;

    public TaxEngineHttpTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Tax_rule_calculation_and_snapshot_endpoints_enforce_auth_and_idempotency()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"tax-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"tax-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "Tax Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        await identity.AcceptInvitationAsync(memberInvite.Token, "Tax Member", password);

        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Avila", _fixture.AppConnectionString);
                builder.UseSetting("ConnectionStrings:Identity", _fixture.IdentityConnectionString);
                builder.UseSetting("Identity:MfaSecretKey", _fixture.IdentityMfaKey);
            });
        using var client = factory.CreateClient();
        var ownerToken = await LoginAsync(client, ownerEmail, password, tenant);
        var memberToken = await LoginAsync(client, memberEmail, password, tenant);

        using var publish = Request(HttpMethod.Post, "/api/v1/billing/tax/rules", RuleBody, ownerToken);
        publish.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var publishResponse = await client.SendAsync(publish);
        Assert.Equal(HttpStatusCode.Created, publishResponse.StatusCode);
        using var publishJson = JsonDocument.Parse(await publishResponse.Content.ReadAsStringAsync());
        Assert.Equal("PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE", publishJson.RootElement.GetProperty("validationStatus").GetString());

        using var missingHeader = Request(HttpMethod.Post, "/api/v1/billing/tax/rules", RuleBody, ownerToken);
        using var missingResponse = await client.SendAsync(missingHeader);
        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);

        using var memberPublish = Request(HttpMethod.Post, "/api/v1/billing/tax/rules", RuleBody, memberToken);
        memberPublish.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var memberPublishResponse = await client.SendAsync(memberPublish);
        Assert.Equal(HttpStatusCode.Forbidden, memberPublishResponse.StatusCode);

        using var effective = Request(
            HttpMethod.Get,
            "/api/v1/billing/tax/rules/effective?taxType=VAT&taxCode=VAT&categoryCode=STANDARD&at=2026-02-01T00:00:00Z",
            null,
            ownerToken);
        using var effectiveResponse = await client.SendAsync(effective);
        Assert.Equal(HttpStatusCode.OK, effectiveResponse.StatusCode);

        using var deniedEffective = Request(
            HttpMethod.Get,
            "/api/v1/billing/tax/rules/effective?taxType=VAT&taxCode=VAT&categoryCode=STANDARD&at=2026-02-01T00:00:00Z",
            null,
            memberToken);
        using var deniedEffectiveResponse = await client.SendAsync(deniedEffective);
        Assert.Equal(HttpStatusCode.Forbidden, deniedEffectiveResponse.StatusCode);

        using var calculate = Request(
            HttpMethod.Post,
            "/api/v1/billing/tax/calculate",
            CalculationBody,
            ownerToken);
        using var calculateResponse = await client.SendAsync(calculate);
        Assert.Equal(HttpStatusCode.OK, calculateResponse.StatusCode);
        using var calculateJson = JsonDocument.Parse(await calculateResponse.Content.ReadAsStringAsync());
        Assert.Equal(1.6m, calculateJson.RootElement.GetProperty("taxTotal").GetDecimal());

        var documentId = Guid.NewGuid();
        var snapshotBody = JsonSerializer.Serialize(new
        {
            documentType = "invoice",
            documentId,
            currency = "VES",
            taxPoint = "2026-02-01T00:00:00Z",
            lines = new[]
            {
                new
                {
                    lineNumber = 1,
                    description = "Synthetic line",
                    quantity = 1m,
                    unitPrice = 10m,
                    discountAmount = 0m,
                    categoryCode = "STANDARD",
                    taxes = new[] { new { taxType = "VAT", taxCode = "VAT" } }
                }
            }
        });
        var idempotencyKey = Guid.NewGuid().ToString("N");
        using var snapshot = Request(
            HttpMethod.Post,
            "/api/v1/billing/tax/snapshots",
            snapshotBody,
            ownerToken);
        snapshot.Headers.Add("Idempotency-Key", idempotencyKey);
        using var snapshotResponse = await client.SendAsync(snapshot);
        Assert.Equal(HttpStatusCode.Created, snapshotResponse.StatusCode);
        using var snapshotJson = JsonDocument.Parse(await snapshotResponse.Content.ReadAsStringAsync());
        var snapshotId = snapshotJson.RootElement.GetProperty("id").GetGuid();

        using var replay = Request(
            HttpMethod.Post,
            "/api/v1/billing/tax/snapshots",
            snapshotBody,
            ownerToken);
        replay.Headers.Add("Idempotency-Key", idempotencyKey);
        using var replayResponse = await client.SendAsync(replay);
        Assert.Equal(HttpStatusCode.Created, replayResponse.StatusCode);
        using var replayJson = JsonDocument.Parse(await replayResponse.Content.ReadAsStringAsync());
        Assert.Equal(snapshotId, replayJson.RootElement.GetProperty("id").GetGuid());

        using var get = Request(
            HttpMethod.Get,
            $"/api/v1/billing/tax/snapshots/invoice/{documentId}",
            null,
            ownerToken);
        using var getResponse = await client.SendAsync(get);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
    }

    private static HttpRequestMessage Request(
        HttpMethod method,
        string path,
        string? body,
        string token)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(JsonSerializer.Deserialize<JsonElement>(body));
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static async Task<string> LoginAsync(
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
}
