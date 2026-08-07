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

    public string Commodities { get; set; } = "Day-Ahead Peak,Base Load,Intraday,Renewable Offtake";

    public string InstanceUrls { get; set; } = "http://localhost:5200";

    public int RequestTimeoutMs { get; set; } = 600;
}
