using Microsoft.EntityFrameworkCore;

namespace PricingService.Api.Data;

public class PricingDbContext : DbContext
{
    public PricingDbContext(DbContextOptions<PricingDbContext> options)
        : base(options)
    {
    }

    public DbSet<MarketPrice> MarketPrices => Set<MarketPrice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MarketPrice>(entity =>
        {
            entity.HasKey(p => p.Commodity);
        });
    }
}
