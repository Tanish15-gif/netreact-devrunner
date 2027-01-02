using System.Reflection;
using System.Runtime.Loader;
using NetReact.DevRunner.Core;

namespace NetReact.DevRunner.Cli.Plugins;

public static class PluginLoader
{
    public static IReadOnlyList<INetReactPlugin> Load(DevRunnerConfig config, string configDirectory)
    {
        ArgumentNullException.ThrowIfNull(config);
        var plugins = new List<INetReactPlugin>();
        foreach (var configuredPath in config.Plugins ?? [])
        {
            if (string.IsNullOrWhiteSpace(configuredPath))
                throw new InvalidDataException("Plugin path cannot be empty.");
            if (!string.Equals(Path.GetExtension(configuredPath), ".dll", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Plugin '{configuredPath}' must be a DLL.");

            var root = Path.GetFullPath(configDirectory);
            var path = Path.GetFullPath(Path.Combine(root, configuredPath));
            var relative = Path.GetRelativePath(root, path);
            if (Path.IsPathRooted(relative)
                || relative == ".."
                || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
                throw new InvalidDataException($"Plugin '{configuredPath}' must be inside the configuration directory.");
            if (!File.Exists(path)) throw new FileNotFoundException($"Plugin assembly was not found: {configuredPath}", path);

            var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            var pluginTypes = assembly.GetTypes()
                .Where(type => !type.IsAbstract && !type.IsInterface
                    && typeof(INetReactPlugin).IsAssignableFrom(type))
                .ToArray();
            if (pluginTypes.Length == 0)
                throw new InvalidDataException($"Plugin assembly '{configuredPath}' contains no INetReactPlugin implementation.");
            foreach (var type in pluginTypes)
            {
                if (Activator.CreateInstance(type) is not INetReactPlugin plugin)
                    throw new InvalidDataException($"Plugin type '{type.FullName}' needs a public parameterless constructor.");
                plugins.Add(plugin);
            }
        }
        return plugins;
    }
}
