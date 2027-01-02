using System.ComponentModel;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Commands;

public sealed class PluginListCommand : AsyncCommand<PluginListCommand.Settings>
{
    public sealed class Settings : ConfigSettings
    {
    }

    public override Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            var config = YamlConfigFile.Read(Path.GetFullPath(settings.Config), settings.Env);
            if (config?.Plugins is not { Count: > 0 } plugins)
            {
                AnsiConsole.MarkupLine("No plugins are configured.");
                return Task.FromResult(0);
            }
            foreach (var plugin in plugins)
                AnsiConsole.MarkupLine(plugin.EscapeMarkup());
            return Task.FromResult(0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Could not read plugins: {exception.Message.EscapeMarkup()}[/]");
            return Task.FromResult(1);
        }
    }
}
