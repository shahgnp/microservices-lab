using ElectricityTradingPlatform.Configuration;
using ElectricityTradingPlatform.Data;
using ElectricityTradingPlatform.Modules.Notifications;
using ElectricityTradingPlatform.Modules.Pricing;
using ElectricityTradingPlatform.Modules.Settlement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ElectricityTradingPlatform.Modules.Orders;

public class OrderService
{
    private readonly TradingPlatformDbContext _db;
    private readonly IPriceProvider _pricing;
    private readonly NotificationService _notifications;
    private readonly SettlementService _settlement;
    private readonly TradingOptions _options;
    private readonly ILogger<OrderService> _logger;

    public OrderService(
        TradingPlatformDbContext db,
        IPriceProvider pricing,
        NotificationService notifications,
        SettlementService settlement,
        IOptions<TradingOptions> options,
        ILogger<OrderService> logger)
    {
        _db = db;
        _pricing = pricing;
        _notifications = notifications;
        _settlement = settlement;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Submits a new order. Submission prices the order against the live
    /// market, simulates a match, sends notifications, and reconciles
    /// settlements — all in this one request.
    /// </summary>
    public async Task<TradeOrder?> SubmitOrderAsync(
        string trader,
        string commodity,
        decimal volume,
        decimal price,
        OrderSide side,
        CancellationToken ct = default)
    {
        var value = volume * price;
        if (value > _options.MaxOrderValue)
        {
            _logger.LogWarning(
                "Order for {Trader} rejected: value {Value:C} exceeds limit {Limit:C}",
                trader, value, _options.MaxOrderValue);
            return null;
        }

        var now = DateTime.UtcNow;
        var order = new TradeOrder
        {
            Trader = trader,
            Commodity = commodity,
            Volume = volume,
            Price = price,
            Side = side,
            Status = TradeOrderStatus.Submitted,
            SubmittedAtUtc = now
        };

        _db.TradeOrders.Add(order);

        // Price the order against the live market before accepting it. This
        // reaches the configured price source (in-process or remote).
        var market = await _pricing.GetCurrentPriceAsync(commodity, ct);
        if (market is not null)
        {
            _logger.LogInformation(
                "Order {OrderId} for {Commodity} priced at {Price:0.00} vs market {Market:0.00}",
                order.Id, commodity, price, market.CurrentPrice);
        }

        // A simple match: the order fills when its price is at or below the
        // current market quote for the commodity.
        if (market is not null && price <= market.CurrentPrice)
        {
            order.Status = TradeOrderStatus.Executed;
            order.ExecutedAtUtc = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();

        // Notify the trader and settle any executed orders that now have no
        // settlement, keeping all of it inside this one request.
        await _notifications.NotifyAsync(order);
        await _settlement.ReconcileExecutedOrdersAsync();

        return order;
    }

    public async Task<TradeOrder?> GetByIdAsync(int id)
    {
        return await _db.TradeOrders.FindAsync(id);
    }

    public async Task<List<TradeOrder>> GetSubmittedAsync()
    {
        return await _db.TradeOrders
            .AsNoTracking()
            .Where(o => o.Status == TradeOrderStatus.Submitted)
            .OrderByDescending(o => o.SubmittedAtUtc)
            .ToListAsync();
    }

    public async Task<List<TradeOrder>> GetRecentAsync()
    {
        return await _db.TradeOrders
            .AsNoTracking()
            .Where(o => o.Status != TradeOrderStatus.Draft)
            .OrderByDescending(o => o.SubmittedAtUtc)
            .ToListAsync();
    }
}
