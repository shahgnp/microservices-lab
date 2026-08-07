using ElectricityTradingPlatform.Modules.Orders;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ElectricityTradingPlatform.Pages.Orders;

public class IndexModel : PageModel
{
    private readonly OrderService _orders;

    public IndexModel(OrderService orders)
    {
        _orders = orders;
    }

    public IReadOnlyList<TradeOrder> Orders { get; private set; } = Array.Empty<TradeOrder>();

    public async Task OnGetAsync()
    {
        Orders = await _orders.GetRecentAsync();
    }
}
