using ElectricityTradingPlatform.Data;
using ElectricityTradingPlatform.Modules.Orders;
using Microsoft.EntityFrameworkCore;

namespace ElectricityTradingPlatform.Modules.Settlement;

public class SettlementService
{
    private readonly TradingPlatformDbContext _db;
    private readonly ILogger<SettlementService> _logger;

    public SettlementService(TradingPlatformDbContext db, ILogger<SettlementService> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// Finds orders that have been matched and creates a pending settlement
    /// for any that do not already have one.
    /// </summary>
    public async Task ReconcileExecutedOrdersAsync()
    {
        // Look up newly matched orders straight from the order table. The
        // order module exposes no query for "executed and unsettled", so the
        // settlement step reaches into the shared table directly.
        var executedOrderIds = await _db.TradeOrders
            .Where(o => o.Status == TradeOrderStatus.Executed)
            .Select(o => o.Id)
            .ToListAsync();

        var settledOrderIds = await _db.Settlements
            .Select(s => s.OrderId)
            .ToListAsync();

        var pendingOrderIds = executedOrderIds.Except(settledOrderIds).ToList();

        foreach (var orderId in pendingOrderIds)
        {
            var order = await _db.TradeOrders.FindAsync(orderId);
            if (order is null)
            {
                continue;
            }

            _db.Settlements.Add(new Settlement
            {
                OrderId = order.Id,
                Amount = order.Value,
                Status = SettlementStatus.Pending,
                SettledAtUtc = DateTime.UtcNow
            });

            _logger.LogInformation(
                "Settlement created for order {OrderId}, amount {Amount:0.00}",
                order.Id, order.Value);
        }

        await _db.SaveChangesAsync();
    }

    public async Task<List<Settlement>> GetAllAsync()
    {
        return await _db.Settlements
            .AsNoTracking()
            .OrderByDescending(s => s.SettledAtUtc)
            .ToListAsync();
    }

    public async Task<Settlement?> GetByIdAsync(int id)
    {
        return await _db.Settlements.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
    }

    public async Task<List<Settlement>> GetForOrderAsync(int orderId)
    {
        return await _db.Settlements
            .AsNoTracking()
            .Where(s => s.OrderId == orderId)
            .ToListAsync();
    }
}
