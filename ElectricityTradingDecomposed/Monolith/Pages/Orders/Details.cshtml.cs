using ElectricityTradingPlatform.Modules.Orders;
using ElectricityTradingPlatform.Modules.Settlement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ElectricityTradingPlatform.Pages.Orders;

public class DetailsModel : PageModel
{
    private readonly OrderService _orders;
    private readonly SettlementService _settlements;

    public DetailsModel(OrderService orders, SettlementService settlements)
    {
        _orders = orders;
        _settlements = settlements;
    }

    public TradeOrder? Order { get; private set; }

    public IReadOnlyList<Settlement> Settlements { get; private set; } = Array.Empty<Settlement>();

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var order = await _orders.GetByIdAsync(id);
        if (order is null)
        {
            return NotFound();
        }

        Order = order;
        Settlements = await _settlements.GetForOrderAsync(id);
        return Page();
    }
}
