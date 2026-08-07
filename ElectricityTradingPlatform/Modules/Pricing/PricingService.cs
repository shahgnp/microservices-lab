using ElectricityTradingPlatform.Data;
using Microsoft.EntityFrameworkCore;

namespace ElectricityTradingPlatform.Modules.Pricing;

public class PricingService
{
    private readonly TradingPlatformDbContext _db;
    private readonly ILogger<PricingService> _logger;

    public PricingService(TradingPlatformDbContext db, ILogger<PricingService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<MarketPrice?> GetCurrentPriceAsync(string commodity)
    {
        return await _db.MarketPrices.AsNoTracking().FirstOrDefaultAsync(p => p.Commodity == commodity);
    }

    public async Task<List<MarketPrice>> GetAllAsync()
    {
        return await _db.MarketPrices.AsNoTracking().OrderBy(p => p.Commodity).ToListAsync();
    }

    public async Task<decimal?> GetCurrentPriceOrBaselineAsync(string commodity, decimal baseline)
    {
        var current = await GetCurrentPriceAsync(commodity);
        if (current is not null)
        {
            return current.CurrentPrice;
        }

        _logger.LogDebug("No recorded price for {Commodity}; falling back to baseline {Baseline:0.00}", commodity, baseline);
        return baseline;
    }
}
