namespace ElectricityTradingPlatform.Modules.Pricing;

/// <summary>
/// Boundary between the Orders module and wherever prices come from. Orders
/// only depends on this interface, so the source of prices can be the local
/// store or a remote Pricing service without touching order logic.
/// </summary>
public interface IPriceProvider
{
    Task<PriceQuote?> GetCurrentPriceAsync(string commodity, CancellationToken ct);
}

public sealed record PriceQuote(string Commodity, decimal CurrentPrice, DateTime UpdatedAtUtc, string? Source = null);
