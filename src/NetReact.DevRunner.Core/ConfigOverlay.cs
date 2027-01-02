namespace NetReact.DevRunner.Core;

public static class ConfigOverlay
{
    public static DevRunnerConfig Merge(DevRunnerConfig baseConfig, DevRunnerConfig? overlayConfig)
    {
        ArgumentNullException.ThrowIfNull(baseConfig);
        if (overlayConfig is null)
        {
            return baseConfig;
        }

        var merged = new DevRunnerConfig
        {
            Version = overlayConfig.Version != 0 ? overlayConfig.Version : baseConfig.Version,
            Services = baseConfig.Services is null ? null : new Dictionary<string, ServiceConfig?>(baseConfig.Services),
            Proxy = overlayConfig.Proxy ?? baseConfig.Proxy,
            Workflows = overlayConfig.Workflows ?? baseConfig.Workflows,
            Schedule = overlayConfig.Schedule ?? baseConfig.Schedule,
            Plugins = overlayConfig.Plugins ?? baseConfig.Plugins
        };

        if (overlayConfig.Services is not null)
        {
            merged.Services ??= new Dictionary<string, ServiceConfig?>();
            foreach (var (name, overlayService) in overlayConfig.Services)
            {
                if (overlayService is null)
                {
                    merged.Services[name] = null;
                    continue;
                }

                if (merged.Services.TryGetValue(name, out var baseService) && baseService is not null)
                {
                    merged.Services[name] = new ServiceConfig
                    {
                        WorkingDirectory = overlayService.WorkingDirectory ?? baseService.WorkingDirectory,
                        ReadyUrl = overlayService.ReadyUrl ?? baseService.ReadyUrl,
                        DependsOn = overlayService.DependsOn ?? baseService.DependsOn,
                        Command = overlayService.Command ?? baseService.Command,
                        Args = overlayService.Args ?? baseService.Args,
                        Env = MergeEnv(baseService.Env, overlayService.Env),
                        PreStart = overlayService.PreStart ?? baseService.PreStart,
                        PostStop = overlayService.PostStop ?? baseService.PostStop,
                        StopSignal = overlayService.StopSignal ?? baseService.StopSignal,
                        StopTimeout = overlayService.StopTimeout ?? baseService.StopTimeout,
                        RestartPolicy = overlayService.RestartPolicy ?? baseService.RestartPolicy,
                        RestartInitialDelayMs = overlayService.RestartInitialDelayMs ?? baseService.RestartInitialDelayMs,
                        RestartMaxDelayMs = overlayService.RestartMaxDelayMs ?? baseService.RestartMaxDelayMs,
                        RestartJitterRatio = overlayService.RestartJitterRatio ?? baseService.RestartJitterRatio,
                        CpuThresholdPercent = overlayService.CpuThresholdPercent ?? baseService.CpuThresholdPercent,
                        MemoryThresholdBytes = overlayService.MemoryThresholdBytes ?? baseService.MemoryThresholdBytes,
                        AutoRestartOnThreshold = overlayService.AutoRestartOnThreshold ?? baseService.AutoRestartOnThreshold,
                        ThresholdWindowSeconds = overlayService.ThresholdWindowSeconds ?? baseService.ThresholdWindowSeconds,
                        ThresholdMinSamples = overlayService.ThresholdMinSamples ?? baseService.ThresholdMinSamples,
                        Secrets = overlayService.Secrets is null ? baseService.Secrets : overlayService.Secrets,
                        AllowedRoles = overlayService.AllowedRoles ?? baseService.AllowedRoles,
                        OtlpEndpoint = overlayService.OtlpEndpoint ?? baseService.OtlpEndpoint,
                        OtlpProtocol = overlayService.OtlpProtocol ?? baseService.OtlpProtocol,
                        TraceHeader = overlayService.TraceHeader ?? baseService.TraceHeader,
                        ProxyUrl = overlayService.ProxyUrl ?? baseService.ProxyUrl,
                        PortBindings = overlayService.PortBindings ?? baseService.PortBindings
                    };
                }
                else
                {
                    merged.Services[name] = new ServiceConfig
                    {
                        WorkingDirectory = overlayService.WorkingDirectory,
                        ReadyUrl = overlayService.ReadyUrl,
                        DependsOn = overlayService.DependsOn,
                        Command = overlayService.Command,
                        Args = overlayService.Args,
                        Env = overlayService.Env is null ? null : new Dictionary<string, string?>(overlayService.Env),
                        PreStart = overlayService.PreStart,
                        PostStop = overlayService.PostStop,
                        StopSignal = overlayService.StopSignal,
                        StopTimeout = overlayService.StopTimeout,
                        RestartPolicy = overlayService.RestartPolicy,
                        RestartInitialDelayMs = overlayService.RestartInitialDelayMs,
                        RestartMaxDelayMs = overlayService.RestartMaxDelayMs,
                        RestartJitterRatio = overlayService.RestartJitterRatio,
                        CpuThresholdPercent = overlayService.CpuThresholdPercent,
                        MemoryThresholdBytes = overlayService.MemoryThresholdBytes,
                        AutoRestartOnThreshold = overlayService.AutoRestartOnThreshold,
                        ThresholdWindowSeconds = overlayService.ThresholdWindowSeconds,
                        ThresholdMinSamples = overlayService.ThresholdMinSamples,
                        Secrets = overlayService.Secrets,
                        AllowedRoles = overlayService.AllowedRoles,
                        OtlpEndpoint = overlayService.OtlpEndpoint,
                        OtlpProtocol = overlayService.OtlpProtocol,
                        TraceHeader = overlayService.TraceHeader,
                        ProxyUrl = overlayService.ProxyUrl,
                        PortBindings = overlayService.PortBindings
                    };
                }
            }
        }

        return merged;
    }

    private static Dictionary<string, string?>? MergeEnv(Dictionary<string, string?>? baseEnv, Dictionary<string, string?>? overlayEnv)
    {
        if (baseEnv is null && overlayEnv is null) return null;
        var result = baseEnv is null ? new Dictionary<string, string?>() : new Dictionary<string, string?>(baseEnv);
        if (overlayEnv is not null)
        {
            foreach (var (k, v) in overlayEnv)
            {
                result[k] = v;
            }
        }
        return result;
    }
}
