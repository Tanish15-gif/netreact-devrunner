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
            Services = baseConfig.Services is null ? null : new Dictionary<string, ServiceConfig?>(baseConfig.Services)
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
                        Command = overlayService.Command ?? baseService.Command,
                        Args = overlayService.Args ?? baseService.Args,
                        Env = MergeEnv(baseService.Env, overlayService.Env),
                        PreStart = overlayService.PreStart ?? baseService.PreStart,
                        PostStop = overlayService.PostStop ?? baseService.PostStop
                    };
                }
                else
                {
                    merged.Services[name] = new ServiceConfig
                    {
                        WorkingDirectory = overlayService.WorkingDirectory,
                        ReadyUrl = overlayService.ReadyUrl,
                        Command = overlayService.Command,
                        Args = overlayService.Args,
                        Env = overlayService.Env is null ? null : new Dictionary<string, string?>(overlayService.Env),
                        PreStart = overlayService.PreStart,
                        PostStop = overlayService.PostStop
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
