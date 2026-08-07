using ElectricityTradingPlatform.Modules.Notifications;
using ElectricityTradingPlatform.Modules.Orders;
using ElectricityTradingPlatform.Modules.Pricing;
using ElectricityTradingPlatform.Modules.Settlement;
using Microsoft.EntityFrameworkCore;

namespace ElectricityTradingPlatform.Data;

/// <summary>
/// Single shared database context for the whole platform. Every module's
/// tables live here so that any service in the process can reach any other
/// module's data without going through an owning API.
/// </summary>
public class TradingPlatformDbContext : DbContext
{
    public TradingPlatformDbContext(DbContextOptions<TradingPlatformDbContext> options)
        : base(options)
    {
    }

    public DbSet<TradeOrder> TradeOrders => Set<TradeOrder>();

    public DbSet<MarketPrice> MarketPrices => Set<MarketPrice>();

    public DbSet<Settlement> Settlements => Set<Settlement>();

    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TradeOrder>(entity =>
        {
            entity.HasKey(o => o.Id);
            entity.Property(o => o.Status).HasConversion<string>();
            entity.Property(o => o.Side).HasConversion<string>();
            entity.HasIndex(o => new { o.Status, o.SubmittedAtUtc });
        });

        modelBuilder.Entity<MarketPrice>(entity =>
        {
            entity.HasKey(p => p.Commodity);
        });

        modelBuilder.Entity<Settlement>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Status).HasConversion<string>();
            entity.HasIndex(s => s.OrderId);
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.HasKey(n => n.Id);
            entity.Property(n => n.Type).HasConversion<string>();
            entity.HasIndex(n => n.RecipientTrader);
        });
    }
}
