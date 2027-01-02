namespace NetReact.DevRunner.Core;

public sealed class DevRunnerConfig
{
    public int Version { get; set; }
    public Dictionary<string, ServiceConfig?>? Services { get; set; }
    public ProxyConfig? Proxy { get; set; }
    public Dictionary<string, WorkflowConfig?>? Workflows { get; set; }
    public Dictionary<string, ScheduledTaskConfig?>? Schedule { get; set; }
    public List<string>? Plugins { get; set; }
}

public sealed class ServiceConfig
{
    public string? WorkingDirectory { get; set; }
    public string? ReadyUrl { get; set; }
    public Dictionary<string, string?>? DependsOn { get; set; }
    public string? Command { get; set; }
    public List<string?>? Args { get; set; }
    public Dictionary<string, string?>? Env { get; set; }
    public Dictionary<string, string?>? Secrets { get; set; }
    public string? PreStart { get; set; }
    public string? PostStop { get; set; }
    public string? StopSignal { get; set; }
    public int? StopTimeout { get; set; }
    public bool? RestartPolicy { get; set; }
    public int? RestartInitialDelayMs { get; set; }
    public int? RestartMaxDelayMs { get; set; }
    public double? RestartJitterRatio { get; set; }
    public double? CpuThresholdPercent { get; set; }
    public long? MemoryThresholdBytes { get; set; }
    public bool? AutoRestartOnThreshold { get; set; }
    public int? ThresholdWindowSeconds { get; set; }
    public int? ThresholdMinSamples { get; set; }
    public List<string>? AllowedRoles { get; set; }
    public string? OtlpEndpoint { get; set; }
    public string? OtlpProtocol { get; set; }
    public string? TraceHeader { get; set; }
    public string? ProxyUrl { get; set; }
    public Dictionary<string, int>? PortBindings { get; set; }
}

public sealed class ProxyConfig
{
    public string? ListenUrl { get; set; }
    public bool? Https { get; set; }
    public Dictionary<string, ProxyRouteConfig?>? Routes { get; set; }
}

public sealed class ProxyRouteConfig
{
    public string? Service { get; set; }
    public int? LatencyMs { get; set; }
    public double? PacketLossPercent { get; set; }
}

public sealed class WorkflowConfig
{
    public Dictionary<string, WorkflowTaskConfig?>? Tasks { get; set; }
}

public sealed class WorkflowTaskConfig
{
    public string? Command { get; set; }
    public List<string?>? Args { get; set; }
    public string? WorkingDirectory { get; set; }
    public List<string>? DependsOn { get; set; }
}

public sealed class ScheduledTaskConfig
{
    public string? Cron { get; set; }
    public string? Command { get; set; }
    public List<string?>? Args { get; set; }
    public string? WorkingDirectory { get; set; }
}