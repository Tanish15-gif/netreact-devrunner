using System.ComponentModel;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Commands.Secret;

public class SetSecretCommand : AsyncCommand<SecretSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, SecretSettings settings, CancellationToken cancellationToken)
    {
        var userRole = Environment.GetEnvironmentVariable("NETREACT_USER_ROLE");
        if (userRole != "admin")
        {
            AnsiConsole.MarkupLine("[red]Error: Only users with 'admin' role can manage secrets.[/]");
            return 1;
        }

        if (settings.Value == null)
        {
            AnsiConsole.MarkupLine("[red]Error: Value is required for set command.[/]");
            return 1;
        }

        try
        {
            // For now, hardcode directory. We may need to make this configurable in the future.
            var store = new SecretStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NetReact"));
            store.SetSecret(settings.Key, settings.Value);
            AnsiConsole.MarkupLine($"[green]Secret '{settings.Key}' saved successfully.[/]");
            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Error saving secret: {ex.Message}[/]");
            return 1;
        }
    }
}
