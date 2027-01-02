using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class YamlConfigFileLifecycleTests : IDisposable
{
    private readonly DirectoryInfo _workspace = Directory.CreateTempSubdirectory("netreact-lifecycle-tests-");

    [Fact]
    public void Merge_WithHooks_MergesCorrectly()
    {
        var baseConfig = new DevRunnerConfig
        {
            Services = new Dictionary<string, ServiceConfig?>
            {
                ["api"] = new ServiceConfig { PreStart = "pre.sh", PostStop = "post.sh" }
            }
        };

        var overlayConfig = new DevRunnerConfig
        {
            Services = new Dictionary<string, ServiceConfig?>
            {
                ["api"] = new ServiceConfig { PreStart = "pre.prod.sh" }
            }
        };

        var merged = ConfigOverlay.Merge(baseConfig, overlayConfig);

        var api = merged.Services!["api"]!;
        Assert.Equal("pre.prod.sh", api.PreStart);
        Assert.Equal("post.sh", api.PostStop);
    }

    [Fact]
    public void GetErrors_WithMissingHookFile_ReturnsError()
    {
        var configPath = WriteConfig("devrunner.yaml", """
            version: 1
            services:
              api:
                workingDirectory: .
                command: dotnet
                preStart: missing.sh
            """);

        var errors = YamlConfigFile.GetErrors(YamlConfigFile.Read(configPath), _workspace.FullName).ToList();

        Assert.Contains(errors, e => e.Contains("cannot find PreStart file"));
    }

    [Fact]
    public void GetErrors_WithExistingHookFile_ReturnsNoErrors()
    {
        var configPath = WriteConfig("devrunner.yaml", """
            version: 1
            services:
              api:
                workingDirectory: .
                command: dotnet
                preStart: pre.sh
                postStop: post.sh
            """);
        File.WriteAllText(Path.Combine(_workspace.FullName, "pre.sh"), "");
        File.WriteAllText(Path.Combine(_workspace.FullName, "post.sh"), "");

        var errors = YamlConfigFile.GetErrors(YamlConfigFile.Read(configPath), _workspace.FullName).ToList();

        Assert.Empty(errors);
    }

    public void Dispose()
    {
        _workspace.Delete(recursive: true);
    }

    private string WriteConfig(string name, string yaml)
    {
        var configPath = Path.Combine(_workspace.FullName, name);
        File.WriteAllText(configPath, yaml);
        return configPath;
    }
}
