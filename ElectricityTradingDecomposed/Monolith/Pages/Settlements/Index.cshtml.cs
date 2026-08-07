using ElectricityTradingPlatform.Modules.Settlement;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ElectricityTradingPlatform.Pages.Settlements;

public class IndexModel : PageModel
{
    private readonly SettlementService _settlements;

    public IndexModel(SettlementService settlements)
    {
        _settlements = settlements;
    }

    public IReadOnlyList<Settlement> Settlements { get; private set; } = Array.Empty<Settlement>();

    public async Task OnGetAsync()
    {
        Settlements = await _settlements.GetAllAsync();
    }
}
