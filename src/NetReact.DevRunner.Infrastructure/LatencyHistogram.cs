namespace NetReact.DevRunner.Infrastructure;

public sealed class LatencyHistogram
{
    private readonly List<double> _samples = new();
    private readonly object _lock = new();

    public void Add(double latencyMs)
    {
        lock (_lock)
        {
            _samples.Add(latencyMs);
        }
    }

    public (double Min, double Max, double Average, int Count) GetStats()
    {
        lock (_lock)
        {
            if (_samples.Count == 0) return (0, 0, 0, 0);
            return (_samples.Min(), _samples.Max(), _samples.Average(), _samples.Count);
        }
    }

    public (double P95, double P99) GetPercentiles()
    {
        lock (_lock)
        {
            if (_samples.Count == 0) return (0, 0);
            var sorted = _samples.OrderBy(value => value).ToArray();
            return (Percentile(sorted, 0.95), Percentile(sorted, 0.99));
        }
    }

    private static double Percentile(IReadOnlyList<double> sorted, double percentile)
    {
        var index = (sorted.Count - 1) * percentile;
        var lower = (int)Math.Floor(index);
        var upper = (int)Math.Ceiling(index);
        if (lower == upper) return sorted[lower];
        return sorted[lower] + (sorted[upper] - sorted[lower]) * (index - lower);
    }
}
