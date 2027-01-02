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
}
