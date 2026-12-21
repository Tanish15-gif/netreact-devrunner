using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class YamlConfigFileTests : IDisposable
{
    private readonly DirectoryInfo _workspace = Directory.CreateTempSubdirectory("netreact-tests-");

    [Fact]
    public void ReadAndValidate_AcceptsAnAspNetAndReactConfiguration()
    {
        Directory.CreateDirectory(Path.Combine(_workspace.FullName, "backend"));
        Directory.CreateDirectory(Path.Combine(_workspace.FullName, "frontend"));

        var configPath = WriteConfig("""
            version: 1
            services:
              backend:
                workingDirectory: ./backend
                command: dotnet
                args: [run, --project, "Example Api.csproj"]
              frontend:
                workingDirectory: ./frontend
                command: npm
                args: [run, dev]
            """);

        var config = YamlConfigFile.Read(configPath);

        Assert.NotNull(config);
        Assert.Equal(1, config.Version);
        Assert.NotNull(config.Services);
        Assert.Equal(2, config.Services.Count);

        var backend = config.Services["backend"];
        Assert.NotNull(backend);
        Assert.Equal("./backend", backend.WorkingDirectory);
        Assert.Equal("dotnet", backend.Command);
        Assert.Equal(new[] { "run", "--project", "Example Api.csproj" }, backend.Args);
        Assert.Empty(YamlConfigFile.GetErrors(config, _workspace.FullName));
    }

    [Theory]
    [InlineData("version: 1\nservices: {api: {command: dotnet, workingDirectory: ., readyUrl: /health}}",
        "Service 'api' needs an absolute HTTP or HTTPS readyUrl.")]
    [InlineData("version: 2\nservices: {}", "Set version to 1.")]
    [InlineData("version: 1\nservices: {}", "Define at least one service.")]
    [InlineData("version: 1\nservices: {api: {workingDirectory: .}}", "Service 'api' needs a command.")]
    [InlineData("version: 1\nservices: {api: {command: dotnet}}", "Service 'api' needs a workingDirectory.")]
    [InlineData(
        "version: 1\nservices: {api: {workingDirectory: ./missing, command: dotnet}}",
        "Service 'api' cannot find folder './missing'.")]
    [InlineData(
        "version: 1\nservices: {api: {workingDirectory: ., command: dotnet, args: [run, null]}}",
        "Service 'api' has a null argument.")]
    public void GetErrors_ReportsInvalidServiceConfiguration(string yaml, string expectedError)
    {
        var config = YamlConfigFile.Read(WriteConfig(yaml));

        Assert.Contains(expectedError, YamlConfigFile.GetErrors(config, _workspace.FullName));
    }

    [Theory]
    [InlineData("version: 1\nservices: [")]
    [InlineData("version: 1\nservices: {api: {command: dotnet}, api: {command: npm}}")]
    public void Read_RejectsMalformedYamlAndDuplicateKeys(string yaml)
    {
        var configPath = WriteConfig(yaml);

        var error = Assert.Throws<InvalidDataException>(() => YamlConfigFile.Read(configPath));

        Assert.StartsWith("Invalid YAML.", error.Message);
    }

    public void Dispose()
    {
        _workspace.Delete(recursive: true);
    }

    private string WriteConfig(string yaml)
    {
        var configPath = Path.Combine(_workspace.FullName, "devrunner.yaml");
        File.WriteAllText(configPath, yaml);
        return configPath;
    }
}
