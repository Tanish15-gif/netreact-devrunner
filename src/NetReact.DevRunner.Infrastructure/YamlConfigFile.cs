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

        if (string.IsNullOrWhiteSpace(env))
        {
            return baseConfig;
        }

        if (env.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || env.Contains("..") || Path.IsPathRooted(env))
        {
            throw new ArgumentException($"Environment name '{env}' is unsafe.", nameof(env));
        }

        var directory = Path.GetDirectoryName(path) ?? throw new InvalidDataException("Could not determine config directory.");
        var fileName = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        var overlayPath = Path.Combine(directory, $"{fileName}.{env}{extension}");

        if (!File.Exists(overlayPath))
        {
            throw new FileNotFoundException($"Environment configuration file not found: {overlayPath}", overlayPath);
        }

        var overlayConfig = Read(overlayPath);
        return ConfigOverlay.Merge(baseConfig, overlayConfig);
    }

    public static IEnumerable<string> GetErrors(DevRunnerConfig? config, string configDirectory)
    {
        if (config is null)
        {
            yield return "The configuration is empty.";
            yield break;
        }

        if (config.Version != 1)
        {
            yield return "Set version to 1.";
        }

        if (config.Services is not { Count: > 0 } services)
        {
            yield return "Define at least one service.";
            yield break;
        }

        var cycle = FindDependencyCycle(services);
        if (cycle is not null)
        {
            yield return $"Dependency cycle detected: {string.Join(" -> ", cycle)}.";
        }

        foreach (var (name, service) in services)
        {
            if (service is null)
            {
                yield return $"Service '{name}' needs a configuration.";
                continue;
            }

            if (string.IsNullOrWhiteSpace(service.Command))
            {
                yield return $"Service '{name}' needs a command.";
            }
            else
            {
                var error = "";
                try
                {
                    Validator.ValidateCommand(service.Command);
                }
                catch (ArgumentException ex)
                {
                    error = ex.Message;
                }
                if (!string.IsNullOrEmpty(error))
                {
                    yield return $"Service '{name}': {error}";
                }
            }

            if (service.ReadyUrl is not null && (!Uri.TryCreate(service.ReadyUrl, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("http" or "https")))
            {
                yield return $"Service '{name}' needs an absolute HTTP or HTTPS readyUrl.";
            }

            if (service.Args?.Contains(null) == true)
            {
                yield return $"Service '{name}' has a null argument.";
            }
            else if (service.Args is not null)
            {
                foreach (var argument in service.Args)
                {
                    if (argument is null) continue;
                    string? argumentError = null;
                    try
                    {
                        Validator.ValidateArgument(argument);
                    }
                    catch (ArgumentException ex)
                    {
                        argumentError = ex.Message;
                    }
                    if (argumentError is not null)
                        yield return $"Service '{name}': {argumentError}";
                }
            }

            if (service.DependsOn is not null)
            {
                foreach (var (dependency, condition) in service.DependsOn)
                {
                    if (!services.ContainsKey(dependency))
                    {
                        yield return $"Service '{name}' depends on unknown service '{dependency}'.";
                    }
                    else if (!string.IsNullOrWhiteSpace(condition)
                        && !condition.Equals("healthy", StringComparison.OrdinalIgnoreCase)
                        && !condition.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase)
                        && !condition.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
                    {
                        yield return $"Service '{name}' dependency '{dependency}' has unsupported condition '{condition}'.";
                    }
                }

            }

            if (service.StopSignal is not null
                && service.StopSignal.Trim().ToUpperInvariant() is not ("SIGINT" or "SIGTERM" or "SIGHUP"))
            {
                yield return $"Service '{name}' has unsupported stopSignal '{service.StopSignal}'.";
            }

            if (service.StopTimeout is < 0)
            {
                yield return $"Service '{name}' stopTimeout cannot be negative.";
            }

            if (service.RestartInitialDelayMs is < 0 || service.RestartMaxDelayMs is < 0)
            {
                yield return $"Service '{name}' restart delays cannot be negative.";
            }

            if (service.RestartJitterRatio is < 0 or > 1)
            {
                yield return $"Service '{name}' restartJitterRatio must be between 0 and 1.";
            }

            if (service.CpuThresholdPercent is < 0 or > 100)
            {
                yield return $"Service '{name}' cpuThresholdPercent must be between 0 and 100.";
            }
            if (service.ThresholdWindowSeconds is < 1)
            {
                yield return $"Service '{name}' thresholdWindowSeconds must be at least 1.";
            }
            if (service.ThresholdMinSamples is < 1)
            {
                yield return $"Service '{name}' thresholdMinSamples must be at least 1.";
            }
            if (service.MemoryThresholdBytes is < 0)
            {
                yield return $"Service '{name}' memoryThresholdBytes cannot be negative.";
            }

            if (service.Env?.Values.Any(v => v is null) == true)
            {
                yield return $"Service '{name}' has a null environment variable value.";
            }

            if (string.IsNullOrWhiteSpace(service.WorkingDirectory))
            {
                yield return $"Service '{name}' needs a workingDirectory.";
            }
            else
            {
                var fullRoot = Path.GetFullPath(configDirectory);
                var targetPath = Path.GetFullPath(Path.Combine(configDirectory, service.WorkingDirectory));
                var relative = Path.GetRelativePath(fullRoot, targetPath);
                if (Path.IsPathRooted(relative)
                    || relative.Equals("..", StringComparison.Ordinal)
                    || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    || relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    yield return $"Service '{name}' has an unsafe workingDirectory outside the configuration root.";
                }
                else if (!Directory.Exists(targetPath))
                {
                    yield return $"Service '{name}' cannot find folder '{service.WorkingDirectory}'.";
                }
                else
                {
                    if (service.PreStart is not null && !File.Exists(Path.Combine(targetPath, service.PreStart)))
                    {
                        yield return $"Service '{name}' cannot find PreStart file '{service.PreStart}'.";
                    }

                    if (service.PostStop is not null && !File.Exists(Path.Combine(targetPath, service.PostStop)))
                    {
                        yield return $"Service '{name}' cannot find PostStop file '{service.PostStop}'.";
                    }
                }
            }

        }
    }

    private static IReadOnlyList<string>? FindDependencyCycle(
        IReadOnlyDictionary<string, ServiceConfig?> services)
    {
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        foreach (var name in services.Keys)
        {
            var found = Visit(name);
            if (found is not null) return found;
        }
        return null;

        IReadOnlyList<string>? Visit(string name)
        {
            if (state.TryGetValue(name, out var value))
            {
                if (value != 1) return null;
                var items = stack.ToArray();
                var cycleStart = Array.FindIndex(items, item =>
                    string.Equals(item, name, StringComparison.Ordinal));
                if (cycleStart < 0) return [name, name];
                var found = items.Take(cycleStart + 1).Reverse().ToArray();
                return found.Concat([name]).ToArray();
            }

            state[name] = 1;
            stack.Push(name);
            if (services.TryGetValue(name, out var service) && service?.DependsOn is not null)
            {
                foreach (var dependency in service.DependsOn.Keys)
                {
                    if (services.ContainsKey(dependency))
                    {
                        var found = Visit(dependency);
                        if (found is not null) return found;
                    }
                }
            }
            stack.Pop();
            state[name] = 2;
            return null;
        }
    }
}