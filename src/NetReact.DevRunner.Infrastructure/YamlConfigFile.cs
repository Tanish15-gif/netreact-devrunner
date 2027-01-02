using Cronos;
using NetReact.DevRunner.Core;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace NetReact.DevRunner.Infrastructure;

public static class YamlConfigFile
{
    public static DevRunnerConfig? Read(string path)
    {
        using var reader = File.OpenText(path);
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .Build();
        try
        {
            return deserializer.Deserialize<DevRunnerConfig>(reader);
        }
        catch (YamlException exception)
        {
            throw new InvalidDataException($"Invalid YAML. {exception.Message}", exception);
        }
    }

    public static DevRunnerConfig Read(string path, string? env)
    {
        var baseConfig = Read(path) ?? throw new InvalidDataException("Base configuration is empty.");
        if (string.IsNullOrWhiteSpace(env)) return baseConfig;
        if (env.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || env.Contains("..") || Path.IsPathRooted(env))
            throw new ArgumentException($"Environment name '{env}' is unsafe.", nameof(env));

        var directory = Path.GetDirectoryName(path) ?? throw new InvalidDataException("Could not determine config directory.");
        var overlayPath = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(path)}.{env}{Path.GetExtension(path)}");
        if (!File.Exists(overlayPath))
            throw new FileNotFoundException($"Environment configuration file not found: {overlayPath}", overlayPath);
        return ConfigOverlay.Merge(baseConfig, Read(overlayPath));
    }

    public static IEnumerable<string> GetErrors(DevRunnerConfig? config, string configDirectory)
    {
        if (config is null)
        {
            yield return "The configuration is empty.";
            yield break;
        }
        if (config.Version != 1) yield return "Set version to 1.";
        if (config.Services is not { Count: > 0 } services)
        {
            yield return "Define at least one service.";
            yield break;
        }

        var serviceCycle = FindDependencyCycle(services);
        if (serviceCycle is not null)
            yield return $"Dependency cycle detected: {string.Join(" -> ", serviceCycle)}.";

        foreach (var (name, service) in services)
        {
            if (service is null)
            {
                yield return $"Service '{name}' needs a configuration.";
                continue;
            }

            if (string.IsNullOrWhiteSpace(service.Command))
                yield return $"Service '{name}' needs a command.";
            else
            {
                string? commandError = null;
                try { Validator.ValidateCommand(service.Command); }
                catch (ArgumentException exception) { commandError = exception.Message; }
                if (commandError is not null) yield return $"Service '{name}': {commandError}";
            }

            if (service.ReadyUrl is not null
                && (!Uri.TryCreate(service.ReadyUrl, UriKind.Absolute, out var readyUri)
                    || readyUri.Scheme is not ("http" or "https")))
                yield return $"Service '{name}' needs an absolute HTTP or HTTPS readyUrl.";

            if (service.ProxyUrl is not null
                && (!Uri.TryCreate(service.ProxyUrl, UriKind.Absolute, out var proxyUri)
                    || proxyUri.Scheme is not ("http" or "https")))
                yield return $"Service '{name}' proxyUrl must be an absolute HTTP or HTTPS URL.";

            if (service.Args?.Contains(null) == true)
                yield return $"Service '{name}' has a null argument.";
            else if (service.Args is not null)
            {
                foreach (var argument in service.Args)
                {
                    if (argument is null) continue;
                    string? argumentError = null;
                    try { Validator.ValidateArgument(argument); }
                    catch (ArgumentException exception) { argumentError = exception.Message; }
                    if (argumentError is not null) yield return $"Service '{name}': {argumentError}";
                }
            }

            if (service.DependsOn is not null)
            {
                foreach (var (dependency, condition) in service.DependsOn)
                {
                    if (!services.ContainsKey(dependency))
                        yield return $"Service '{name}' depends on unknown service '{dependency}'.";
                    else if (!string.IsNullOrWhiteSpace(condition)
                        && !condition.Equals("healthy", StringComparison.OrdinalIgnoreCase)
                        && !condition.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase)
                        && !condition.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
                        yield return $"Service '{name}' dependency '{dependency}' has unsupported condition '{condition}'.";
                }
            }

            if (service.StopSignal is not null
                && service.StopSignal.Trim().ToUpperInvariant() is not ("SIGINT" or "SIGTERM" or "SIGHUP"))
                yield return $"Service '{name}' has unsupported stopSignal '{service.StopSignal}'.";
            if (service.StopTimeout is < 0)
                yield return $"Service '{name}' stopTimeout cannot be negative.";
            if (service.RestartInitialDelayMs is < 0 || service.RestartMaxDelayMs is < 0)
                yield return $"Service '{name}' restart delays cannot be negative.";
            if (service.RestartJitterRatio is < 0 or > 1)
                yield return $"Service '{name}' restartJitterRatio must be between 0 and 1.";
            if (service.CpuThresholdPercent is < 0 or > 100)
                yield return $"Service '{name}' cpuThresholdPercent must be between 0 and 100.";
            if (service.ThresholdWindowSeconds is < 1)
                yield return $"Service '{name}' thresholdWindowSeconds must be at least 1.";
            if (service.ThresholdMinSamples is < 1)
                yield return $"Service '{name}' thresholdMinSamples must be at least 1.";
            if (service.MemoryThresholdBytes is < 0)
                yield return $"Service '{name}' memoryThresholdBytes cannot be negative.";
            if (service.PortBindings?.Any(binding =>
                string.IsNullOrWhiteSpace(binding.Key)
                || !System.Text.RegularExpressions.Regex.IsMatch(binding.Key, @"^[A-Za-z_][A-Za-z0-9_]*$")
                || binding.Value is < 1 or > 65535) == true)
                yield return $"Service '{name}' has an invalid portBinding; environment names and ports must be valid.";
            if (service.Env?.Values.Any(value => value is null) == true)
                yield return $"Service '{name}' has a null environment variable value.";

            if (string.IsNullOrWhiteSpace(service.WorkingDirectory))
            {
                yield return $"Service '{name}' needs a workingDirectory.";
                continue;
            }

            var fullRoot = Path.GetFullPath(configDirectory);
            var targetPath = Path.GetFullPath(Path.Combine(configDirectory, service.WorkingDirectory));
            if (!IsWithin(fullRoot, targetPath))
            {
                yield return $"Service '{name}' has an unsafe workingDirectory outside the configuration root.";
                continue;
            }
            if (!Directory.Exists(targetPath))
            {
                yield return $"Service '{name}' cannot find folder '{service.WorkingDirectory}'.";
                continue;
            }
            if (service.PreStart is not null && !File.Exists(Path.Combine(targetPath, service.PreStart)))
                yield return $"Service '{name}' cannot find PreStart file '{service.PreStart}'.";
            if (service.PostStop is not null && !File.Exists(Path.Combine(targetPath, service.PostStop)))
                yield return $"Service '{name}' cannot find PostStop file '{service.PostStop}'.";
        }

        var portReferencePattern = new System.Text.RegularExpressions.Regex(
            @"\$\{(?<service>[A-Za-z0-9_-]+)\.(?<variable>[A-Za-z_][A-Za-z0-9_]*)\}",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        foreach (var (serviceName, service) in services)
        {
            if (service?.Env is null) continue;
            foreach (var value in service.Env.Values)
            {
                if (value is null) continue;
                foreach (System.Text.RegularExpressions.Match match in portReferencePattern.Matches(value))
                {
                    var targetService = match.Groups["service"].Value;
                    var variable = match.Groups["variable"].Value;
                    if (!services.TryGetValue(targetService, out var targetConfig)
                        || targetConfig?.PortBindings?.ContainsKey(variable) != true)
                        yield return $"Service '{serviceName}' references an unknown dynamic port '{match.Value}'.";
                }
            }
        }

        if (config.Proxy is { } proxy)
        {
            var validListenUrl = Uri.TryCreate(proxy.ListenUrl, UriKind.Absolute, out var listenUri)
                && listenUri.Scheme is "http" or "https";
            if (!validListenUrl) yield return "Proxy listenUrl must be an absolute HTTP or HTTPS URL.";
            if (proxy.Https == true && (!validListenUrl || listenUri!.Scheme != "https"))
                yield return "Proxy https requires an https listenUrl.";
            if (proxy.Routes is not { Count: > 0 } routes)
                yield return "Proxy must define at least one route.";
            else
            {
                foreach (var (prefix, route) in routes)
                {
                    if (route is null)
                    {
                        yield return $"Proxy route '{prefix}' needs a configuration.";
                        continue;
                    }
                    if (string.IsNullOrWhiteSpace(prefix) || !prefix.StartsWith('/'))
                        yield return $"Proxy route '{prefix}' must use an absolute path prefix.";
                    if (string.IsNullOrWhiteSpace(route.Service) || !services.ContainsKey(route.Service))
                        yield return $"Proxy route '{prefix}' references an unknown service.";
                    else if (string.IsNullOrWhiteSpace(services[route.Service]?.ProxyUrl))
                        yield return $"Proxy service '{route.Service}' needs a proxyUrl.";
                    if (route.LatencyMs is < 0)
                        yield return $"Proxy route '{prefix}' latencyMs cannot be negative.";
                    if (route.PacketLossPercent is < 0 or > 100)
                        yield return $"Proxy route '{prefix}' packetLossPercent must be between 0 and 100.";
                }
            }
        }

        if (config.Workflows is not null)
        {
            foreach (var (workflowName, workflow) in config.Workflows)
            {
                if (workflow?.Tasks is not { Count: > 0 } tasks)
                {
                    yield return $"Workflow '{workflowName}' must define at least one task.";
                    continue;
                }
                foreach (var (taskName, task) in tasks)
                {
                    if (task is null || string.IsNullOrWhiteSpace(task.Command))
                    {
                        yield return $"Workflow '{workflowName}' task '{taskName}' needs a command.";
                        continue;
                    }
                    string? commandError = null;
                    try { Validator.ValidateCommand(task.Command); }
                    catch (ArgumentException exception) { commandError = exception.Message; }
                    if (commandError is not null)
                        yield return $"Workflow '{workflowName}' task '{taskName}': {commandError}";
                    if (task.DependsOn?.Any(string.IsNullOrWhiteSpace) == true)
                        yield return $"Workflow '{workflowName}' task '{taskName}' has an empty dependency.";
                    else if (task.DependsOn?.Any(dependency => !tasks.ContainsKey(dependency)) == true)
                        yield return $"Workflow '{workflowName}' task '{taskName}' has an unknown dependency.";
                    if (task.Args?.Contains(null) == true)
                        yield return $"Workflow '{workflowName}' task '{taskName}' has a null argument.";
                    else if (task.Args is not null)
                    {
                        foreach (var argument in task.Args)
                        {
                            string? argumentError = null;
                            try { Validator.ValidateArgument(argument!); }
                            catch (ArgumentException exception) { argumentError = exception.Message; }
                            if (argumentError is not null)
                                yield return $"Workflow '{workflowName}' task '{taskName}': {argumentError}";
                        }
                    }
                }
                if (HasWorkflowCycle(tasks))
                    yield return $"Workflow '{workflowName}' contains a dependency cycle.";
            }
        }

        if (config.Schedule is not null)
        {
            foreach (var (taskName, task) in config.Schedule)
            {
                if (task is null || string.IsNullOrWhiteSpace(task.Command))
                {
                    yield return $"Scheduled task '{taskName}' needs a command.";
                    continue;
                }
                if (string.IsNullOrWhiteSpace(task.Cron))
                {
                    yield return $"Scheduled task '{taskName}' needs a cron expression.";
                    continue;
                }
                string? commandError = null;
                try { Validator.ValidateCommand(task.Command); }
                catch (ArgumentException exception) { commandError = exception.Message; }
                if (commandError is not null) yield return $"Scheduled task '{taskName}': {commandError}";
                var invalidCron = false;
                try { CronExpression.Parse(task.Cron); }
                catch (CronFormatException)
                {
                    invalidCron = true;
                }
                if (invalidCron)
                    yield return $"Scheduled task '{taskName}' has an invalid cron expression.";
                if (task.Args?.Contains(null) == true)
                    yield return $"Scheduled task '{taskName}' has a null argument.";
            }
        }

        if (config.Plugins?.Any(string.IsNullOrWhiteSpace) == true)
            yield return "Plugin paths cannot be null or empty.";
    }

    private static bool IsWithin(string root, string target)
    {
        var relative = Path.GetRelativePath(root, target);
        return !Path.IsPathRooted(relative)
            && !relative.Equals("..", StringComparison.Ordinal)
            && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            && !relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal);
    }

    private static bool HasWorkflowCycle(IReadOnlyDictionary<string, WorkflowTaskConfig?> tasks)
    {
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        return tasks.Keys.Any(Visit);

        bool Visit(string taskName)
        {
            if (visiting.Contains(taskName)) return true;
            if (!visited.Add(taskName)) return false;
            visiting.Add(taskName);
            if (tasks[taskName]?.DependsOn?.Any(dependency =>
                tasks.ContainsKey(dependency) && Visit(dependency)) == true)
                return true;
            visiting.Remove(taskName);
            return false;
        }
    }

    private static IReadOnlyList<string>? FindDependencyCycle(
        IReadOnlyDictionary<string, ServiceConfig?> services)
    {
        var states = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        foreach (var name in services.Keys)
        {
            var cycle = Visit(name);
            if (cycle is not null) return cycle;
        }
        return null;

        IReadOnlyList<string>? Visit(string name)
        {
            if (states.TryGetValue(name, out var state))
            {
                if (state != 1) return null;
                var items = stack.ToArray();
                var index = Array.FindIndex(items, item => string.Equals(item, name, StringComparison.Ordinal));
                return index < 0 ? [name, name] : items.Take(index + 1).Reverse().Append(name).ToArray();
            }
            states[name] = 1;
            stack.Push(name);
            if (services.TryGetValue(name, out var service) && service?.DependsOn is not null)
            {
                foreach (var dependency in service.DependsOn.Keys)
                {
                    if (services.ContainsKey(dependency))
                    {
                        var cycle = Visit(dependency);
                        if (cycle is not null) return cycle;
                    }
                }
            }
            stack.Pop();
            states[name] = 2;
            return null;
        }
    }
}
