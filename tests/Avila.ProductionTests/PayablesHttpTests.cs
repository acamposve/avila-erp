using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Avila.Modules.Billing;
using Avila.Modules.Inventory;
using Avila.Modules.Purchasing;
using Avila.Modules.Purchasing.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class PayablesHttpTests
{
    private readonly ProductionFixture _fixture;

    public PayablesHttpTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Payable_adjustment_and_payment_endpoints_enforce_auth_and_idempotency()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"ap-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"ap-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "AP Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        await identity.AcceptInvitationAsync(memberInvite.Token, "AP Member", password);

        var purchasing = new PurchasingModule(new InventoryModule(), new BillingModule());
        Guid supplierId;
        await using (var unit = await new TenantUnitOfWorkFactory()
                         .BeginAsync(_fixture.AppConnectionString, tenant))
        {
            var supplier = await purchasing.CreateSupplierAsync(
                unit,
                new CreateSupplierCommand(
                    $"AP-SUP-{Guid.NewGuid():N}"[..24],
                    "AP Supplier",
                    $"J-{Guid.NewGuid():N}"[..14],
                    "VES"));
            supplierId = supplier.Id;
            await unit.CommitAsync();
        }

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

        var adjustmentBody = new
        {
            supplierId,
            purchaseOrderId = (Guid?)null,
            currency = "VES",
            documentDate = new DateOnly(2026, 2, 1),
            dueDate = new DateOnly(2026, 2, 15),
            amount = 100m,
            reason = "AP adjustment",
            sourceType = "adjustment",
            sourceId = Guid.NewGuid()
        };

        using var denied = Request(HttpMethod.Post, "/api/v1/purchasing/payables/adjustments", adjustmentBody, memberToken);
        denied.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var deniedResponse = await client.SendAsync(denied);
        Assert.Equal(HttpStatusCode.Forbidden, deniedResponse.StatusCode);

        using var missing = Request(HttpMethod.Post, "/api/v1/purchasing/payables/adjustments", adjustmentBody, ownerToken);
        using var missingResponse = await client.SendAsync(missing);
        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);

        var adjustmentKey = Guid.NewGuid().ToString("N");
        using var create = Request(HttpMethod.Post, "/api/v1/purchasing/payables/adjustments", adjustmentBody, ownerToken);
        create.Headers.Add("Idempotency-Key", adjustmentKey);
        using var createResponse = await client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        using var createJson = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var payableId = createJson.RootElement.GetProperty("id").GetGuid();

        using var replay = Request(HttpMethod.Post, "/api/v1/purchasing/payables/adjustments", adjustmentBody, ownerToken);
        replay.Headers.Add("Idempotency-Key", adjustmentKey);
        using var replayResponse = await client.SendAsync(replay);
        Assert.Equal(HttpStatusCode.Created, replayResponse.StatusCode);
        using var replayJson = JsonDocument.Parse(await replayResponse.Content.ReadAsStringAsync());
        Assert.Equal(payableId, replayJson.RootElement.GetProperty("id").GetGuid());

        var paymentBody = new
        {
            supplierId,
            currency = "VES",
            paymentDate = new DateOnly(2026, 3, 1),
            amount = 100m,
            reference = "AP payment",
            allocations = new[] { new { payableId, amount = 100m } },
            sourceType = "payment",
            sourceId = Guid.NewGuid()
        };
        var paymentKey = Guid.NewGuid().ToString("N");
        using var payment = Request(HttpMethod.Post, "/api/v1/purchasing/payables/payments", paymentBody, ownerToken);
        payment.Headers.Add("Idempotency-Key", paymentKey);
        using var paymentResponse = await client.SendAsync(payment);
        Assert.Equal(HttpStatusCode.Created, paymentResponse.StatusCode);
        using var paymentJson = JsonDocument.Parse(await paymentResponse.Content.ReadAsStringAsync());
        var paymentId = paymentJson.RootElement.GetProperty("id").GetGuid();

        using var paymentReplay = Request(HttpMethod.Post, "/api/v1/purchasing/payables/payments", paymentBody, ownerToken);
        paymentReplay.Headers.Add("Idempotency-Key", paymentKey);
        using var paymentReplayResponse = await client.SendAsync(paymentReplay);
        Assert.Equal(HttpStatusCode.Created, paymentReplayResponse.StatusCode);
        using var paymentReplayJson = JsonDocument.Parse(await paymentReplayResponse.Content.ReadAsStringAsync());
        Assert.Equal(paymentId, paymentReplayJson.RootElement.GetProperty("id").GetGuid());

        using var aging = Request(HttpMethod.Get, "/api/v1/purchasing/payables/aging?asOfDate=2026-03-20", null, ownerToken);
        using var agingResponse = await client.SendAsync(aging);
        Assert.Equal(HttpStatusCode.OK, agingResponse.StatusCode);

        using var deniedAging = Request(HttpMethod.Get, "/api/v1/purchasing/payables/aging?asOfDate=2026-03-20", null, memberToken);
        using var deniedAgingResponse = await client.SendAsync(deniedAging);
        Assert.Equal(HttpStatusCode.Forbidden, deniedAgingResponse.StatusCode);
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, object? body, string token)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password, Guid tenant)
    {
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password, tenantId = tenant });
        login.EnsureSuccessStatusCode();
        using var loginJson = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        if (loginJson.RootElement.TryGetProperty("token", out var directToken)
            && directToken.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(directToken.GetString()))
        {
            return directToken.GetString()!;
        }

        var challengeId = loginJson.RootElement.GetProperty("mfaChallengeId").GetGuid();
        var begin = await client.PostAsJsonAsync("/api/v1/auth/mfa/enroll/begin", new { challengeId, code = string.Empty });
        begin.EnsureSuccessStatusCode();
        using var beginJson = JsonDocument.Parse(await begin.Content.ReadAsStringAsync());
        var secret = beginJson.RootElement.GetProperty("secret").GetString()!;
        var complete = await client.PostAsJsonAsync("/api/v1/auth/mfa/enroll/complete", new { challengeId, code = Totp.Code(secret) });
        complete.EnsureSuccessStatusCode();
        using var completeJson = JsonDocument.Parse(await complete.Content.ReadAsStringAsync());
        return completeJson.RootElement.GetProperty("token").GetString()!;
    }
}
