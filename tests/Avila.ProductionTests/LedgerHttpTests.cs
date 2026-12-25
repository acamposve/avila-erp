using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Avila.Modules.Administration;
using Avila.Modules.Administration.Contracts;
using Avila.Modules.Ledger.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class LedgerHttpTests
{
    private readonly ProductionFixture _fixture;

    public LedgerHttpTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Ledger_endpoints_enforce_auth_and_idempotency()
    {
        var tenant = Guid.NewGuid();
        var ownerEmail = $"ledger-owner-{Guid.NewGuid():N}@example.test";
        var memberEmail = $"ledger-member-{Guid.NewGuid():N}@example.test";
        const string password = "CorrectHorseBattery1!";
        var identity = new IdentityService(_fixture.IdentityConnectionString, _fixture.IdentityMfaKey);
        var ownerInvite = await identity.InviteAsync(tenant, ownerEmail, "owner");
        await identity.AcceptInvitationAsync(ownerInvite.Token, "Ledger Owner", password);
        var memberInvite = await identity.InviteAsync(tenant, memberEmail, "member");
        await identity.AcceptInvitationAsync(memberInvite.Token, "Ledger Member", password);
        Guid companyId;
        await using (var unit = await new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant))
        {
            companyId = (await new AdministrationModule().CreateCompanyAsync(
                unit,
                new CreateCompanyCommand("Ledger HTTP Company", $"J-{Guid.NewGuid():N}"[..14], "Caracas", true))).Id;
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

        var configureBody = new { functionalCurrency = "VES", accountingEnabled = true };
        using var memberConfigure = Request(HttpMethod.Put, $"/api/v1/accounting/companies/{companyId}/settings", configureBody, memberToken);
        memberConfigure.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var memberConfigureResponse = await client.SendAsync(memberConfigure);
        Assert.Equal(HttpStatusCode.Forbidden, memberConfigureResponse.StatusCode);

        using var missingConfigure = Request(HttpMethod.Put, $"/api/v1/accounting/companies/{companyId}/settings", configureBody, ownerToken);
        using var missingConfigureResponse = await client.SendAsync(missingConfigure);
        Assert.Equal(HttpStatusCode.BadRequest, missingConfigureResponse.StatusCode);

        var configureKey = Guid.NewGuid().ToString("N");
        using var configure = Request(HttpMethod.Put, $"/api/v1/accounting/companies/{companyId}/settings", configureBody, ownerToken);
        configure.Headers.Add("Idempotency-Key", configureKey);
        using var configureResponse = await client.SendAsync(configure);
        Assert.Equal(HttpStatusCode.OK, configureResponse.StatusCode);

        using var configureReplay = Request(HttpMethod.Put, $"/api/v1/accounting/companies/{companyId}/settings", configureBody, ownerToken);
        configureReplay.Headers.Add("Idempotency-Key", configureKey);
        using var configureReplayResponse = await client.SendAsync(configureReplay);
        Assert.Equal(HttpStatusCode.OK, configureReplayResponse.StatusCode);

        var assetBody = new
        {
            companyId,
            code = "1100",
            name = "Accounts receivable",
            accountType = AccountTypes.Asset,
            parentAccountId = (Guid?)null,
            isPostable = true
        };
        var assetKey = Guid.NewGuid().ToString("N");
        using var asset = Request(HttpMethod.Post, "/api/v1/accounting/accounts", assetBody, ownerToken);
        asset.Headers.Add("Idempotency-Key", assetKey);
        using var assetResponse = await client.SendAsync(asset);
        Assert.Equal(HttpStatusCode.Created, assetResponse.StatusCode);
        using var assetJson = JsonDocument.Parse(await assetResponse.Content.ReadAsStringAsync());
        var assetId = assetJson.RootElement.GetProperty("id").GetGuid();

        using var assetReplay = Request(HttpMethod.Post, "/api/v1/accounting/accounts", assetBody, ownerToken);
        assetReplay.Headers.Add("Idempotency-Key", assetKey);
        using var assetReplayResponse = await client.SendAsync(assetReplay);
        Assert.Equal(HttpStatusCode.Created, assetReplayResponse.StatusCode);

        var revenueBody = new
        {
            companyId,
            code = "4100",
            name = "Revenue",
            accountType = AccountTypes.Revenue,
            parentAccountId = (Guid?)null,
            isPostable = true
        };
        using var revenue = Request(HttpMethod.Post, "/api/v1/accounting/accounts", revenueBody, ownerToken);
        revenue.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var revenueResponse = await client.SendAsync(revenue);
        Assert.Equal(HttpStatusCode.Created, revenueResponse.StatusCode);
        using var revenueJson = JsonDocument.Parse(await revenueResponse.Content.ReadAsStringAsync());
        var revenueId = revenueJson.RootElement.GetProperty("id").GetGuid();

        using var period = Request(
            HttpMethod.Post,
            $"/api/v1/accounting/companies/{companyId}/periods",
            new { name = "February 2026", startDate = new DateOnly(2026, 2, 1), endDate = new DateOnly(2026, 2, 28) },
            ownerToken);
        period.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var periodResponse = await client.SendAsync(period);
        Assert.Equal(HttpStatusCode.Created, periodResponse.StatusCode);

        var journalBody = new
        {
            companyId,
            entryDate = new DateOnly(2026, 2, 10),
            description = "HTTP journal",
            lines = new[]
            {
                new { accountId = assetId, debit = 100m, credit = 0m },
                new { accountId = revenueId, debit = 0m, credit = 100m }
            }
        };
        using var memberJournal = Request(HttpMethod.Post, "/api/v1/accounting/journal-entries", journalBody, memberToken);
        memberJournal.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var memberJournalResponse = await client.SendAsync(memberJournal);
        Assert.Equal(HttpStatusCode.Forbidden, memberJournalResponse.StatusCode);

        using var missingJournal = Request(HttpMethod.Post, "/api/v1/accounting/journal-entries", journalBody, ownerToken);
        using var missingJournalResponse = await client.SendAsync(missingJournal);
        Assert.Equal(HttpStatusCode.BadRequest, missingJournalResponse.StatusCode);

        var journalKey = Guid.NewGuid().ToString("N");
        using var journal = Request(HttpMethod.Post, "/api/v1/accounting/journal-entries", journalBody, ownerToken);
        journal.Headers.Add("Idempotency-Key", journalKey);
        using var journalResponse = await client.SendAsync(journal);
        Assert.Equal(HttpStatusCode.Created, journalResponse.StatusCode);
        using var journalJson = JsonDocument.Parse(await journalResponse.Content.ReadAsStringAsync());
        var entryId = journalJson.RootElement.GetProperty("id").GetGuid();

        using var journalReplay = Request(HttpMethod.Post, "/api/v1/accounting/journal-entries", journalBody, ownerToken);
        journalReplay.Headers.Add("Idempotency-Key", journalKey);
        using var journalReplayResponse = await client.SendAsync(journalReplay);
        Assert.Equal(HttpStatusCode.Created, journalReplayResponse.StatusCode);
        using var journalReplayJson = JsonDocument.Parse(await journalReplayResponse.Content.ReadAsStringAsync());
        Assert.Equal(entryId, journalReplayJson.RootElement.GetProperty("id").GetGuid());

        using var trial = Request(HttpMethod.Get, $"/api/v1/accounting/trial-balance?companyId={companyId}", null, ownerToken);
        using var trialResponse = await client.SendAsync(trial);
        Assert.Equal(HttpStatusCode.OK, trialResponse.StatusCode);

        using var deniedTrial = Request(HttpMethod.Get, $"/api/v1/accounting/trial-balance?companyId={companyId}", null, memberToken);
        using var deniedTrialResponse = await client.SendAsync(deniedTrial);
        Assert.Equal(HttpStatusCode.Forbidden, deniedTrialResponse.StatusCode);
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
