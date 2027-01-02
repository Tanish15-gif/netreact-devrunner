using System.ComponentModel;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Commands.Secret;

public class SecretSettings : CommandSettings
{
    [CommandArgument(0, "<key>")]
    [Description("The secret key")]
    public string Key { get; init; } = default!;

    [CommandArgument(1, "[value]")]
    [Description("The secret value (only for set)")]
    public string? Value { get; init; }
}
