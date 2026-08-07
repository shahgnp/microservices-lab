using ElectricityTradingPlatform.Data;
using ElectricityTradingPlatform.Modules.Orders;
using Microsoft.EntityFrameworkCore;
using Settlement = ElectricityTradingPlatform.Modules.Settlement.Settlement;

namespace ElectricityTradingPlatform.Modules.Notifications;

public class NotificationService
{
    private readonly TradingPlatformDbContext _db;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(TradingPlatformDbContext db, ILogger<NotificationService> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// Records notifications for an order event. After writing them, the
    /// order is marked as having been notified so the caller can tell.
    /// </summary>
    public async Task NotifyAsync(TradeOrder order)
    {
        var now = DateTime.UtcNow;
        var notifications = new List<Notification>();

        if (order.Status == TradeOrderStatus.Submitted)
        {
            notifications.Add(new Notification
            {
                RecipientTrader = order.Trader,
                Type = NotificationType.OrderSubmitted,
                Message = $"Order {order.Id} for {order.Commodity} ({order.Volume:0.##} MW) received.",
                SentAtUtc = now
            });
        }

        if (order.Status == TradeOrderStatus.Executed)
        {
            notifications.Add(new Notification
            {
                RecipientTrader = order.Trader,
                Type = NotificationType.OrderExecuted,
                Message = $"Order {order.Id} matched at {order.Price:0.00}/MWh.",
                SentAtUtc = now
            });
        }

        foreach (var notification in notifications)
        {
            _db.Notifications.Add(notification);
        }

        // Flag the order so downstream callers know a notification went out.
        // The order row is written back to here, even though this is the
        // notifications module.
        order.NotificationSent = true;

        await _db.SaveChangesAsync();

        if (notifications.Count > 0)
        {
            _logger.LogInformation(
                "Recorded {Count} notification(s) for order {OrderId}",
                notifications.Count, order.Id);
        }
    }

    /// <summary>
    /// Records a notification when a settlement reaches its final state.
    /// </summary>
    public async Task NotifySettlementAsync(ElectricityTradingPlatform.Modules.Settlement.Settlement settlement, TradeOrder order)
    {
        _db.Notifications.Add(new Notification
        {
            RecipientTrader = order.Trader,
            Type = NotificationType.SettlementComplete,
            Message = $"Settlement {settlement.Id} for order {order.Id} is {settlement.Status}.",
            SentAtUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync();

        _logger.LogInformation("Settlement notification recorded for order {OrderId}", order.Id);
    }

    public async Task<List<Notification>> GetRecentAsync()
    {
        return await _db.Notifications
            .AsNoTracking()
            .OrderByDescending(n => n.SentAtUtc)
            .Take(100)
            .ToListAsync();
    }
}
