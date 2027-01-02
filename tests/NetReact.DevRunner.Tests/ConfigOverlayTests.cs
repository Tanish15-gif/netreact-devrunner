using NetReact.DevRunner.Core;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class ConfigOverlayTests
{
    [Fact]
    public void Merge_HappyPath_OverridesServiceAndEnv()
    {
        var baseConfig = new DevRunnerConfig
        {
            Version = 1,
            Services = new Dictionary<string, ServiceConfig?>
            {
                ["api"] = new ServiceConfig
                {
                    WorkingDirectory = "api",
                    ReadyUrl = "http://localhost:5000/health",
                    Command = "dotnet",
                    Args = ["run"],
                    Env = new Dictionary<string, string?> { ["PORT"] = "5000", ["MODE"] = "Development" }
                }
            }
        };

        var overlayConfig = new DevRunnerConfig
        {
            Version = 2,
            Services = new Dictionary<string, ServiceConfig?>
            {
                ["api"] = new ServiceConfig
                {
                    ReadyUrl = "http://localhost:5001/health",
                    Env = new Dictionary<string, string?> { ["PORT"] = "5001", ["OVERLAY"] = "true" }
                }
            }
        };

        var merged = ConfigOverlay.Merge(baseConfig, overlayConfig);

        Assert.Equal(2, merged.Version);
        Assert.NotNull(merged.Services);
        Assert.True(merged.Services.ContainsKey("api"));
        var api = merged.Services["api"]!;
        Assert.Equal("api", api.WorkingDirectory);
        Assert.Equal("http://localhost:5001/health", api.ReadyUrl);
        Assert.Equal("dotnet", api.Command);
        Assert.NotNull(api.Args);
        Assert.Single(api.Args);
        Assert.NotNull(api.Env);
        Assert.Equal("5001", api.Env["PORT"]);
        Assert.Equal("Development", api.Env["MODE"]);
        Assert.Equal("true", api.Env["OVERLAY"]);
    }

    [Fact]
    public void Merge_NullOverlay_ReturnsBaseConfigUnchanged()
    {
        var baseConfig = new DevRunnerConfig
        {
            Version = 1,
            Services = new Dictionary<string, ServiceConfig?>()
        };

        var merged = ConfigOverlay.Merge(baseConfig, null);
        Assert.Same(baseConfig, merged);
    }

    [Fact]
    public void Merge_NullBase_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ConfigOverlay.Merge(null!, new DevRunnerConfig()));
    }

    [Fact]
    public void Merge_NewServiceInOverlay_AddsService()
    {
        var baseConfig = new DevRunnerConfig
        {
            Version = 1,
            Services = new Dictionary<string, ServiceConfig?>()
        };

        var overlayConfig = new DevRunnerConfig
        {
            Services = new Dictionary<string, ServiceConfig?>
            {
                ["web"] = new ServiceConfig { Command = "npm", Args = ["start"] }
            }
        };

        var merged = ConfigOverlay.Merge(baseConfig, overlayConfig);
        Assert.NotNull(merged.Services);
        Assert.True(merged.Services.ContainsKey("web"));
        Assert.Equal("npm", merged.Services["web"]!.Command);
    }

    [Fact]
    public void Merge_RaceConditions_ConcurrentMerging()
    {
        var baseConfig = new DevRunnerConfig
        {
            Version = 1,
            Services = new Dictionary<string, ServiceConfig?>
            {
                ["svc"] = new ServiceConfig { Command = "base" }
            }
        };

        var overlay = new DevRunnerConfig
        {
            Services = new Dictionary<string, ServiceConfig?>
            {
                ["svc"] = new ServiceConfig { Command = "overlay" }
            }
        };

        Parallel.For(0, 100, _ =>
        {
            var result = ConfigOverlay.Merge(baseConfig, overlay);
            Assert.Equal("overlay", result.Services!["svc"]!.Command);
        });
    }
}
