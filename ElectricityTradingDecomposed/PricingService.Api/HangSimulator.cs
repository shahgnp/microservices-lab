namespace PricingService.Api;

/// <summary>
/// Demo-only fault injection. Holds a one-shot "hang" that makes the next
/// price request delay for a number of seconds, so a facilitator can show a
/// stuck downstream call without corrupting state. Reachable only via the
/// /debug/simulate-hang endpoint, which is mapped only outside Production.
/// </summary>
public sealed class HangSimulator
{
    private readonly object _gate = new();
    private int _nextHangSeconds;

    public void Arm(int seconds)
    {
        lock (_gate)
        {
            _nextHangSeconds = seconds;
        }
    }

    /// <summary>
    /// If a hang is armed, delays for that duration and consumes it. Returns
    /// immediately otherwise.
    /// </summary>
    public async Task ApplyIfAnyAsync(CancellationToken ct)
    {
        int seconds;
        lock (_gate)
        {
            seconds = _nextHangSeconds;
            _nextHangSeconds = 0;
        }

        if (seconds > 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), ct);
        }
    }
}
