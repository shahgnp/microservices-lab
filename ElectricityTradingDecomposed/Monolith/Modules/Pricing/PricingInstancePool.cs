namespace ElectricityTradingPlatform.Modules.Pricing;

/// <summary>
/// Holds the base URLs of the deployed Pricing service instances and rotates
/// through them. With one URL this is a plain fixed target; with several it
/// round-robins per call so the monolith spreads load across instances.
/// </summary>
public sealed class PricingInstancePool
{
    private readonly string[] _baseUrls;
    private int _index;

    public PricingInstancePool(string instanceUrls)
    {
        var urls = (instanceUrls ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        _baseUrls = urls.Length == 0
            ? new[] { "http://localhost:5200" }
            : urls;

        _index = Random.Shared.Next(_baseUrls.Length);
    }

    public int Count => _baseUrls.Length;

    public string[] All => _baseUrls;

    /// <summary>
    /// Returns the next base URL in round-robin order.
    /// </summary>
    public string Next()
    {
        var slot = System.Threading.Interlocked.Increment(ref _index) % _baseUrls.Length;
        return _baseUrls[slot];
    }
}
