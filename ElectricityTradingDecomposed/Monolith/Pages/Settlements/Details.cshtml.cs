using ElectricityTradingPlatform.Modules.Orders;
using ElectricityTradingPlatform.Modules.Settlement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ElectricityTradingPlatform.Pages.Settlements;

public class DetailsModel : PageModel
{
    private readonly SettlementService _settlements;
    private readonly OrderService _orders;

    public DetailsModel(SettlementService settlements, OrderService orders)
    {
        _settlements = settlements;
        _orders = orders;
    }

    public Settlement? Settlement { get; private set; }

    public TradeOrder? Order { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var settlement = await _settlements.GetByIdAsync(id);
        if (settlement is null)
        {
            return NotFound();
        }

        Settlement = settlement;
        Order = await _orders.GetByIdAsync(settlement.OrderId);
        return Page();
    }
}
