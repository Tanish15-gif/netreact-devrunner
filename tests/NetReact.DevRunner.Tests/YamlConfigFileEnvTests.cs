using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class YamlConfigFileEnvTests : IDisposable
{
    private readonly DirectoryInfo _workspace = Directory.CreateTempSubdirectory("netreact-env-tests-");

    [Fact]
    public void Read_WithEnv_LoadsBaseAndOverlay()
    {
        var configPath = WriteConfig("devrunner.yaml", """
            version: 1
            services:
              api:
                workingDirectory: .
                command: dotnet
                env:
                  PORT: "5000"
            """);

        WriteConfig("devrunner.prod.yaml", """
            services:
              api:
                env:
                  PORT: "8080"
            """);

        var config = YamlConfigFile.Read(configPath, "prod");

        Assert.NotNull(config.Services);
        var api = config.Services["api"]!;
        Assert.Equal("8080", api.Env!["PORT"]);
    }

    [Fact]
    public void Read_WithEnv_MissingOverlay_ThrowsFileNotFound()
    {
        var configPath = WriteConfig("devrunner.yaml", "version: 1\nservices: {api: {command: dotnet, workingDirectory: .}}");

        var exception = Assert.Throws<FileNotFoundException>(() => YamlConfigFile.Read(configPath, "missing"));
        Assert.Contains("devrunner.missing.yaml", exception.Message);
    }

    [Theory]
    [InlineData("../unsafe")]
    [InlineData("..\\unsafe")]
    [InlineData("/abs/path")]
    [InlineData("C:\\abs\\path")]
    public void Read_WithUnsafeEnv_ThrowsArgumentException(string unsafeEnv)
    {
        var configPath = WriteConfig("devrunner.yaml", "version: 1\nservices: {api: {command: dotnet, workingDirectory: .}}");

        Assert.Throws<ArgumentException>(() => YamlConfigFile.Read(configPath, unsafeEnv));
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
