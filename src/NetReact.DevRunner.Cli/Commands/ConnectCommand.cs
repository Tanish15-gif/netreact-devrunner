using System.ComponentModel;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Commands;

public sealed class ConnectCommand : AsyncCommand<ConnectCommand.Settings>
{
    public sealed class Settings : ConfigSettings
    {
        [CommandOption("--command <COMMAND>")]
        [Description("Send one command instead of opening the interactive prompt.")]
        public string? Command { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var configPath = Path.GetFullPath(settings.Config);
        var directory = Path.GetDirectoryName(configPath)!;
        try
        {
            if (settings.Command is not null)
            {
                var response = await LocalControlServer.SendAsync(directory, settings.Command, cancellationToken);
                AnsiConsole.MarkupLine(response.EscapeMarkup());
                return 0;
            }

            AnsiConsole.MarkupLine("[green]Connected to local DevRunner. Enter status/start/stop/restart or exit.[/]");
            while (!cancellationToken.IsCancellationRequested)
            {
                Console.Write("netreact> ");
                var line = Console.ReadLine();
                if (line is null || line.Equals("exit", StringComparison.OrdinalIgnoreCase))
                    return 0;
                if (string.IsNullOrWhiteSpace(line)) continue;
                var response = await LocalControlServer.SendAsync(directory, line, cancellationToken);
                AnsiConsole.MarkupLine(response.EscapeMarkup());
            }
            return 0;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            AnsiConsole.MarkupLine($"[red]Could not connect to DevRunner: {exception.Message.EscapeMarkup()}[/]");
            return 1;
        }
    }
}
