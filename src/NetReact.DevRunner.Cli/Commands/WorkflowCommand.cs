using System.ComponentModel;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Commands;

public sealed class WorkflowCommand : AsyncCommand<WorkflowCommand.Settings>
{
    public sealed class Settings : ConfigSettings
    {
        [CommandArgument(0, "<NAME>")]
        [Description("Name of the configured workflow.")]
        public string Name { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var path = Path.GetFullPath(settings.Config);
        var directory = Path.GetDirectoryName(path)!;
        try
        {
            var config = YamlConfigFile.Read(path, settings.Env);
            var errors = YamlConfigFile.GetErrors(config, directory).ToArray();
            if (errors.Length != 0)
            {
                foreach (var error in errors) AnsiConsole.MarkupLine($"[red]{error.EscapeMarkup()}[/]");
                return 1;
            }
            if (config?.Workflows?.TryGetValue(settings.Name, out var workflow) != true || workflow is null)
            {
                AnsiConsole.MarkupLine($"[red]Unknown workflow '{settings.Name.EscapeMarkup()}'.[/]");
                return 1;
            }

            return await WorkflowRunner.RunAsync(
                workflow, directory,
                message => AnsiConsole.MarkupLine(message.EscapeMarkup()),
                cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            AnsiConsole.MarkupLine($"[red]Workflow failed: {exception.Message.EscapeMarkup()}[/]");
            return 1;
        }
    }
}
