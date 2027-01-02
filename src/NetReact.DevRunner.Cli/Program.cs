using NetReact.DevRunner.Cli.Commands;
using Spectre.Console.Cli;
using NetReact.DevRunner.Cli;
using NetReact.DevRunner.Cli.Plugins;
using NetReact.DevRunner.Infrastructure;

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

var enablePlugins = args.Contains("--enable-plugins", StringComparer.Ordinal);
if (enablePlugins)
    args = args.Where(argument => argument != "--enable-plugins").ToArray();

IReadOnlyList<INetReactPlugin> loadedPlugins = [];
if (enablePlugins)
{
    try
    {
        var configPath = GetOption(args, "--config") ?? "devrunner.yaml";
        var environment = GetOption(args, "--env");
        var fullConfigPath = Path.GetFullPath(configPath);
        var config = YamlConfigFile.Read(fullConfigPath, environment)
            ?? throw new InvalidDataException("Configuration is empty.");
        loadedPlugins = PluginLoader.Load(config, Path.GetDirectoryName(fullConfigPath)!);
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
        or InvalidDataException or ArgumentException or System.Reflection.ReflectionTypeLoadException)
    {
        Console.Error.WriteLine($"Could not load opt-in plugins: {exception.Message}");
        return 1;
    }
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
    config.AddCommand<ProxyCommand>("proxy")
        .WithDescription("Start the configured path-prefix reverse proxy.");
    config.AddCommand<CertCommand>("cert")
        .WithDescription("Create and trust a localhost HTTPS development certificate.");
    config.AddCommand<ConnectCommand>("connect")
        .WithDescription("Connect to a running local DevRunner instance.");
    config.AddBranch("plugin", branch =>
    {
        branch.SetDescription("Inspect configured CLI plugins.");
        branch.AddCommand<PluginListCommand>("list").WithDescription("List plugin assemblies from the configuration.");
    });
    config.AddBranch("state", branch =>
    {
        branch.SetDescription("Save or restore configuration and environment selection.");
        branch.AddCommand<StateSaveCommand>("save").WithDescription("Save the current configuration selection.");
        branch.AddCommand<StateRestoreCommand>("restore").WithDescription("Restart services from the saved selection.");
    });
    config.AddBranch("run", branch =>
    {
        branch.SetDescription("Run configured workflows.");
        branch.AddCommand<WorkflowCommand>("workflow").WithDescription("Run a named workflow.");
    });
    config.AddBranch("secret", branch =>
    {
        branch.SetDescription("Manage secrets");
        branch.AddCommand<NetReact.DevRunner.Cli.Commands.Secret.SetSecretCommand>("set").WithDescription("Set a secret");
        branch.AddCommand<NetReact.DevRunner.Cli.Commands.Secret.GetSecretCommand>("get").WithDescription("Get a secret");
    });
    foreach (var plugin in loadedPlugins)
        plugin.Configure(config);
});

return await app.RunAsync(args);

static string? GetOption(string[] arguments, string option)
{
    for (var index = 0; index < arguments.Length; index++)
    {
        if (arguments[index] == option)
            return index + 1 < arguments.Length ? arguments[index + 1] : null;
        if (arguments[index].StartsWith(option + "=", StringComparison.Ordinal))
            return arguments[index][(option.Length + 1)..];
    }
    return null;
}
