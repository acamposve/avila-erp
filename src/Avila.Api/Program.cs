using Avila.Api.Accounting;
using Avila.Api.Administration;
using Avila.Api.Audit;
using Avila.Api.Billing;
using Avila.Api.Exporting;
using Avila.Api.Identity;
using Avila.Api.Inventory;
using Avila.Api.Observability;
using Avila.Api.Purchasing;
using Avila.Api.Sales;
using Avila.Api.Tenancy;
using Avila.Application;
using Avila.Modules.Administration;
using Avila.Modules.Administration.Contracts;
using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Ledger;
using Avila.Modules.Ledger.Contracts;
using Avila.Modules.Purchasing;
using Avila.Modules.Purchasing.Contracts;
using Avila.Modules.Sales;
using Avila.Modules.Sales.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Exporting;
using Avila.Platform.Tenancy;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAvilaTenancy();
builder.Services.AddAvilaIdentity();
builder.Services.AddScoped<IAdministrationModule, AdministrationModule>();
builder.Services.AddScoped<IInventoryModule, InventoryModule>();
builder.Services.AddScoped<ISalesModule, SalesModule>();
builder.Services.AddScoped<ISalesOperationsModule, SalesOperationsModule>();
builder.Services.AddScoped<IBillingModule, BillingModule>();
builder.Services.AddScoped<IFiscalBillingModule, FiscalBillingModule>();
builder.Services.AddScoped<IReceivablesModule, ReceivablesModule>();
builder.Services.AddScoped<ILedgerModule, LedgerModule>();
builder.Services.AddScoped<IPurchasingModule, PurchasingModule>();
builder.Services.AddScoped<IPayablesModule, PayablesModule>();
builder.Services.AddScoped<SalesFlowService>();
builder.Services.AddScoped<ITenantExportContributor, AdministrationExportContributor>();
builder.Services.AddScoped<ITenantExportContributor, InventoryExportContributor>();
builder.Services.AddScoped<ITenantExportContributor, BillingExportContributor>();
builder.Services.AddScoped<ITenantExportContributor, SalesExportContributor>();
builder.Services.AddScoped<ITenantExportContributor, PurchasingExportContributor>();
builder.Services.AddScoped<ITenantExportContributor, LedgerExportContributor>();
builder.Services.AddScoped<ITenantExportContributor, AuditExportContributor>();
builder.Services.AddSingleton<ITenantExportContributor>(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    return new IdentityExportContributor(configuration.GetConnectionString("Identity") ?? string.Empty);
});
builder.Services.AddScoped<TenantExportRegistry>();
builder.Services.AddScoped<AuditQueryService>();
builder.Services.AddScoped<AuditIntegrityService>();
builder.Services.AddSingleton(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    return new ExportAuditWriter(
        new TenantUnitOfWorkFactory(),
        configuration.GetConnectionString("Avila") ?? string.Empty);
});
builder.Services.AddSingleton<MetricsRegistry>();
builder.Services.AddSingleton<AuthRateLimiter>();
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("avila-api"))
    .WithTracing(tracing => tracing
        .AddSource(Avila.Platform.Jobs.JobTelemetry.SourceName)
        .AddAspNetCoreInstrumentation(options =>
        {
            options.Filter = context =>
                !context.Request.Path.StartsWithSegments("/health")
                && !context.Request.Path.StartsWithSegments("/metrics");
        })
        .AddOtlpExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddOtlpExporter());
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

var app = builder.Build();

app.UseMiddleware<RequestObservabilityMiddleware>();
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    context.Response.ContentType = "application/problem+json";
    await context.Response.WriteAsJsonAsync(new
    {
        type = "about:blank",
        title = "Internal server error",
        status = StatusCodes.Status500InternalServerError,
        traceId = context.TraceIdentifier
    });
}));

// Rate-limit authentication endpoints before they reach identity logic.
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/api/v1/auth"),
    branch => branch.UseMiddleware<AuthRateLimitingMiddleware>());

// Business endpoints require a session token and a validated tenant.
// Authentication endpoints (to be added) live under /api/v1/auth and are excluded.
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/api")
               && !context.Request.Path.StartsWithSegments("/api/v1/auth"),
    branch =>
    {
        branch.UseAvilaSessionAuthentication();
        branch.UseTenantUnitOfWork();
        branch.UseTenantWriteGuard();
    });

app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});
app.MapGet("/metrics", MetricsEndpoint.HandleAsync);
app.MapIdentityEndpoints();
app.MapAuditEndpoints();
app.MapAdministrationEndpoints();
app.MapInventoryCatalogEndpoints();
app.MapInventoryStockEndpoints();
app.MapInventoryOperationsEndpoints();
app.MapBillingTaxEndpoints();
app.MapFiscalBillingEndpoints();
app.MapReceivablesEndpoints();
app.MapLedgerEndpoints();
app.MapPurchasingEndpoints();
app.MapSalesEndpoints();
app.MapPayablesEndpoints();
app.MapGet("/api/v1/tenant/export", TenantExportEndpoint.HandleAsync);
app.MapGet("/", () => Results.Ok(new
{
    product = "ÁVILA ERP",
    status = "production-skeleton",
    verticalSlice = "tenant -> company -> party -> item -> quote -> order -> invoice draft"
}));

app.Run();

public partial class Program;
