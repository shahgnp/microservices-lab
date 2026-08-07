namespace PricingService.Api.Configuration;

public sealed class MarketDataFeedOptions
{
    public decimal BaselinePrice { get; set; } = 82.50m;

    public int TickIntervalSeconds { get; set; } = 5;

    public double MaxStepPercent { get; set; } = 0.025;

    public string Commodities { get; set; } =
        "Day-Ahead Peak,Base Load,Intraday,Renewable Offtake";
}
