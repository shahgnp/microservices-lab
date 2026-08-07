using ElectricityTradingPlatform.Modules.Reporting;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ElectricityTradingPlatform.Pages.Reports;

public class DailyModel : PageModel
{
    private readonly ReportingService _reporting;

    public DailyModel(ReportingService reporting)
    {
        _reporting = reporting;
    }

    public DailyReport? Report { get; private set; }

    public async Task OnGetAsync()
    {
        Report = await _reporting.BuildDailySummaryAsync(DateTime.UtcNow.Date);
    }
}
