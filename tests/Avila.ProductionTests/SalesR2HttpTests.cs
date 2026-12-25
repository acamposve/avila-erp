using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Avila.Modules.Administration;
using Avila.Modules.Administration.Contracts;
using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class SalesR2HttpTests
{
    private readonly ProductionFixture _fixture;

    public SalesR2HttpTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Sales_quote_order_and_credit_endpoints_enforce_auth_and_idempotency()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"sales-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"sales-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "Sales Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        await identity.AcceptInvitationAsync(memberInvite.Token, "Sales Member", password);

        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var actor = new SessionPrincipal(Guid.NewGuid(), tenant, "seed@example.test", "owner");
        var taxPoint = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        Guid warehouseId;
        Guid itemId;
        await using (var unit = await new TenantUnitOfWorkFactory()
                         .BeginAsync(_fixture.AppConnectionString, tenant))
        {
            var uom = await inventory.CreateUnitOfMeasureAsync(
                unit,
                new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
            var warehouse = await inventory.CreateWarehouseAsync(
                unit,
                new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], "HTTP warehouse"));
            warehouseId = warehouse.Id;
            var item = await inventory.CreateItemAsync(
                unit,
                new CreateItemCommand(
                    $"SKU-{Guid.NewGuid():N}",
                    "HTTP item",
                    100m,
                    0.16m,
                    false,
                    "SYNTHETIC",
                    null,
                    uom.Id));
            itemId = item.Id;
            await inventory.ReceiveStockAsync(
                unit,
                new StockReceiptCommand(
                    warehouseId,
                    itemId,
                    5m,
                    80m,
                    "VES",
                    "seed",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "http-stock",
                    new DateOnly(2026, 1, 5)),
                default);
            await billing.PublishTaxRuleAsync(
                unit,
                new PublishTaxRuleCommand(
                    "VAT",
                    "VAT",
                    "STANDARD",
                    0.16m,
                    false,
                    "SYNTHETIC-TEST-SOURCE",
                    new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "http-tax"),
                actor);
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
        var companyId = Guid.NewGuid();
        var partyId = Guid.NewGuid();
        var quoteBody = new
        {
            companyId,
            partyId,
            warehouseId,
            currency = "VES",
            taxPoint,
            lines = new[]
            {
                new
                {
                    lineNumber = 1,
                    itemId,
                    description = "HTTP line",
                    quantity = 1m,
                    discountAmount = 0m,
                    categoryCode = "STANDARD",
                    taxes = new[] { new { taxType = "VAT", taxCode = "VAT" } }
                }
            }
        };

        using var quoteMissingHeader = Request(HttpMethod.Post, "/api/v1/sales/quotes", quoteBody, ownerToken);
        using var quoteMissingResponse = await client.SendAsync(quoteMissingHeader);
        Assert.Equal(HttpStatusCode.BadRequest, quoteMissingResponse.StatusCode);

        var quoteKey = Guid.NewGuid().ToString("N");
        using var quoteCreate = Request(HttpMethod.Post, "/api/v1/sales/quotes", quoteBody, ownerToken);
        quoteCreate.Headers.Add("Idempotency-Key", quoteKey);
        using var quoteResponse = await client.SendAsync(quoteCreate);
        Assert.Equal(HttpStatusCode.Created, quoteResponse.StatusCode);
        using var quoteJson = JsonDocument.Parse(await quoteResponse.Content.ReadAsStringAsync());
        var quoteId = quoteJson.RootElement.GetProperty("id").GetGuid();

        using var quoteReplay = Request(HttpMethod.Post, "/api/v1/sales/quotes", quoteBody, ownerToken);
        quoteReplay.Headers.Add("Idempotency-Key", quoteKey);
        using var quoteReplayResponse = await client.SendAsync(quoteReplay);
        Assert.Equal(HttpStatusCode.Created, quoteReplayResponse.StatusCode);
        using var quoteReplayJson = JsonDocument.Parse(await quoteReplayResponse.Content.ReadAsStringAsync());
        Assert.Equal(quoteId, quoteReplayJson.RootElement.GetProperty("id").GetGuid());

        using var creditDenied = Request(
            HttpMethod.Put,
            "/api/v1/sales/credit-limits",
            new { companyId, partyId, currency = "VES", creditLimit = 10000m },
            memberToken);
        creditDenied.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var creditDeniedResponse = await client.SendAsync(creditDenied);
        Assert.Equal(HttpStatusCode.Forbidden, creditDeniedResponse.StatusCode);

        using var creditMissingHeader = Request(
            HttpMethod.Put,
            "/api/v1/sales/credit-limits",
            new { companyId, partyId, currency = "VES", creditLimit = 10000m },
            ownerToken);
        using var creditMissingResponse = await client.SendAsync(creditMissingHeader);
        Assert.Equal(HttpStatusCode.BadRequest, creditMissingResponse.StatusCode);

        using var creditCreate = Request(
            HttpMethod.Put,
            "/api/v1/sales/credit-limits",
            new { companyId, partyId, currency = "VES", creditLimit = 10000m },
            ownerToken);
        creditCreate.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var creditResponse = await client.SendAsync(creditCreate);
        Assert.Equal(HttpStatusCode.OK, creditResponse.StatusCode);

        var orderBody = new { taxPoint };
        using var memberConfirm = Request(HttpMethod.Post, $"/api/v1/sales/quotes/{quoteId}/orders", orderBody, memberToken);
        memberConfirm.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var memberConfirmResponse = await client.SendAsync(memberConfirm);
        Assert.Equal(HttpStatusCode.Forbidden, memberConfirmResponse.StatusCode);

        using var confirmMissingHeader = Request(HttpMethod.Post, $"/api/v1/sales/quotes/{quoteId}/orders", orderBody, ownerToken);
        using var confirmMissingResponse = await client.SendAsync(confirmMissingHeader);
        Assert.Equal(HttpStatusCode.BadRequest, confirmMissingResponse.StatusCode);

        var orderKey = Guid.NewGuid().ToString("N");
        using var confirm = Request(HttpMethod.Post, $"/api/v1/sales/quotes/{quoteId}/orders", orderBody, ownerToken);
        confirm.Headers.Add("Idempotency-Key", orderKey);
        using var confirmResponse = await client.SendAsync(confirm);
        Assert.Equal(HttpStatusCode.Created, confirmResponse.StatusCode);
        using var confirmJson = JsonDocument.Parse(await confirmResponse.Content.ReadAsStringAsync());
        var orderId = confirmJson.RootElement.GetProperty("id").GetGuid();

        using var confirmReplay = Request(HttpMethod.Post, $"/api/v1/sales/quotes/{quoteId}/orders", orderBody, ownerToken);
        confirmReplay.Headers.Add("Idempotency-Key", orderKey);
        using var confirmReplayResponse = await client.SendAsync(confirmReplay);
        Assert.Equal(HttpStatusCode.Created, confirmReplayResponse.StatusCode);
        using var confirmReplayJson = JsonDocument.Parse(await confirmReplayResponse.Content.ReadAsStringAsync());
        Assert.Equal(orderId, confirmReplayJson.RootElement.GetProperty("id").GetGuid());

        using var memberCancel = Request(
            HttpMethod.Post,
            $"/api/v1/sales/orders/{orderId}/cancel",
            new { reason = "test" },
            memberToken);
        memberCancel.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var memberCancelResponse = await client.SendAsync(memberCancel);
        Assert.Equal(HttpStatusCode.Forbidden, memberCancelResponse.StatusCode);
    }

    [Fact]
    public async Task Sales_pricing_and_discount_approval_endpoints_work_for_scoped_member()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"pricing-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"pricing-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "Pricing Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        var memberMembership = await identity.AcceptInvitationAsync(memberInvite.Token, "Pricing Member", password);

        Guid companyId;
        var partyId = Guid.NewGuid();
        var administration = new AdministrationModule();
        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var seedActor = new SessionPrincipal(Guid.NewGuid(), tenant, "seed@example.test", "owner");
        var taxPoint = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        Guid warehouseId;
        Guid itemId;
        await using (var unit = await new TenantUnitOfWorkFactory()
                         .BeginAsync(_fixture.AppConnectionString, tenant))
        {
            var uom = await inventory.CreateUnitOfMeasureAsync(
                unit,
                new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
            var warehouse = await inventory.CreateWarehouseAsync(
                unit,
                new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], "Pricing HTTP warehouse"));
            warehouseId = warehouse.Id;
            var item = await inventory.CreateItemAsync(
                unit,
                new CreateItemCommand(
                    $"SKU-{Guid.NewGuid():N}",
                    "Pricing HTTP item",
                    100m,
                    0.16m,
                    false,
                    "SYNTHETIC",
                    null,
                    uom.Id));
            itemId = item.Id;
            await inventory.ReceiveStockAsync(
                unit,
                new StockReceiptCommand(
                    warehouseId,
                    itemId,
                    10m,
                    80m,
                    "VES",
                    "seed",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "pricing-http-stock",
                    new DateOnly(2026, 1, 5)),
                default);
            await billing.PublishTaxRuleAsync(
                unit,
                new PublishTaxRuleCommand(
                    "VAT",
                    "VAT",
                    "STANDARD",
                    0.16m,
                    false,
                    "SYNTHETIC-TEST-SOURCE",
                    new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "pricing-http-tax"),
                seedActor);
            var company = await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand(
                    "Pricing HTTP Co",
                    $"J-{Guid.NewGuid():N}"[..10],
                    "Av. Test",
                    true));
            companyId = company.Id;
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
        using (var assignScope = Request(
                   HttpMethod.Put,
                   $"/api/v1/administration/users/{memberMembership.UserId}/company-scopes/{companyId}",
                   null,
                   ownerToken))
        {
            assignScope.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(assignScope);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        using (var policy = Request(
                   HttpMethod.Put,
                   "/api/v1/administration/approval-rules/sales.quote.discount/VES",
                   new { thresholdAmount = 10m },
                   ownerToken))
        {
            policy.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(policy);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("sales.quote.discount", json.RootElement.GetProperty("type").GetString());
            Assert.Equal("VES", json.RootElement.GetProperty("currency").GetString());
            Assert.Equal(10m, json.RootElement.GetProperty("thresholdAmount").GetDecimal());
            Assert.True(json.RootElement.GetProperty("isActive").GetBoolean());
            Assert.False(json.RootElement.TryGetProperty("requiredRole", out _));
        }

        Guid baseListId;
        using (var createBase = Request(
                   HttpMethod.Post,
                   "/api/v1/sales/price-lists",
                   new
                   {
                       companyId,
                       code = "BASE-VES",
                       name = "Base VES",
                       currency = "VES",
                       isBase = true,
                       effectiveFrom = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                       effectiveTo = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)
                   },
                   ownerToken))
        {
            createBase.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(createBase);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            baseListId = json.RootElement.GetProperty("id").GetGuid();
        }

        using (var setBasePrice = Request(
                   HttpMethod.Put,
                   $"/api/v1/sales/price-lists/{baseListId}/items/{itemId}",
                   new { unitPrice = 130m },
                   ownerToken))
        {
            setBasePrice.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(setBasePrice);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Guid customerListId;
        using (var createCustomer = Request(
                   HttpMethod.Post,
                   "/api/v1/sales/price-lists",
                   new
                   {
                       companyId,
                       code = "VIP-VES",
                       name = "VIP VES",
                       currency = "VES",
                       isBase = false,
                       effectiveFrom = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                       effectiveTo = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)
                   },
                   ownerToken))
        {
            createCustomer.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(createCustomer);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            customerListId = json.RootElement.GetProperty("id").GetGuid();
        }

        using (var setCustomerPrice = Request(
                   HttpMethod.Put,
                   $"/api/v1/sales/price-lists/{customerListId}/items/{itemId}",
                   new { unitPrice = 150m },
                   ownerToken))
        {
            setCustomerPrice.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(setCustomerPrice);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var assign = Request(
                   HttpMethod.Put,
                   "/api/v1/sales/customer-price-lists",
                   new { companyId, partyId, currency = "VES", priceListId = customerListId },
                   ownerToken))
        {
            assign.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(assign);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var memberPriceList = Request(
                   HttpMethod.Post,
                   "/api/v1/sales/price-lists",
                   new
                   {
                       companyId,
                       code = "MEMBER-VES",
                       name = "Member VES",
                       currency = "VES",
                       isBase = false,
                       effectiveFrom = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                       effectiveTo = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)
                   },
                   memberToken))
        {
            memberPriceList.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(memberPriceList);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Guid quoteId;
        using (var quote = Request(
                   HttpMethod.Post,
                   "/api/v1/sales/quotes",
                   new
                   {
                       companyId,
                       partyId,
                       warehouseId,
                       currency = "VES",
                       taxPoint,
                       lines = new[]
                       {
                           new
                           {
                               lineNumber = 1,
                               itemId,
                               description = "Pricing HTTP line",
                               quantity = 2m,
                               discountAmount = 20m,
                               categoryCode = "STANDARD",
                               taxes = new[] { new { taxType = "VAT", taxCode = "VAT" } }
                           }
                       }
                   },
                   memberToken))
        {
            quote.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(quote);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            quoteId = json.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(150m, json.RootElement.GetProperty("lines")[0].GetProperty("unitPrice").GetDecimal());
            Assert.Equal(customerListId, json.RootElement.GetProperty("lines")[0].GetProperty("priceListId").GetGuid());
            Assert.Equal("pending", json.RootElement.GetProperty("discountApprovalStatus").GetString());
            Assert.NotEqual(JsonValueKind.Null, json.RootElement.GetProperty("discountApprovalRequestId").ValueKind);
        }

        using (var memberApprove = Request(
                   HttpMethod.Post,
                   $"/api/v1/sales/quotes/{quoteId}/discount-approval",
                   new { approve = true, reason = "Member cannot approve" },
                   memberToken))
        {
            memberApprove.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(memberApprove);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using (var ownerApprove = Request(
                   HttpMethod.Post,
                   $"/api/v1/sales/quotes/{quoteId}/discount-approval",
                   new { approve = true, reason = "Manager approved" },
                   ownerToken))
        {
            ownerApprove.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(ownerApprove);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("approved", json.RootElement.GetProperty("discountApprovalStatus").GetString());
        }

        using (var confirm = Request(
                   HttpMethod.Post,
                   $"/api/v1/sales/quotes/{quoteId}/orders",
                   new { taxPoint },
                   ownerToken))
        {
            confirm.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var response = await client.SendAsync(confirm);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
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
