using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class InventoryOperationsHttpTests
{
    private readonly ProductionFixture _fixture;

    public InventoryOperationsHttpTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Reservation_endpoint_requires_idempotency_header_and_warehouse_permission()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        await identity.AcceptInvitationAsync(memberInvite.Token, "Member", password);

        Guid warehouseId;
        Guid itemId;
        await using (var unit = await new TenantUnitOfWorkFactory()
                         .BeginAsync(_fixture.AppConnectionString, tenant))
        {
            var module = new InventoryModule();
            var warehouse = await module.CreateWarehouseAsync(
                unit,
                new CreateWarehouseCommand($"HTTP-{Guid.NewGuid():N}"[..24], "HTTP Warehouse"));
            var item = await module.CreateItemAsync(
                unit,
                new CreateItemCommand(
                    $"HTTP-SKU-{Guid.NewGuid():N}",
                    "HTTP Item",
                    10m,
                    0m,
                    false));
            await module.ReceiveStockAsync(
                unit,
                new StockReceiptCommand(
                    warehouse.Id,
                    item.Id,
                    10m,
                    5m,
                    "VES",
                    "opening",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "http-opening",
                    new DateOnly(2026, 2, 10)));
            warehouseId = warehouse.Id;
            itemId = item.Id;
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

        using var missingHeader = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inventory/reservations")
        {
            Content = JsonContent.Create(new
            {
                warehouseId,
                itemId,
                quantity = 5m,
                sourceType = "sale",
                sourceId = Guid.NewGuid(),
                sourceLineId = Guid.NewGuid()
            })
        };
        missingHeader.Headers.Authorization = Bearer(ownerToken);
        using var missingResponse = await client.SendAsync(missingHeader);
        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);

        using var denied = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inventory/reservations")
        {
            Content = JsonContent.Create(new
            {
                warehouseId,
                itemId,
                quantity = 5m,
                sourceType = "sale",
                sourceId = Guid.NewGuid(),
                sourceLineId = Guid.NewGuid()
            })
        };
        denied.Headers.Authorization = Bearer(memberToken);
        denied.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var deniedResponse = await client.SendAsync(denied);
        Assert.Equal(HttpStatusCode.Forbidden, deniedResponse.StatusCode);

        var sourceId = Guid.NewGuid();
        var idempotencyKey = Guid.NewGuid().ToString("N");
        using var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inventory/reservations")
        {
            Content = JsonContent.Create(new
            {
                warehouseId,
                itemId,
                quantity = 5m,
                sourceType = "sale",
                sourceId,
                sourceLineId = Guid.NewGuid()
            })
        };
        create.Headers.Authorization = Bearer(ownerToken);
        create.Headers.Add("Idempotency-Key", idempotencyKey);
        using var response = await client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var reservationId = json.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("active", json.RootElement.GetProperty("status").GetString());

        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inventory/reservations")
        {
            Content = JsonContent.Create(new
            {
                warehouseId,
                itemId,
                quantity = 5m,
                sourceType = "sale",
                sourceId,
                sourceLineId = new Guid(json.RootElement.GetProperty("sourceLineId").GetString()!)
            })
        };
        replay.Headers.Authorization = Bearer(ownerToken);
        replay.Headers.Add("Idempotency-Key", idempotencyKey);
        using var replayResponse = await client.SendAsync(replay);
        Assert.Equal(HttpStatusCode.Created, replayResponse.StatusCode);
        using var replayJson = JsonDocument.Parse(await replayResponse.Content.ReadAsStringAsync());
        Assert.Equal(reservationId, replayJson.RootElement.GetProperty("id").GetGuid());

        using var get = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/inventory/reservations/{reservationId}");
        get.Headers.Authorization = Bearer(ownerToken);
        using var getResponse = await client.SendAsync(get);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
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

    private static AuthenticationHeaderValue Bearer(string token) => new("Bearer", token);
}
