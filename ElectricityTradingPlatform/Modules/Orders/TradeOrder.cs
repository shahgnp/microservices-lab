namespace ElectricityTradingPlatform.Modules.Orders;

public class TradeOrder
{
    public int Id { get; set; }

    public string Trader { get; set; } = string.Empty;

    public string Commodity { get; set; } = string.Empty;

    public decimal Volume { get; set; }

    public decimal Price { get; set; }

    public OrderSide Side { get; set; }

    public TradeOrderStatus Status { get; set; } = TradeOrderStatus.Draft;

    public DateTime SubmittedAtUtc { get; set; }

    public DateTime? ExecutedAtUtc { get; set; }

    public bool NotificationSent { get; set; }

    public decimal Value => Volume * Price;
}
