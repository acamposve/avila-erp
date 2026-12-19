using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Purchasing;
using Avila.Modules.Purchasing.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class PurchasingHttpTests
{
    private readonly ProductionFixture _fixture;

    public PurchasingHttpTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Purchase_order_and_receipt_endpoints_enforce_auth_and_idempotency()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"po-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"po-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "PO Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        await identity.AcceptInvitationAsync(memberInvite.Token, "PO Member", password);
        var actor = new SessionPrincipal(Guid.NewGuid(), tenant, "seed@example.test", "owner");

        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var purchasing = new PurchasingModule(inventory, billing);
        var orderDate = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        Guid warehouseId;
        Guid itemId;
        Guid uomId;
        Guid supplierId;
        Guid lotId;
        await using (var unit = await new TenantUnitOfWorkFactory()
                         .BeginAsync(_fixture.AppConnectionString, tenant))
        {
            var uom = await inventory.CreateUnitOfMeasureAsync(unit, new CreateUnitOfMeasureCommand("EA", "Each"));
            uomId = uom.Id;
            var warehouse = await inventory.CreateWarehouseAsync(unit, new CreateWarehouseCommand("HTTP-WH", "HTTP Warehouse"));
            warehouseId = warehouse.Id;
            var item = await inventory.CreateItemAsync(unit, new CreateItemCommand($"HTTP-ITEM-{Guid.NewGuid():N}", "HTTP item", 100m, 0.16m, false, "SYNTHETIC", null, uom.Id));
            itemId = item.Id;
            var lot = await inventory.CreateStockLotAsync(unit, new CreateStockLotCommand(item.Id, $"HTTP-LOT-{Guid.NewGuid():N}", new DateOnly(2027, 2, 1)));
            lotId = lot.Id;
            await billing.PublishTaxRuleAsync(unit, new PublishTaxRuleCommand("VAT", "VAT", "STANDARD", 0.16m, false, "SYNTHETIC-TEST-SOURCE", orderDate, null, Guid.NewGuid().ToString("N"), "http-tax-rule"), actor);
            supplierId = (await purchasing.CreateSupplierAsync(unit, new CreateSupplierCommand($"SUP-{Guid.NewGuid():N}"[..20], "HTTP Supplier", $"J-{Guid.NewGuid():N}"[..14], "VES"))).Id;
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

        var sourceId = Guid.NewGuid();
        var orderBody = new
        {
            companyId = Guid.NewGuid(),
            supplierId,
            currency = "VES",
            orderDate,
            lines = new[]
            {
                new
                {
                    lineNumber = 1,
                    itemId,
                    description = "HTTP purchase line",
                    quantity = 1m,
                    unitOfMeasureId = uomId,
                    unitCost = 100m,
                    discountAmount = 0m,
                    categoryCode = "STANDARD",
                    taxes = new[] { new { taxType = "VAT", taxCode = "VAT" } }
                }
            },
            sourceType = "http-order",
            sourceId
        };

        using var denied = Request(HttpMethod.Post, "/api/v1/purchasing/purchase-orders", orderBody, memberToken);
        denied.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var deniedResponse = await client.SendAsync(denied);
        Assert.Equal(HttpStatusCode.Forbidden, deniedResponse.StatusCode);

        using var missingHeader = Request(HttpMethod.Post, "/api/v1/purchasing/purchase-orders", orderBody, ownerToken);
        using var missingResponse = await client.SendAsync(missingHeader);
        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);

        using var create = Request(HttpMethod.Post, "/api/v1/purchasing/purchase-orders", orderBody, ownerToken);
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var createResponse = await client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        using var orderJson = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var orderId = orderJson.RootElement.GetProperty("id").GetGuid();
        var orderLineId = orderJson.RootElement.GetProperty("lines")[0].GetProperty("id").GetGuid();
        Assert.Equal("approved", orderJson.RootElement.GetProperty("status").GetString());
        Assert.Equal(116m, orderJson.RootElement.GetProperty("total").GetDecimal());

        var receiptKey = Guid.NewGuid().ToString("N");
        var receiptSourceId = Guid.NewGuid();
        var businessDate = new DateOnly(2026, 2, 2);
        var receiptBody = new
        {
            purchaseOrderId = orderId,
            warehouseId,
            businessDate,
            lines = new[] { new { purchaseOrderLineId = orderLineId, quantity = 1m, lotId } },
            sourceType = "http-receipt",
            sourceId = receiptSourceId
        };
        using var memberReceipt = Request(HttpMethod.Post, "/api/v1/purchasing/goods-receipts", receiptBody, memberToken);
        memberReceipt.Headers.Add("Idempotency-Key", receiptKey);
        using var memberReceiptResponse = await client.SendAsync(memberReceipt);
        Assert.Equal(HttpStatusCode.Forbidden, memberReceiptResponse.StatusCode);

        using var receipt = Request(HttpMethod.Post, "/api/v1/purchasing/goods-receipts", receiptBody, ownerToken);
        receipt.Headers.Add("Idempotency-Key", receiptKey);
        using var receiptResponse = await client.SendAsync(receipt);
        Assert.Equal(HttpStatusCode.Created, receiptResponse.StatusCode);
        using var receiptJson = JsonDocument.Parse(await receiptResponse.Content.ReadAsStringAsync());
        var receiptId = receiptJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(100m, receiptJson.RootElement.GetProperty("totalCost").GetDecimal());

        using var replay = Request(HttpMethod.Post, "/api/v1/purchasing/goods-receipts", receiptBody, ownerToken);
        replay.Headers.Add("Idempotency-Key", receiptKey);
        using var replayResponse = await client.SendAsync(replay);
        Assert.Equal(HttpStatusCode.Created, replayResponse.StatusCode);
        using var replayJson = JsonDocument.Parse(await replayResponse.Content.ReadAsStringAsync());
        Assert.Equal(receiptId, replayJson.RootElement.GetProperty("id").GetGuid());
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, object body, string token)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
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
