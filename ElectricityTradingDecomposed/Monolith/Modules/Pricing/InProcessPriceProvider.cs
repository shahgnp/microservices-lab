namespace ElectricityTradingPlatform.Modules.Pricing;

/// <summary>
/// Price source backed by the monolith's own store. Reads the price the
/// in-process feed has written to the shared database.
/// </summary>
public sealed class InProcessPriceProvider : IPriceProvider
{
    private readonly PricingService _pricing;

    public InProcessPriceProvider(PricingService pricing)
    {
        _pricing = pricing;
    }

    public async Task<PriceQuote?> GetCurrentPriceAsync(string commodity, CancellationToken ct)
    {
        var price = await _pricing.GetCurrentPriceAsync(commodity);
        return price is null
            ? null
            : new PriceQuote(price.Commodity, price.CurrentPrice, price.UpdatedAtUtc);
    }
}
