namespace ElectricityTradingPlatform.Modules.Settlement;

public class Settlement
{
    public int Id { get; set; }

    public int OrderId { get; set; }

    public decimal Amount { get; set; }

    public SettlementStatus Status { get; set; } = SettlementStatus.Pending;

    public DateTime SettledAtUtc { get; set; }
}
