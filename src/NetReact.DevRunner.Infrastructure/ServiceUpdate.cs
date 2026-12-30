namespace NetReact.DevRunner.Infrastructure;

public enum ServiceAction
{
    Toggle,
    Restart,
    Build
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
    Metrics
}

public readonly record struct ServiceUpdate(string? Service, ServiceUpdateKind Kind, string Message)
{
    public string? BuildService { get; init; }
    public double? CpuPercent { get; init; }
    public long? MemoryBytes { get; init; }
}
