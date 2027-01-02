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

            if (service.ReadyUrl is not null && (!Uri.TryCreate(service.ReadyUrl, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("http" or "https")))
            {
                yield return $"Service '{name}' needs an absolute HTTP or HTTPS readyUrl.";
            }

            if (service.Args?.Contains(null) == true)
            {
                yield return $"Service '{name}' has a null argument.";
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
                if (!targetPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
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
}