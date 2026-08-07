using System.Text.Json.Serialization;
using PricingService.Api;
using PricingService.Api.Configuration;
using PricingService.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

var configuration = builder.Configuration;

builder.Services.Configure<MarketDataFeedOptions>(configuration.GetSection("MarketDataFeed"));

var connectionString = configuration.GetConnectionString("Default")
    ?? "Data Source=pricing.db";

builder.Services.AddDbContext<PricingDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services.AddSingleton<HangSimulator>();
builder.Services.AddHostedService<MarketPriceFeedBackgroundService>();

builder.Services.AddRazorPages();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Ensure this instance's store exists and has baseline prices before serving.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PricingDbContext>();
    db.Database.EnsureCreated();
    SeedBaselinePrices(db, configuration.GetSection("MarketDataFeed").Get<MarketDataFeedOptions>());
}

// Current price for a commodity.
app.MapGet("/prices/{commodity}", async (
    string commodity,
    PricingDbContext db,
    HangSimulator hang,
    CancellationToken ct) =>
{
    await hang.ApplyIfAnyAsync(ct);

    var price = await db.MarketPrices.AsNoTracking()
        .FirstOrDefaultAsync(p => p.Commodity == commodity, ct);

    return price is null
        ? Results.NotFound()
        : Results.Ok(new { commodity = price.Commodity, currentPrice = price.CurrentPrice, updatedAtUtc = price.UpdatedAtUtc });
});

// Health reflects this instance's own DB connectivity and which port it is on.
app.MapGet("/health", async (PricingDbContext db, HttpContext ctx, CancellationToken ct) =>
{
    var reachable = await db.Database.CanConnectAsync(ct);
    var port = ctx.Connection.LocalPort;

    return reachable
        ? Results.Ok(new { status = "healthy", backingStore = "sqlite", port })
        : Results.Json(new { status = "degraded", backingStore = "sqlite", port }, statusCode: 503);
});

// Fault injection for the live demo. Mapped only outside Production so it
// cannot ship to a real host.
if (!app.Environment.IsProduction())
{
    app.MapPost("/debug/simulate-hang", (int durationSeconds, HangSimulator hang) =>
    {
        if (durationSeconds < 1 || durationSeconds > 60)
        {
            return Results.BadRequest(new { error = "durationSeconds must be between 1 and 60" });
        }

        hang.Arm(durationSeconds);
        return Results.Ok(new { simulated = true, nextPriceCallHangsForSeconds = durationSeconds });
    });
}

app.Run();

static void SeedBaselinePrices(PricingDbContext db, MarketDataFeedOptions? options)
{
    if (options is null || db.MarketPrices.Any())
    {
        return;
    }

    var commodities = options.Commodities
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    var now = DateTime.UtcNow;
    foreach (var commodity in commodities)
    {
        db.MarketPrices.Add(new MarketPrice
        {
            Commodity = commodity,
            CurrentPrice = options.BaselinePrice,
            UpdatedAtUtc = now
        });
    }

    db.SaveChanges();
}
