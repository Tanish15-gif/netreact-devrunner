using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Commands;

internal sealed record SavedSession(string ConfigPath, string? Environment);

public sealed class StateSaveCommand : AsyncCommand<StateSaveCommand.Settings>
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
            var path = Path.GetFullPath(settings.Config);
            _ = YamlConfigFile.Read(path, settings.Env)
                ?? throw new InvalidDataException("Configuration is empty.");
            var statePath = GetStatePath();
            Directory.CreateDirectory(Path.GetDirectoryName(statePath)!);
            var json = JsonSerializer.Serialize(new SavedSession(path, settings.Env));
            File.WriteAllText(statePath, json);
            AnsiConsole.MarkupLine("[green]Saved configuration and environment selection. Services and secrets are not persisted.[/]");
            return Task.FromResult(0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Could not save state: {exception.Message.EscapeMarkup()}[/]");
            return Task.FromResult(1);
        }
    }

    internal static string GetStatePath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NetReact",
        "state.json");
}

public sealed class StateRestoreCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        try
        {
            var statePath = StateSaveCommand.GetStatePath();
            if (!File.Exists(statePath))
            {
                AnsiConsole.MarkupLine("[red]No saved state exists. Run 'netreact state save' first.[/]");
                return 1;
            }
            var saved = JsonSerializer.Deserialize<SavedSession>(await File.ReadAllTextAsync(statePath, cancellationToken))
                ?? throw new InvalidDataException("Saved state is empty.");
            if (string.IsNullOrWhiteSpace(saved.ConfigPath) || !File.Exists(saved.ConfigPath))
                throw new InvalidDataException("The saved configuration file no longer exists.");
            _ = YamlConfigFile.Read(saved.ConfigPath, saved.Environment)
                ?? throw new InvalidDataException("Saved configuration is empty.");

            var executable = Environment.ProcessPath
                ?? throw new InvalidOperationException("Could not determine the current executable.");
            var processStart = new ProcessStartInfo(executable) { UseShellExecute = false };
            if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                processStart.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly()!.Location);
            processStart.ArgumentList.Add("start");
            processStart.ArgumentList.Add("--config");
            processStart.ArgumentList.Add(saved.ConfigPath);
            if (!string.IsNullOrWhiteSpace(saved.Environment))
            {
                processStart.ArgumentList.Add("--env");
                processStart.ArgumentList.Add(saved.Environment);
            }
            using var process = Process.Start(processStart)
                ?? throw new InvalidOperationException("Could not restart the saved session.");
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or InvalidOperationException
            or System.ComponentModel.Win32Exception or OperationCanceledException
            or System.Text.Json.JsonException)
        {
            AnsiConsole.MarkupLine($"[red]Could not restore state: {exception.Message.EscapeMarkup()}[/]");
            return 1;
        }
    }
}
