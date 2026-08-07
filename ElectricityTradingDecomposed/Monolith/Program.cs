using System.Text.Json.Serialization;
using ElectricityTradingPlatform.Configuration;
using ElectricityTradingPlatform.Data;
using ElectricityTradingPlatform.Modules.Notifications;
using ElectricityTradingPlatform.Modules.Orders;
using ElectricityTradingPlatform.Modules.Orders.Api;
using ElectricityTradingPlatform.Modules.Pricing;
using ElectricityTradingPlatform.Modules.Reporting;
using ElectricityTradingPlatform.Modules.Settlement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

var configuration = builder.Configuration;

// Typed settings, bound from configuration sections. Values can differ per
// environment via appsettings.<env>.json and environment variables.
builder.Services.Configure<TradingOptions>(configuration.GetSection("TradingLimits"));
builder.Services.Configure<MarketDataFeedOptions>(configuration.GetSection("MarketDataFeed"));

// Shared relational backing store. One context owns the tables for all five
// modules; the SQLite file is the single source of truth for the platform.
var connectionString = configuration.GetConnectionString("Default")
    ?? "Data Source=trading.db";

builder.Services.AddDbContext<TradingPlatformDbContext>(options =>
    options.UseSqlite(connectionString));

// Module services. Live in one process and one dependency-injection graph,
// which keeps any cross-module reference trivially possible.
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<PricingService>();
builder.Services.AddScoped<SettlementService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<ReportingService>();

// Price source: in-process unless the remote-pricing feature flag is on.
var useRemotePricing = configuration.GetValue<bool>("Features:UseRemotePricing", false);
if (useRemotePricing)
{
    var feedOptions = configuration.GetSection("MarketDataFeed").Get<MarketDataFeedOptions>()
        ?? new MarketDataFeedOptions();

    builder.Services.AddHttpClient("pricing", client =>
        client.Timeout = TimeSpan.FromMilliseconds(feedOptions.RequestTimeoutMs));

    builder.Services.AddSingleton(new PricingInstancePool(feedOptions.InstanceUrls));
    // Singleton so the last-known-price fallback cache survives across
    // requests (that is the whole point of "last known price").
    builder.Services.AddSingleton<IPriceProvider, RemotePriceProvider>();

    // In remote mode the monolith keeps no local price store of its own; it
    // gets every price from the PricingService over HTTP. No in-process feed.
}
else
{
    builder.Services.AddScoped<IPriceProvider, InProcessPriceProvider>();

    // The market feed writer runs on its own loop for the lifetime of the
    // host, populating the local MarketPrices table that InProcessPriceProvider
    // reads. It is only relevant when the monolith owns its prices.
    builder.Services.AddHostedService<MarketPriceFeedBackgroundService>();
}

builder.Services.AddRazorPages();
builder.Services.AddHttpClient();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Ensure the backing file exists and is seeded before the first request is
// served. Seeding can be disabled with SeedData__Enabled=false.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TradingPlatformDbContext>();
    db.Database.EnsureCreated();
    var seedMarketPrices = configuration.GetValue<bool>("SeedData:MarketPrices", true);
    if (configuration.GetValue<bool>("SeedData:Enabled", true))
    {
        SeedData.Initialize(db, scope.ServiceProvider, seedMarketPrices);
    }
}

app.UseStaticFiles();
app.MapRazorPages();
app.MapOrdersApi();

// Health reflects the real state of the backing store.
app.MapGet("/health", async (TradingPlatformDbContext db, CancellationToken ct) =>
{
    var reachable = await db.Database.CanConnectAsync(ct);
    return reachable
        ? Results.Ok(new HealthStatus("healthy", "sqlite"))
        : Results.Json(new HealthStatus("degraded", "sqlite"), statusCode: 503);
});

app.Run();

internal sealed record HealthStatus(string Status, string BackingStore);
