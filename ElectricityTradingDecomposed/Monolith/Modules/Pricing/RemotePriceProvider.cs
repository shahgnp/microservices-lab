using System.Collections.Concurrent;
using System.Net.Http.Json;
using ElectricityTradingPlatform.Configuration;
using Microsoft.Extensions.Options;

namespace ElectricityTradingPlatform.Modules.Pricing;

/// <summary>
/// Price source backed by one or more remote PricingService.Api instances,
/// reached over HTTP. Requests time out after a short budget, retry once, and
/// fall back to a last-known price rather than failing the caller.
///
/// Deliberate exception to "no static system-of-record state": the
/// last-known-price cache below is an in-memory fallback only, never the
/// source of truth. It exists so order submission can degrade gracefully when
/// the remote pricing service is unreachable, and is intentionally narrow.
/// </summary>
public sealed class RemotePriceProvider : IPriceProvider
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly PricingInstancePool _pool;
    private readonly decimal _baseline;
    private readonly ILogger<RemotePriceProvider> _logger;

    // In-memory last-known price per commodity, used only when the remote
    // service cannot be reached. Populated from successful responses.
    private readonly ConcurrentDictionary<string, PriceQuote> _lastKnown = new();

    public RemotePriceProvider(
        IHttpClientFactory httpFactory,
        PricingInstancePool pool,
        IOptions<MarketDataFeedOptions> options,
        ILogger<RemotePriceProvider> logger)
    {
        _httpFactory = httpFactory;
        _pool = pool;
        _baseline = options.Value.BaselinePrice;
        _logger = logger;
    }

    public async Task<PriceQuote?> GetCurrentPriceAsync(string commodity, CancellationToken ct)
    {
        var http = _httpFactory.CreateClient("pricing");

        // Attempt the call once, then retry once against (possibly) another
        // instance before giving up on the network path.
        for (var attempt = 0; attempt <= 1; attempt++)
        {
            var baseUrl = _pool.Next();
            try
            {
                using var response = await http.GetAsync(
                    $"{baseUrl}/prices/{Uri.EscapeDataString(commodity)}", ct);

                if (response.IsSuccessStatusCode)
                {
                    var quote = await response.Content.ReadFromJsonAsync<PriceQuote>(ct);
                    if (quote is not null)
                    {
                        _lastKnown[commodity] = quote;
                        _logger.LogDebug("Price for {Commodity} served by instance {Instance}", commodity, baseUrl);
                        return quote with { Source = baseUrl };
                    }
                }

                _logger.LogWarning(
                    "Pricing instance {Instance} returned {Status} for {Commodity}",
                    baseUrl, response.StatusCode, commodity);
            }
            catch (Exception ex) when (ex is TaskCanceledException or HttpRequestException)
            {
                _logger.LogWarning(
                    "Pricing service unreachable at {Instance} for {Commodity}: {Reason}",
                    baseUrl, commodity, ex.Message);
            }
        }

        // Fallback path: serve the last price we successfully read for this
        // commodity, or the configured baseline if we have never seen one.
        if (_lastKnown.TryGetValue(commodity, out var cached))
        {
            _logger.LogWarning(
                "Falling back to last known price for {Commodity}: {Price:0.00}",
                commodity, cached.CurrentPrice);
            return cached with { Source = "last-known (fallback)" };
        }

        _logger.LogWarning(
            "Falling back to baseline price for {Commodity}: {Price:0.00}",
            commodity, _baseline);
        return new PriceQuote(commodity, _baseline, DateTime.UtcNow, "baseline (fallback)");
    }
}
