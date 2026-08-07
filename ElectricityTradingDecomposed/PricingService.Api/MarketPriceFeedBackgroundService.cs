using PricingService.Api.Configuration;
using PricingService.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace PricingService.Api;

/// <summary>
/// Writes simulated market price ticks to this service's own store on a loop
/// for the lifetime of the host. Each commodity is a random walk around a
/// baseline. Behavior matches the in-process feed that originally lived in the
/// monolith.
/// </summary>
public sealed class MarketPriceFeedBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MarketDataFeedOptions _options;
    private readonly ILogger<MarketPriceFeedBackgroundService> _logger;

    public MarketPriceFeedBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<MarketDataFeedOptions> options,
        ILogger<MarketPriceFeedBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var commodities = _options.Commodities
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        _logger.LogInformation(
            "Market price feed started for {Count} commodities every {Interval}s",
            commodities.Length, _options.TickIntervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(commodities, stoppingToken);
                await Task.Delay(TimeSpan.FromSeconds(_options.TickIntervalSeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Market price feed tick failed; continuing");
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(_options.TickIntervalSeconds), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        _logger.LogInformation("Market price feed stopped");
    }

    private async Task TickAsync(string[] commodities, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PricingDbContext>();

        var existing = await db.MarketPrices.AsNoTracking()
            .ToDictionaryAsync(p => p.Commodity, cancellationToken);

        var updated = new List<MarketPrice>();

        foreach (var commodity in commodities)
        {
            var current = existing.TryGetValue(commodity, out var prior)
                ? prior.CurrentPrice
                : _options.BaselinePrice;

            var next = NextTick(current);
            updated.Add(new MarketPrice
            {
                Commodity = commodity,
                CurrentPrice = next,
                UpdatedAtUtc = DateTime.UtcNow
            });

            _logger.LogDebug("Price tick {Commodity}: {Price:0.00}/MWh", commodity, next);
        }

        foreach (var price in updated)
        {
            var row = await db.MarketPrices.FindAsync(price.Commodity);
            if (row is null)
            {
                await db.MarketPrices.AddAsync(price, cancellationToken);
            }
            else
            {
                row.CurrentPrice = price.CurrentPrice;
                row.UpdatedAtUtc = price.UpdatedAtUtc;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private decimal NextTick(decimal current)
    {
        var step = (double)current * _options.MaxStepPercent * (Random.Shared.NextDouble() * 2 - 1);
        var next = current + (decimal)step;
        return next <= 0 ? _options.BaselinePrice : Math.Round(next, 2);
    }
}
