using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class FeatureCompletionTests : IDisposable
{
    private readonly DirectoryInfo _workspace = Directory.CreateTempSubdirectory("netreact-feature-tests-");

    [Fact]
    public void RestartBackoff_IncreasesAndCaps()
    {
        var first = RestartBackoff.Calculate(0, 100, 1000, 0);
        var third = RestartBackoff.Calculate(3, 100, 1000, 0);
        var high = RestartBackoff.Calculate(20, 100, 1000, 0);

        Assert.Equal(100, first.TotalMilliseconds);
        Assert.Equal(800, third.TotalMilliseconds);
        Assert.Equal(1000, high.TotalMilliseconds);
    }

    [Fact]
    public void LatencyHistogram_ComputesPercentiles()
    {
        var histogram = new LatencyHistogram();
        for (var value = 1; value <= 100; value++) histogram.Add(value);

        var percentiles = histogram.GetPercentiles();

        Assert.Equal(95, percentiles.P95, 1);
        Assert.Equal(99, percentiles.P99, 1);
    }

    [Fact]
    public void LocalPolicyStore_PersistsRules()
    {
        var path = Path.Combine(_workspace.FullName, "policy.json");
        var policy = new LocalPolicyStore(path);

        policy.Grant("operator", "restart");

        var reloaded = new LocalPolicyStore(path);
        Assert.True(reloaded.IsAllowed("operator", "restart"));

        reloaded.Deny("operator", "restart");
        Assert.False(reloaded.IsAllowed("operator", "restart"));
    }

    [Fact]
    public void SecretStore_RoundTripsSecret()
    {
        var store = new SecretStore(_workspace.FullName);

        store.SetSecret("database_password", "s3cr3t-value");

        Assert.Equal("s3cr3t-value", store.GetSecret("database_password"));
    }

    [Theory]
    [InlineData("Authorization: Bearer abc123")]
    [InlineData("password=test-password")]
    [InlineData("mongodb://user:pass@host/db")]
    public void SecretRedactor_MasksKnownPatterns(string input)
    {
        var redactor = new SecretRedactor();

        Assert.Contains("***REDACTED***", redactor.Redact(input));
    }

    [Fact]
    public void ValidateArgument_RejectsTraversalAndShellSyntax()
    {
        Assert.Throws<ArgumentException>(() => Validator.ValidateArgument("../outside"));
        Assert.Throws<ArgumentException>(() => Validator.ValidateArgument("hello | rm"));
    }

    [Fact]
    public void YamlValidation_DetectsDependencyCyclesAndNegativeMemory()
    {
        var configPath = Path.Combine(_workspace.FullName, "devrunner.yaml");
        Directory.CreateDirectory(Path.Combine(_workspace.FullName, "api"));
        File.WriteAllText(configPath, """
            version: 1
            services:
              api:
                workingDirectory: ./api
                command: dotnet
                dependsOn:
                  db: healthy
                memoryThresholdBytes: -1
              db:
                workingDirectory: ./api
                command: dotnet
                dependsOn:
                  api: healthy
            """);

        var config = YamlConfigFile.Read(configPath);
        var errors = YamlConfigFile.GetErrors(config, _workspace.FullName).ToArray();

        Assert.Contains(errors, error => error.Contains("Dependency cycle detected"));
        Assert.Contains(errors, error => error.Contains("memoryThresholdBytes cannot be negative"));
    }

    [Fact]
    public void SecretStore_ConcurrentWritesKeepExistingSecretsReadable()
    {
        var store = new SecretStore(_workspace.FullName);
        store.SetSecret("first", "first-value");

        Parallel.For(0, 8, index => store.SetSecret($"parallel-{index}", $"value-{index}"));

        Assert.Equal("first-value", store.GetSecret("first"));
    }

    public void Dispose()
    {
        _workspace.Delete(recursive: true);
    }
}
