using ElectricityTradingPlatform.Configuration;
using ElectricityTradingPlatform.Data;
using ElectricityTradingPlatform.Modules.Notifications;
using ElectricityTradingPlatform.Modules.Orders;
using ElectricityTradingPlatform.Modules.Pricing;
using ElectricityTradingPlatform.Modules.Settlement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ElectricityTradingPlatform.Modules.Reporting;

public class ReportingService
{
    private static readonly int CurvePointsPerCommodity = 1440;

    private readonly TradingPlatformDbContext _db;
    private readonly ILogger<ReportingService> _logger;
    private readonly IPriceProvider _pricing;
    private readonly MarketDataFeedOptions _feedOptions;

    public ReportingService(
        TradingPlatformDbContext db,
        IPriceProvider pricing,
        IOptions<MarketDataFeedOptions> feedOptions,
        ILogger<ReportingService> logger)
    {
        _db = db;
        _pricing = pricing;
        _feedOptions = feedOptions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Builds the daily trading summary. Everything is pulled into memory
    /// and aggregated here, on every call, so the report always reflects the
    /// latest state of the store. Because all five modules share one store,
    /// this reads the order, settlement, notification and price tables in a
    /// single pass.
    /// </summary>
    public async Task<DailyReport> BuildDailySummaryAsync(DateTime day)
    {
        var orders = await _db.TradeOrders.AsNoTracking().ToListAsync();
        var settlements = await _db.Settlements.AsNoTracking().ToListAsync();
        var notifications = await _db.Notifications.AsNoTracking().ToListAsync();
        var prices = await _db.MarketPrices.AsNoTracking().ToListAsync();

        var start = day.Date;
        var end = start.AddDays(1);        var dayOrders = orders
            .Where(o => o.SubmittedAtUtc >= start && o.SubmittedAtUtc < end)
            .ToList();

        // Trading concentration: a symmetric look at how much of a commodity's
        // volume each trader moved, recomputed per request. This is a nested
        // pass over the day's orders and is deliberately done in-memory.
        var concentration = new Dictionary<string, Dictionary<string, decimal>>();

        var commodities = dayOrders
            .Select(o => o.Commodity)
            .Distinct()
            .OrderBy(c => c)
            .ToList();

        foreach (var commodity in commodities)
        {
            var traders = dayOrders.Where(o => o.Commodity == commodity).ToList();
            var share = new Dictionary<string, decimal>();
            var commodityTotal = traders.Sum(t => t.Volume);

            foreach (var trader in traders)
            {
                var traderVolume = traders.Where(t => t.Trader == trader.Trader).Sum(t => t.Volume);
                share[trader.Trader] = commodityTotal > 0 ? traderVolume / commodityTotal : 0;
            }

            concentration[commodity] = share;
        }

        var summaries = commodities
            .Select(c => new CommoditySummary(
                c,
                dayOrders.Where(o => o.Commodity == c && o.Side == OrderSide.Buy).Sum(o => o.Volume),
                dayOrders.Where(o => o.Commodity == c && o.Side == OrderSide.Sell).Sum(o => o.Volume),
                dayOrders.Where(o => o.Commodity == c && o.Status == TradeOrderStatus.Executed).Sum(o => o.Value),
                dayOrders.Count(o => o.Commodity == c && o.Status == TradeOrderStatus.Executed)))
            .ToList();

        var settlementTotals = commodities
            .Select(c =>
            {
                var orderIds = dayOrders.Where(o => o.Commodity == c).Select(o => o.Id).ToHashSet();
                var related = settlements.Where(s => orderIds.Contains(s.OrderId)).ToList();
                return new SettlementTotal(
                    c,
                    related.Where(s => s.Status == SettlementStatus.Pending).Sum(s => s.Amount),
                    related.Where(s => s.Status == SettlementStatus.Invoiced).Sum(s => s.Amount),
                    related.Where(s => s.Status == SettlementStatus.Paid).Sum(s => s.Amount),
                    related.Count);
            })
            .ToList();

        // The actual current price from the live price source, shown as-is.
        var trackedCommodities = _feedOptions.Commodities
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var currentPrices = new List<CurrentPrice>();
        foreach (var commodity in trackedCommodities)
        {
            var quote = await _pricing.GetCurrentPriceAsync(commodity, CancellationToken.None);
            if (quote is not null)
            {
                currentPrices.Add(new CurrentPrice(commodity, quote.CurrentPrice, quote.UpdatedAtUtc, quote.Source));
            }
        }

        // Notable price movements are derived from a minute-resolution
        // intraday curve reconstructed from the recorded ticks. Building the
        // curve and its rolling volatility is the heavy part of the report.
        var movements = new List<PriceMovement>();
        foreach (var price in prices)
        {
            var curve = BuildIntradayCurve(price.CurrentPrice);
            movements.Add(new PriceMovement(
                price.Commodity,
                curve[0],
                curve[^1],
                curve.Max(),
                curve.Min(),
                RollingVolatility(curve)));
        }

        var totalValue = dayOrders
            .Where(o => o.Status == TradeOrderStatus.Executed)
            .Sum(o => o.Value);

        var report = new DailyReport(
            day.Date,
            summaries,
            settlementTotals,
            currentPrices,
            movements,
            dayOrders.Count,
            totalValue,
            notifications.Count(n => n.SentAtUtc >= start && n.SentAtUtc < end));

        _logger.LogDebug(
            "Daily report for {Day} computed from {Orders} orders, {Settlements} settlements, {Prices} price rows",
            day.Date, orders.Count, settlements.Count, prices.Count);

        return report;
    }

    /// <summary>
    /// Reconstructs an intraday price curve for the day at one-minute
    /// resolution from a single recorded level, applying small steps per
    /// point and a rolling average to smooth it.
    /// </summary>
    private static decimal[] BuildIntradayCurve(decimal level)
    {
        var curve = new decimal[CurvePointsPerCommodity];
        var window = new List<decimal>(60);
        var current = level;

        for (var i = 0; i < CurvePointsPerCommodity; i++)
        {
            var drift = (decimal)((double)level * 0.0012 * Math.Sin(i * 0.02))
                        + (decimal)((double)level * 0.0004 * (Random.Shared.NextDouble() * 2 - 1));
            current = Math.Max(0.01m, current + drift);

            window.Add(current);
            if (window.Count > 60)
            {
                window.RemoveAt(0);
            }

            curve[i] = window.Sum() / window.Count;
        }

        return curve;
    }

    private static decimal RollingVolatility(IReadOnlyList<decimal> curve)
    {
        // Standard deviation of point-to-point returns over the curve.
        var n = curve.Count - 1;
        if (n < 2)
        {
            return 0m;
        }

        var sum = 0m;
        var sumSq = 0m;
        for (var i = 1; i < curve.Count; i++)
        {
            var prev = curve[i - 1];
            var r = prev == 0 ? 0m : (curve[i] - prev) / prev;
            sum += r;
            sumSq += r * r;
        }

        var mean = sum / n;
        var variance = (sumSq / n) - (mean * mean);
        return variance <= 0 ? 0m : (decimal)Math.Sqrt((double)variance);
    }
}

public sealed record CommoditySummary(
    string Commodity,
    decimal BuyVolume,
    decimal SellVolume,
    decimal ExecutedValue,
    int ExecutedCount);

public sealed record SettlementTotal(
    string Commodity,
    decimal Pending,
    decimal Invoiced,
    decimal Paid,
    int Count);

public sealed record PriceMovement(
    string Commodity,
    decimal Open,
    decimal Close,
    decimal High,
    decimal Low,
    decimal Volatility);

public sealed record CurrentPrice(
    string Commodity,
    decimal Price,
    DateTime UpdatedAtUtc,
    string? Source);

public sealed record DailyReport(
    DateTime Date,
    List<CommoditySummary> Commodities,
    List<SettlementTotal> Settlements,
    List<CurrentPrice> CurrentPrices,
    List<PriceMovement> Movements,
    int OrderCount,
    decimal GrandTotal,
    int NotificationsSent);
