namespace ElectricityTradingPlatform.Configuration;

public sealed class TradingOptions
{
    public decimal MaxOrderValue { get; set; } = 500000;
}

public sealed class MarketDataFeedOptions
{
    public decimal BaselinePrice { get; set; } = 82.50m;

    public int TickIntervalSeconds { get; set; } = 5;

    public double MaxStepPercent { get; set; } = 0.025;
}
