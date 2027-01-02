namespace NetReact.DevRunner.Infrastructure;

public enum ServiceAction
{
    Toggle,
    Restart,
    Build,
    Start,
    Stop
}

public readonly record struct ServiceRequest(ServiceAction Action, string? Service, IReadOnlyCollection<string>? ApprovedStops = null);

public enum ServiceUpdateKind
{
    Notice,
    Starting,
    Started,
    WaitingForReady,
    Ready,
    Output,
    ErrorOutput,
    Stopping,
    Stopped,
    Failure,
    Metrics,
    ProbeLatency,
    ProbeStats,
    Alert
}

public readonly record struct ServiceUpdate(string? Service, ServiceUpdateKind Kind, string Message)
{
    public string? BuildService { get; init; }
    public double? CpuPercent { get; init; }
    public long? MemoryBytes { get; init; }
    public double? LatencyMs { get; init; }
    public double? MinLatency { get; init; }
    public double? MaxLatency { get; init; }
    public double? AverageLatency { get; init; }
    public int? LatencyCount { get; init; }
    public double? P95Latency { get; init; }
    public double? P99Latency { get; init; }
    public string? TraceId { get; init; }
}
