using System.ComponentModel;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Commands;

public sealed class PolicyCommand : Command<PolicyCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "[ACTION]")]
        [Description("list, grant, deny, or check")]
        [DefaultValue("list")]
        public string Action { get; init; } = "list";

        [CommandArgument(1, "[ROLE]")]
        public string? Role { get; init; }

        [CommandArgument(2, "[PERMISSION]")]
        [Description("start, stop, restart, wipe, or policy")]
        public string? Permission { get; init; }
    }

    public override int Execute(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var store = new LocalPolicyStore();
        switch (settings.Action.ToLowerInvariant())
        {
            case "list":
                foreach (var (role, actions) in store.Rules)
                    AnsiConsole.MarkupLine($"[bold]{role.EscapeMarkup()}[/]: {string.Join(", ", actions)}");
                return 0;
            case "grant" or "deny" or "check":
                if (string.IsNullOrWhiteSpace(settings.Role) || string.IsNullOrWhiteSpace(settings.Permission))
                {
                    AnsiConsole.MarkupLine("[red]Usage: netreact policy grant|deny|check <role> <action>[/]");
                    return 1;
                }
                try
                {
                    if (settings.Action.Equals("grant", StringComparison.OrdinalIgnoreCase))
                    {
                        store.Grant(settings.Role, settings.Permission);
                        AnsiConsole.MarkupLine($"[green]Granted '{settings.Permission}' to '{settings.Role}'.[/]");
                    }
                    else if (settings.Action.Equals("deny", StringComparison.OrdinalIgnoreCase))
                    {
                        store.Deny(settings.Role, settings.Permission);
                        AnsiConsole.MarkupLine($"[green]Denied '{settings.Permission}' for '{settings.Role}'.[/]");
                    }
                    else
                    {
                        Console.WriteLine(store.IsAllowed(settings.Role, settings.Permission).ToString().ToLowerInvariant());
                    }
                    return 0;
                }
                catch (ArgumentException exception)
                {
                    AnsiConsole.MarkupLine($"[red]{exception.Message.EscapeMarkup()}[/]");
                    return 1;
                }
            default:
                AnsiConsole.MarkupLine("[red]Action must be list, grant, deny, or check.[/]");
                return 1;
        }
    }
}
