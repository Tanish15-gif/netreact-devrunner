namespace NetReact.DevRunner.Infrastructure;

public static class RestartBackoff
{
    public static TimeSpan Calculate(int attempt, int initialDelayMs = 1000, int maxDelayMs = 30000, double jitterRatio = 0.2)
    {
        if (attempt < 0) attempt = 0;
        if (initialDelayMs < 0) initialDelayMs = 0;
        if (maxDelayMs < initialDelayMs) maxDelayMs = initialDelayMs;
        if (jitterRatio < 0) jitterRatio = 0;
        if (jitterRatio > 1) jitterRatio = 1;

        var exponential = (double)initialDelayMs * Math.Pow(2, Math.Min(attempt, 30));
        var capped = Math.Min(exponential, maxDelayMs);
        var jitter = Random.Shared.NextDouble() * 2 * jitterRatio - jitterRatio;
        return TimeSpan.FromMilliseconds(Math.Max(0, capped * (1 + jitter)));
    }
}
