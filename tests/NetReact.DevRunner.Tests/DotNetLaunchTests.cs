using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class DotNetLaunchTests
{
    [Theory]
    [InlineData("dotnet", "", false, "run", false)]
    [InlineData("dotnet", "run", false, "run", false)]
    [InlineData("dotnet", "watch|run", false, "run", false)]
    [InlineData("dotnet", "watch|--non-interactive|run", false, "run", false)]
    [InlineData("dotnet", "", true, "watch|--non-interactive|run", true)]
    [InlineData("dotnet", "run", true, "watch|--non-interactive|run", true)]
    [InlineData("dotnet", "watch|run", true, "watch|--non-interactive|run", true)]
    [InlineData("dotnet", "watch|--non-interactive|run", true, "watch|--non-interactive|run", true)]
    [InlineData("C:\\Program Files\\dotnet\\dotnet.exe", "run", true, "watch|--non-interactive|run", true)]
    [InlineData("npm", "run|dev", true, "run|dev", false)]
    [InlineData("dotnet", "MyApp.dll|--urls|http://localhost:5000", true, "MyApp.dll|--urls|http://localhost:5000", false)]
    [InlineData("dotnet", "watch|build", true, "watch|--non-interactive|build", true)]
    public void GetArguments_PicksTheRequestedMode(
        string command, string arguments, bool watch, string expected, bool watching)
    {
        var service = new ServiceConfig
        {
            Command = command,
            Args = arguments.Length == 0 ? null : [.. arguments.Split('|')]
        };

        Assert.Equal(expected.Split('|'), DotNetLaunch.GetArguments(service, watch));
        Assert.Equal(watching, DotNetLaunch.IsWatching(service, watch));
    }

    [Fact]
    public void GetArguments_PreservesRunAndApplicationArguments()
    {
        var service = new ServiceConfig
        {
            Command = "dotnet",
            Args = ["watch", "run", "--project", "Example Api.csproj", "--", "--non-interactive"]
        };

        string[] run = ["run", "--project", "Example Api.csproj", "--", "--non-interactive"];
        string[] watch = ["watch", "--non-interactive", .. run];
        Assert.Equal(run, DotNetLaunch.GetArguments(service, watchRequested: false));
        Assert.Equal(watch, DotNetLaunch.GetArguments(service, watchRequested: true));
    }

    [Fact]
    public void GetArguments_RequiresOptInForCustomWatchCommands()
    {
        var service = new ServiceConfig { Command = "dotnet", Args = ["watch", "build"] };

        var error = Assert.Throws<ArgumentException>(() => DotNetLaunch.GetArguments(service, watchRequested: false));
        Assert.Contains("netreact start --watch", error.Message);
    }
}
