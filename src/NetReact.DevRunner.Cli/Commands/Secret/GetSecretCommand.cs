using System.ComponentModel;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Commands.Secret;

public class GetSecretCommand : AsyncCommand<SecretSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, SecretSettings settings, CancellationToken cancellationToken)
    {
        var userRole = Environment.GetEnvironmentVariable("NETREACT_USER_ROLE");
        if (userRole != "admin")
        {
            AnsiConsole.MarkupLine("[red]Error: Only users with 'admin' role can manage secrets.[/]");
            return 1;
        }

        try
        {
            var store = new SecretStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NetReact"));
            var value = store.GetSecret(settings.Key);

            if (value == null)
            {
                AnsiConsole.MarkupLine($"[yellow]Secret '{settings.Key}' not found.[/]");
                return 1;
            }

            Console.WriteLine(value);
            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Error retrieving secret: {ex.Message}[/]");
            return 1;
        }
    }
}
