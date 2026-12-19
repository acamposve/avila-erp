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
using Avila.Modules.Sales;
using Avila.Modules.Sales.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class ReceivablesHttpTests
{
    private static readonly DateTimeOffset January = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OrderDate = new(2026, 2, 2, 0, 0, 0, TimeSpan.Zero);
    private readonly ProductionFixture _fixture;

    public ReceivablesHttpTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Receivable_event_collection_and_credit_endpoints_enforce_auth_and_idempotency()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"ar-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"ar-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "AR Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        await identity.AcceptInvitationAsync(memberInvite.Token, "AR Member", password);

        var administration = new AdministrationModule();
        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var sales = new SalesOperationsModule(inventory, billing);
        var fiscal = new FiscalBillingModule(administration);
        var actor = new SessionPrincipal(Guid.NewGuid(), tenant, "seed@example.test", "owner");
        Guid companyId;
        Guid partyId;
        Guid warehouseId;
        Guid itemId;
        await using (var unit = await new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant))
        {
            companyId = (await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand("AR HTTP Company", $"J-{Guid.NewGuid():N}"[..14], "Caracas", true))).Id;
            partyId = (await administration.CreatePartyAsync(
                unit,
                new CreatePartyCommand($"V-{Guid.NewGuid():N}"[..14], "AR HTTP Customer", true, false))).Id;
            var uom = await inventory.CreateUnitOfMeasureAsync(
                unit,
                new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
            warehouseId = (await inventory.CreateWarehouseAsync(
                unit,
                new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], "AR warehouse"))).Id;
            itemId = (await inventory.CreateItemAsync(
                unit,
                new CreateItemCommand($"SKU-{Guid.NewGuid():N}", "AR item", 100m, 0.16m, false, "SYNTHETIC", null, uom.Id))).Id;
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
                    "ar-http-stock",
                    new DateOnly(2026, 1, 5)),
                default);
            await billing.PublishTaxRuleAsync(
                unit,
                new PublishTaxRuleCommand("VAT", "VAT", "STANDARD", 0.16m, false, "SYNTHETIC-TEST-SOURCE", January, null, Guid.NewGuid().ToString("N"), "ar-http-tax"),
                actor);
            await unit.CommitAsync();
        }

        InvoiceDto invoice;
        await using (var unit = await new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant))
        {
            var quote = await sales.CreateQuoteAsync(
                unit,
                new CreateSalesQuoteCommand(
                    companyId,
                    partyId,
                    warehouseId,
                    "VES",
                    February,
                    [new SalesQuoteLineInput(1, itemId, "AR HTTP item", 2m, 100m, 0m, "STANDARD", [new TaxRuleSelection("VAT", "VAT")])],
                    Guid.NewGuid().ToString("N"),
                    "ar-http-quote"),
                actor);
            var order = await sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(quote.Id, OrderDate, Guid.NewGuid().ToString("N"), "ar-http-confirm"),
                actor);
            await unit.CommitAsync();
            var salesEvent = await FindOutboxEventAsync(tenant, "sales.order.confirmed");
            await using var fiscalUnit = await new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant);
            invoice = await fiscal.IssueInvoiceFromSalesOrderEventAsync(
                fiscalUnit,
                new ConsumeSalesOrderEventCommand(salesEvent, Guid.NewGuid().ToString("N"), "ar-http-invoice"),
                actor);
            await fiscalUnit.CommitAsync();
        }

        await using (var unit = await new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant))
        {
            await fiscal.IssueCreditNoteAsync(
                unit,
                new IssueCreditNoteCommand(
                    invoice.Id,
                    [new CreditNoteLineInput(invoice.Lines[0].Id, 1m)],
                    "AR HTTP partial return",
                    Guid.NewGuid().ToString("N"),
                    "ar-http-credit"),
                actor);
            await unit.CommitAsync();
        }

        var invoiceEvent = await FindOutboxEventAsync(tenant, "billing.invoice.issued");
        var creditEvent = await FindOutboxEventAsync(tenant, "billing.credit_note.issued");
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

        using var memberInvoice = Request(HttpMethod.Post, $"/api/v1/billing/receivables/events/{invoiceEvent}/consume", null, memberToken);
        memberInvoice.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var memberInvoiceResponse = await client.SendAsync(memberInvoice);
        Assert.Equal(HttpStatusCode.Forbidden, memberInvoiceResponse.StatusCode);

        using var missingInvoice = Request(HttpMethod.Post, $"/api/v1/billing/receivables/events/{invoiceEvent}/consume", null, ownerToken);
        using var missingInvoiceResponse = await client.SendAsync(missingInvoice);
        Assert.Equal(HttpStatusCode.BadRequest, missingInvoiceResponse.StatusCode);

        var invoiceKey = Guid.NewGuid().ToString("N");
        using var invoiceConsume = Request(HttpMethod.Post, $"/api/v1/billing/receivables/events/{invoiceEvent}/consume", null, ownerToken);
        invoiceConsume.Headers.Add("Idempotency-Key", invoiceKey);
        using var invoiceConsumeResponse = await client.SendAsync(invoiceConsume);
        Assert.Equal(HttpStatusCode.Created, invoiceConsumeResponse.StatusCode);
        using var invoiceConsumeJson = JsonDocument.Parse(await invoiceConsumeResponse.Content.ReadAsStringAsync());
        var receivableId = invoiceConsumeJson.RootElement.GetProperty("id").GetGuid();

        using var invoiceReplay = Request(HttpMethod.Post, $"/api/v1/billing/receivables/events/{invoiceEvent}/consume", null, ownerToken);
        invoiceReplay.Headers.Add("Idempotency-Key", invoiceKey);
        using var invoiceReplayResponse = await client.SendAsync(invoiceReplay);
        Assert.Equal(HttpStatusCode.Created, invoiceReplayResponse.StatusCode);

        var creditKey = Guid.NewGuid().ToString("N");
        using var creditConsume = Request(HttpMethod.Post, $"/api/v1/billing/receivables/events/{creditEvent}/consume", null, ownerToken);
        creditConsume.Headers.Add("Idempotency-Key", creditKey);
        using var creditConsumeResponse = await client.SendAsync(creditConsume);
        Assert.Equal(HttpStatusCode.Created, creditConsumeResponse.StatusCode);
        using var creditConsumeJson = JsonDocument.Parse(await creditConsumeResponse.Content.ReadAsStringAsync());
        var creditReceivableId = creditConsumeJson.RootElement.GetProperty("id").GetGuid();

        var collectionBody = new
        {
            companyId,
            partyId,
            currency = "VES",
            collectionDate = new DateOnly(2026, 3, 20),
            amount = 100m,
            reference = "HTTP collection",
            allocations = new[] { new { receivableId, amount = 100m } },
            sourceType = "collection",
            sourceId = Guid.NewGuid()
        };
        using var memberCollection = Request(HttpMethod.Post, "/api/v1/billing/receivables/collections", collectionBody, memberToken);
        memberCollection.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var memberCollectionResponse = await client.SendAsync(memberCollection);
        Assert.Equal(HttpStatusCode.Forbidden, memberCollectionResponse.StatusCode);

        using var missingCollection = Request(HttpMethod.Post, "/api/v1/billing/receivables/collections", collectionBody, ownerToken);
        using var missingCollectionResponse = await client.SendAsync(missingCollection);
        Assert.Equal(HttpStatusCode.BadRequest, missingCollectionResponse.StatusCode);

        var collectionKey = Guid.NewGuid().ToString("N");
        using var collection = Request(HttpMethod.Post, "/api/v1/billing/receivables/collections", collectionBody, ownerToken);
        collection.Headers.Add("Idempotency-Key", collectionKey);
        using var collectionResponse = await client.SendAsync(collection);
        Assert.Equal(HttpStatusCode.Created, collectionResponse.StatusCode);

        using var collectionReplay = Request(HttpMethod.Post, "/api/v1/billing/receivables/collections", collectionBody, ownerToken);
        collectionReplay.Headers.Add("Idempotency-Key", collectionKey);
        using var collectionReplayResponse = await client.SendAsync(collectionReplay);
        Assert.Equal(HttpStatusCode.Created, collectionReplayResponse.StatusCode);

        var creditApplyBody = new
        {
            creditReceivableId,
            allocations = new[] { new { targetReceivableId = receivableId, amount = 116m } },
            sourceType = "credit-application",
            sourceId = Guid.NewGuid()
        };
        using var creditApply = Request(HttpMethod.Post, "/api/v1/billing/receivables/credits/apply", creditApplyBody, ownerToken);
        creditApply.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var creditApplyResponse = await client.SendAsync(creditApply);
        Assert.Equal(HttpStatusCode.OK, creditApplyResponse.StatusCode);

        using var aging = Request(HttpMethod.Get, "/api/v1/billing/receivables/aging?asOfDate=2026-03-20", null, ownerToken);
        using var agingResponse = await client.SendAsync(aging);
        Assert.Equal(HttpStatusCode.OK, agingResponse.StatusCode);

        using var openBalance = Request(
            HttpMethod.Get,
            $"/api/v1/billing/receivables/open-balance?companyId={companyId}&partyId={partyId}&currency=VES",
            null,
            ownerToken);
        using var openBalanceResponse = await client.SendAsync(openBalance);
        Assert.Equal(HttpStatusCode.OK, openBalanceResponse.StatusCode);

        using var deniedAging = Request(HttpMethod.Get, "/api/v1/billing/receivables/aging?asOfDate=2026-03-20", null, memberToken);
        using var deniedAgingResponse = await client.SendAsync(deniedAging);
        Assert.Equal(HttpStatusCode.Forbidden, deniedAgingResponse.StatusCode);
    }

    private async Task<Guid> FindOutboxEventAsync(Guid tenant, string eventType)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT id FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = @event ORDER BY occurred_at LIMIT 1",
            connection);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("event", eventType);
        return (Guid)(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("Outbox event not found."));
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
