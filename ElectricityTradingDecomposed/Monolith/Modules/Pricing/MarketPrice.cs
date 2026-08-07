namespace ElectricityTradingPlatform.Modules.Pricing;

public class MarketPrice
{
    public string Commodity { get; set; } = string.Empty;

    public decimal CurrentPrice { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
