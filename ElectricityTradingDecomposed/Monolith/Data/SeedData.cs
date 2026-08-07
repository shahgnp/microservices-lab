using ElectricityTradingPlatform.Modules.Notifications;
using ElectricityTradingPlatform.Modules.Orders;
using ElectricityTradingPlatform.Modules.Pricing;
using ElectricityTradingPlatform.Modules.Settlement;

namespace ElectricityTradingPlatform.Data;

public static class SeedData
{
    private static readonly string[] Traders =
    {
        "Aurora Energy",
        "Balfour Grid",
        "Caspian Power",
        "Dover Utilities",
        "Epsilon Trading"
    };

    private static readonly string[] Commodities =
    {
        "Day-Ahead Peak",
        "Base Load",
        "Intraday",
        "Renewable Offtake"
    };

    private static readonly decimal[] BaselinePrices = { 118.40m, 74.20m, 96.10m, 52.30m };

    public static void Initialize(TradingPlatformDbContext db, IServiceProvider services, bool seedMarketPrices = true)
    {
        if (db.TradeOrders.Any())
        {
            return;
        }

        var random = new Random(20260215);
        var now = DateTime.UtcNow;

        // Seed market price baselines for each tracked commodity.
        if (seedMarketPrices)
        {
            for (var i = 0; i < Commodities.Length; i++)
            {
                db.MarketPrices.Add(new MarketPrice
                {
                    Commodity = Commodities[i],
                    CurrentPrice = BaselinePrices[i],
                    UpdatedAtUtc = now.AddHours(-1)
                });
            }
        }

        // Orders across several recent days so the daily report has history,
        // with a meaningful share landing on "today".
        var orders = new List<TradeOrder>();

        for (var i = 0; i < 34; i++)
        {
            var trader = Traders[random.Next(Traders.Length)];
            var commodity = Commodities[random.Next(Commodities.Length)];
            var volume = Math.Round((decimal)(random.Next(20, 180)) + (decimal)random.NextDouble(), 2);
            var price = BaselinePrices[Array.IndexOf(Commodities, commodity)]
                * (0.9m + (decimal)random.NextDouble() * 0.2m);

            var submittedAt = now.Date.AddMinutes(random.Next(0, 22 * 60));

            var statusRoll = random.NextDouble();
            TradeOrderStatus status;
            if (statusRoll < 0.18)
            {
                status = TradeOrderStatus.Draft;
            }
            else if (statusRoll < 0.38)
            {
                status = TradeOrderStatus.Cancelled;
            }
            else if (statusRoll < 0.62)
            {
                status = TradeOrderStatus.Submitted;
            }
            else
            {
                status = TradeOrderStatus.Executed;
            }

            var order = new TradeOrder
            {
                Trader = trader,
                Commodity = commodity,
                Volume = volume,
                Price = Math.Round(price, 2),
                Side = random.NextDouble() < 0.5 ? OrderSide.Buy : OrderSide.Sell,
                Status = status,
                SubmittedAtUtc = submittedAt,
                ExecutedAtUtc = status == TradeOrderStatus.Executed ? submittedAt.AddMinutes(random.Next(1, 20)) : null,
                NotificationSent = status is TradeOrderStatus.Submitted or TradeOrderStatus.Executed
            };

            orders.Add(order);
        }

        db.TradeOrders.AddRange(orders);
        db.SaveChanges();

        // Settlements follow every executed order. Most are still pending or
        // invoiced; a handful are fully paid.
        var settlementId = 0;
        foreach (var order in orders.Where(o => o.Status == TradeOrderStatus.Executed))
        {
            settlementId++;
            var settledRoll = random.NextDouble();
            var settlementStatus = settledRoll < 0.35
                ? SettlementStatus.Pending
                : settledRoll < 0.75
                    ? SettlementStatus.Invoiced
                    : SettlementStatus.Paid;

            db.Settlements.Add(new Settlement
            {
                Id = settlementId,
                OrderId = order.Id,
                Amount = order.Value,
                Status = settlementStatus,
                SettledAtUtc = order.ExecutedAtUtc ?? order.SubmittedAtUtc
            });
        }

        db.SaveChanges();

        // Notifications mirroring the order and settlement activity.
        var notificationId = 0;
        foreach (var order in orders.Where(o => o.Status is TradeOrderStatus.Submitted or TradeOrderStatus.Executed))
        {
            notificationId++;
            db.Notifications.Add(new Notification
            {
                Id = notificationId,
                RecipientTrader = order.Trader,
                Type = order.Status == TradeOrderStatus.Executed
                    ? NotificationType.OrderExecuted
                    : NotificationType.OrderSubmitted,
                Message = order.Status == TradeOrderStatus.Executed
                    ? $"Order {order.Id} matched at {order.Price:0.00}/MWh."
                    : $"Order {order.Id} for {order.Commodity} ({order.Volume:0.##} MW) received.",
                SentAtUtc = order.ExecutedAtUtc ?? order.SubmittedAtUtc,
                Read = random.NextDouble() < 0.3
            });
        }

        db.SaveChanges();
    }
}
