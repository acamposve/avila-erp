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
public sealed class FiscalBillingHttpTests
{
    private static readonly DateTimeOffset January = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OrderDate = new(2026, 2, 2, 0, 0, 0, TimeSpan.Zero);
    private readonly ProductionFixture _fixture;

    public FiscalBillingHttpTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Fiscal_invoice_and_note_endpoints_enforce_auth_and_idempotency()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"billing-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"billing-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "Billing Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        await identity.AcceptInvitationAsync(memberInvite.Token, "Billing Member", password);

        var administration = new AdministrationModule();
        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var sales = new SalesOperationsModule(inventory, billing);
        var actor = new SessionPrincipal(Guid.NewGuid(), tenant, "seed@example.test", "owner");
        Guid companyId;
        Guid partyId;
        Guid warehouseId;
        Guid itemId;
        await using (var unit = await new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant))
        {
            companyId = (await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand(
                    "Fiscal HTTP Company",
                    $"J-{Guid.NewGuid():N}"[..14],
                    "Caracas",
                    true))).Id;
            partyId = (await administration.CreatePartyAsync(
                unit,
                new CreatePartyCommand($"V-{Guid.NewGuid():N}"[..14], "Fiscal HTTP Customer", true, false))).Id;
            var uom = await inventory.CreateUnitOfMeasureAsync(
                unit,
                new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
            warehouseId = (await inventory.CreateWarehouseAsync(
                unit,
                new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], "HTTP warehouse"))).Id;
            itemId = (await inventory.CreateItemAsync(
                unit,
                new CreateItemCommand($"SKU-{Guid.NewGuid():N}", "HTTP item", 100m, 0.16m, false, "SYNTHETIC", null, uom.Id))).Id;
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
                    "billing-http-stock",
                    new DateOnly(2026, 1, 5)),
                default);
            await billing.PublishTaxRuleAsync(
                unit,
                new PublishTaxRuleCommand("VAT", "VAT", "STANDARD", 0.16m, false, "SYNTHETIC-TEST-SOURCE", January, null, Guid.NewGuid().ToString("N"), "billing-http-tax"),
                actor);
            await unit.CommitAsync();
        }

        Guid eventId;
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
                    [new SalesQuoteLineInput(1, itemId, "HTTP fiscal item", 2m, 100m, 0m, "STANDARD", [new TaxRuleSelection("VAT", "VAT")])],
                    Guid.NewGuid().ToString("N"),
                    "billing-http-quote"),
                actor);
            await sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(quote.Id, OrderDate, Guid.NewGuid().ToString("N"), "billing-http-confirm"),
                actor);
            await unit.CommitAsync();
        }

        eventId = await FindOutboxEventAsync(tenant, "sales.order.confirmed");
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

        using var memberInvoice = Request(HttpMethod.Post, $"/api/v1/billing/invoices/from-sales-order-events/{eventId}/issue", null, memberToken);
        memberInvoice.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var memberInvoiceResponse = await client.SendAsync(memberInvoice);
        Assert.Equal(HttpStatusCode.Forbidden, memberInvoiceResponse.StatusCode);

        using var missingInvoice = Request(HttpMethod.Post, $"/api/v1/billing/invoices/from-sales-order-events/{eventId}/issue", null, ownerToken);
        using var missingInvoiceResponse = await client.SendAsync(missingInvoice);
        Assert.Equal(HttpStatusCode.BadRequest, missingInvoiceResponse.StatusCode);

        var invoiceKey = Guid.NewGuid().ToString("N");
        using var invoice = Request(HttpMethod.Post, $"/api/v1/billing/invoices/from-sales-order-events/{eventId}/issue", null, ownerToken);
        invoice.Headers.Add("Idempotency-Key", invoiceKey);
        using var invoiceResponse = await client.SendAsync(invoice);
        Assert.Equal(HttpStatusCode.Created, invoiceResponse.StatusCode);
        using var invoiceJson = JsonDocument.Parse(await invoiceResponse.Content.ReadAsStringAsync());
        var invoiceId = invoiceJson.RootElement.GetProperty("id").GetGuid();
        var invoiceLineId = invoiceJson.RootElement.GetProperty("lines")[0].GetProperty("id").GetGuid();

        using var invoiceReplay = Request(HttpMethod.Post, $"/api/v1/billing/invoices/from-sales-order-events/{eventId}/issue", null, ownerToken);
        invoiceReplay.Headers.Add("Idempotency-Key", invoiceKey);
        using var invoiceReplayResponse = await client.SendAsync(invoiceReplay);
        Assert.Equal(HttpStatusCode.Created, invoiceReplayResponse.StatusCode);
        using var invoiceReplayJson = JsonDocument.Parse(await invoiceReplayResponse.Content.ReadAsStringAsync());
        Assert.Equal(invoiceId, invoiceReplayJson.RootElement.GetProperty("id").GetGuid());

        var creditBody = new
        {
            lines = new[] { new { invoiceLineId, quantity = 1m } },
            reason = "HTTP partial credit"
        };
        using var memberCredit = Request(HttpMethod.Post, $"/api/v1/billing/invoices/{invoiceId}/credit-notes", creditBody, memberToken);
        memberCredit.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var memberCreditResponse = await client.SendAsync(memberCredit);
        Assert.Equal(HttpStatusCode.Forbidden, memberCreditResponse.StatusCode);

        using var missingCredit = Request(HttpMethod.Post, $"/api/v1/billing/invoices/{invoiceId}/credit-notes", creditBody, ownerToken);
        using var missingCreditResponse = await client.SendAsync(missingCredit);
        Assert.Equal(HttpStatusCode.BadRequest, missingCreditResponse.StatusCode);

        var creditKey = Guid.NewGuid().ToString("N");
        using var credit = Request(HttpMethod.Post, $"/api/v1/billing/invoices/{invoiceId}/credit-notes", creditBody, ownerToken);
        credit.Headers.Add("Idempotency-Key", creditKey);
        using var creditResponse = await client.SendAsync(credit);
        Assert.Equal(HttpStatusCode.Created, creditResponse.StatusCode);

        var debitBody = new
        {
            reason = "HTTP additional charge",
            taxPoint = OrderDate,
            lines = new[]
            {
                new
                {
                    lineNumber = 1,
                    itemId = (Guid?)null,
                    description = "Freight",
                    quantity = 1m,
                    unitPrice = 50m,
                    discountAmount = 0m,
                    categoryCode = "STANDARD",
                    taxes = new[] { new { taxType = "VAT", taxCode = "VAT" } }
                }
            }
        };
        using var debit = Request(HttpMethod.Post, $"/api/v1/billing/invoices/{invoiceId}/debit-notes", debitBody, ownerToken);
        debit.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var debitResponse = await client.SendAsync(debit);
        Assert.Equal(HttpStatusCode.Created, debitResponse.StatusCode);

        using var readDenied = Request(HttpMethod.Get, $"/api/v1/billing/invoices/{invoiceId}", null, memberToken);
        using var readDeniedResponse = await client.SendAsync(readDenied);
        Assert.Equal(HttpStatusCode.Forbidden, readDeniedResponse.StatusCode);

        using var read = Request(HttpMethod.Get, $"/api/v1/billing/invoices/{invoiceId}", null, ownerToken);
        using var readResponse = await client.SendAsync(read);
        Assert.Equal(HttpStatusCode.OK, readResponse.StatusCode);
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
