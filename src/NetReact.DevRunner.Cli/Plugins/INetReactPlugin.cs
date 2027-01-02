using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Plugins;

public interface INetReactPlugin
{
    void Configure(IConfigurator configurator);
}
