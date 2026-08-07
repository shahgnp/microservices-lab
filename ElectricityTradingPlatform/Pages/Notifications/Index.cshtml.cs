using ElectricityTradingPlatform.Modules.Notifications;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ElectricityTradingPlatform.Pages.Notifications;

public class IndexModel : PageModel
{
    private readonly NotificationService _notifications;

    public IndexModel(NotificationService notifications)
    {
        _notifications = notifications;
    }

    public IReadOnlyList<Notification> Notifications { get; private set; } = Array.Empty<Notification>();

    public async Task OnGetAsync()
    {
        Notifications = await _notifications.GetRecentAsync();
    }
}
