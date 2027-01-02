using NetReact.DevRunner.Cli.Commands;
using Spectre.Console.Cli;
using NetReact.DevRunner.Cli;

if (args is [NetReact.DevRunner.Infrastructure.ServiceProcessGroup.HelperArgument, .. var childArgs])
    return NetReact.DevRunner.Infrastructure.ServiceProcessGroup.RunHelper(childArgs);

if (args.Length >= 3 && args[0] == "start" && args[^2] == "--" && args[^1] == "watch")
{
    args = [.. args[..^2], "--watch"];
}

if (NetReactHelp.TryGetHelp(args, out var help))
{
    Console.WriteLine(help);
    return 0;
}

if (args is ["--info"])
{
    Console.WriteLine(NetReactHelp.Info(Directory.GetCurrentDirectory()));
    return 0;
}

var app = new CommandApp();

app.Configure(config =>
{
    config.SetApplicationName("netreact");
    config.SetApplicationVersion(NetReactHelp.Version);
    config.AddCommand<InitCommand>("init")
        .WithDescription(NetReactHelp.InitDescription);
    config.AddCommand<DoctorCommand>("doctor")
        .WithDescription("Check service programs, SDK, and npm scripts.");
    config.AddCommand<ValidateCommand>("validate")
        .WithDescription(NetReactHelp.ValidateDescription);
    config.AddCommand<PolicyCommand>("policy")
        .WithDescription("List or manage local destructive-action policies.");
    config.AddCommand<StartCommand>("start")
        .WithDescription(NetReactHelp.StartDescription);
    config.AddBranch("secret", branch =>
    {
        branch.SetDescription("Manage secrets");
        branch.AddCommand<NetReact.DevRunner.Cli.Commands.Secret.SetSecretCommand>("set").WithDescription("Set a secret");
        branch.AddCommand<NetReact.DevRunner.Cli.Commands.Secret.GetSecretCommand>("get").WithDescription("Get a secret");
    });
});

return await app.RunAsync(args);
