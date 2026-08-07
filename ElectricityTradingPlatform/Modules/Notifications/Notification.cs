namespace ElectricityTradingPlatform.Modules.Notifications;

public class Notification
{
    public int Id { get; set; }

    public string RecipientTrader { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;

    public NotificationType Type { get; set; }

    public DateTime SentAtUtc { get; set; }

    public bool Read { get; set; }
}
