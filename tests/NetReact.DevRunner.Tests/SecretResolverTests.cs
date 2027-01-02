using NetReact.DevRunner.Core;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class SecretResolverTests
{
    [Fact]
    public void Resolve_HappyPath_ReturnsSecretValue()
    {
        var secrets = new Dictionary<string, string> { ["DB_PASS"] = "secret123" };
        var resolver = new SecretResolver(secrets);

        var resolved = resolver.Resolve("secret:DB_PASS");
        Assert.Equal("secret123", resolved);
    }

    [Fact]
    public void Resolve_NonSecretString_ReturnsOriginal()
    {
        var resolver = new SecretResolver();
        Assert.Equal("plain-value", resolver.Resolve("plain-value"));
        Assert.Null(resolver.Resolve(null));
        Assert.Equal(string.Empty, resolver.Resolve(string.Empty));
    }

    [Fact]
    public void Resolve_MissingSecret_ReturnsNull()
    {
        var resolver = new SecretResolver();
        Assert.Null(resolver.Resolve("secret:MISSING"));
    }

    [Fact]
    public void SetSecret_NullOrWhitespaceKey_ThrowsArgumentException()
    {
        var resolver = new SecretResolver();
        Assert.Throws<ArgumentException>(() => { resolver.SetSecret("", "val"); });
        Assert.Throws<ArgumentException>(() => { resolver.SetSecret("   ", "val"); });
    }

    [Fact]
    public void SetSecret_NullValue_ThrowsArgumentNullException()
    {
        var resolver = new SecretResolver();
        Assert.Throws<ArgumentNullException>(() => { resolver.SetSecret("key", null!); });
    }

    [Fact]
    public void ResolveConfig_ReplacesEnvSecrets()
    {
        var secrets = new Dictionary<string, string> { ["API_KEY"] = "super-secret" };
        var resolver = new SecretResolver(secrets);

        var config = new DevRunnerConfig
        {
            Services = new Dictionary<string, ServiceConfig?>
            {
                ["api"] = new ServiceConfig
                {
                    Env = new Dictionary<string, string?>
                    {
                        ["KEY"] = "secret:API_KEY",
                        ["PUBLIC"] = "hello"
                    }
                }
            }
        };

        resolver.ResolveConfig(config);

        var env = config.Services["api"]!.Env!;
        Assert.Equal("super-secret", env["KEY"]);
        Assert.Equal("hello", env["PUBLIC"]);
    }

    [Fact]
    public void Resolve_RaceConditions_ConcurrentAccess()
    {
        var resolver = new SecretResolver();
        Parallel.For(0, 200, i =>
        {
            resolver.SetSecret($"key_{i}", $"val_{i}");
            var val = resolver.Resolve($"secret:key_{i}");
            Assert.Equal($"val_{i}", val);
        });
    }
}
