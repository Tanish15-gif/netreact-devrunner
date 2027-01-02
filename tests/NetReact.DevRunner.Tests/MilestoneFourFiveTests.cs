using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using NetReact.DevRunner.Cli.Commands;
using NetReact.DevRunner.Cli.Plugins;
using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;

namespace NetReact.DevRunner.Tests;

public sealed class MilestoneFourFiveTests : IDisposable
{
    private readonly DirectoryInfo _workspace = Directory.CreateTempSubdirectory("netreact-m4m5-");

    [Fact]
    public void PortAllocator_UsesPreferredPortAndValidatesInput()
    {
        var preferredPort = GetUnusedPort();

        Assert.Equal(preferredPort, PortAllocator.Allocate(preferredPort));
        Assert.Throws<ArgumentOutOfRangeException>(() => PortAllocator.Allocate(0));
    }

    [Fact]
    public void PortAllocator_FallsBackWhenOccupiedAndExcludesReservedPorts()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var occupiedPort = ((IPEndPoint)listener.LocalEndpoint).Port;

        var allocated = PortAllocator.Allocate(occupiedPort, [occupiedPort, 43210]);

        Assert.NotEqual(occupiedPort, allocated);
        Assert.NotEqual(43210, allocated);
    }

    [Fact]
    public void PortReferences_ResolveKnownValuesAndRejectMissingBindings()
    {
        var ports = new Dictionary<string, Dictionary<string, int>>
        {
            ["backend"] = new() { ["APP_PORT"] = 5080 }
        };

        Assert.Equal("http://localhost:5080", PortAllocator.ResolveReferences(
            "http://localhost:${backend.APP_PORT}", ports));
        Assert.Throws<InvalidOperationException>(() =>
            PortAllocator.ResolveReferences("${backend.MISSING}", ports));
    }

    [Fact]
    public void ProxyRouteResolution_PrefersLongestPrefixAndRejectsNonMatchingPath()
    {
        KeyValuePair<string, ProxyRouteConfig?>[] routes =
        [
            new("/", new ProxyRouteConfig { Service = "frontend" }),
            new("/api", new ProxyRouteConfig { Service = "api" }),
            new("/api/v2", new ProxyRouteConfig { Service = "v2" })
        ];

        var match = ProxyCommand.ResolveRoute(routes, new PathString("/api/v2/users"));
        var root = ProxyCommand.ResolveRoute(routes, new PathString("/other"));

        Assert.Equal("v2", match?.Value?.Service);
        Assert.Equal("/", root?.Key);
        Assert.Null(ProxyCommand.ResolveRoute([], new PathString("/no-route")));
    }

    [Fact]
    public async Task LocalControlServer_ReportsStatusQueuesValidCommandsAndRejectsUnknownOnes()
    {
        var requests = Channel.CreateUnbounded<ServiceRequest>();
        using var cancellation = new CancellationTokenSource();
        var server = LocalControlServer.RunAsync(
            _workspace.FullName,
            requests.Writer,
            () => "Running services: api",
            cancellation.Token);

        Assert.Equal("Running services: api",
            await LocalControlServer.SendAsync(_workspace.FullName, "status", CancellationToken.None));
        Assert.StartsWith("Use status", await LocalControlServer.SendAsync(
            _workspace.FullName, "wipe", CancellationToken.None));
        Assert.Equal("Request queued.",
            await LocalControlServer.SendAsync(_workspace.FullName, "restart api", CancellationToken.None));
        var queued = await requests.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(ServiceAction.Restart, queued.Action);
        Assert.Equal("api", queued.Service);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            LocalControlServer.SendAsync(_workspace.FullName, "", CancellationToken.None));

        cancellation.Cancel();
        await server;
    }

    [Fact]
    public async Task WorkflowRunner_ExecutesTasksAndReturnsCommandFailure()
    {
        var workflow = new WorkflowConfig
        {
            Tasks = new Dictionary<string, WorkflowTaskConfig?>
            {
                ["version"] = new() { Command = "dotnet", Args = ["--version"] }
            }
        };
        var output = new List<string>();

        var success = await WorkflowRunner.RunAsync(
            workflow, _workspace.FullName, output.Add, CancellationToken.None);
        var failure = await WorkflowRunner.RunAsync(
            new WorkflowConfig
            {
                Tasks = new Dictionary<string, WorkflowTaskConfig?>
                {
                    ["bad"] = new() { Command = "dotnet", Args = ["--definitely-not-a-valid-option"] }
                }
            },
            _workspace.FullName, output.Add, CancellationToken.None);

        Assert.Equal(0, success);
        Assert.NotEmpty(output);
        Assert.NotEqual(0, failure);
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            WorkflowRunner.RunAsync(null!, _workspace.FullName, output.Add, CancellationToken.None));
    }

    [Fact]
    public void ConfigValidation_RejectsCyclicWorkflowsAndInvalidSchedules()
    {
        Directory.CreateDirectory(Path.Combine(_workspace.FullName, "service"));
        var configPath = Path.Combine(_workspace.FullName, "devrunner.yaml");
        File.WriteAllText(configPath, """
            version: 1
            services:
              api:
                workingDirectory: ./service
                command: dotnet
                portBindings: {API_PORT: 5080}
                env: {API_URL: "${api.MISSING}"}
            workflows:
              build:
                tasks:
                  build:
                    command: dotnet
                    dependsOn: [test]
                  test:
                    command: dotnet
                    dependsOn: [build]
            schedule:
              invalid:
                cron: not-a-cron
                command: dotnet
            proxy:
              listenUrl: http://127.0.0.1:8080
              routes:
                /api:
                  service: api
                  packetLossPercent: 101
            """);

        var errors = YamlConfigFile.GetErrors(
            YamlConfigFile.Read(configPath), _workspace.FullName).ToArray();

        Assert.Contains(errors, error => error.Contains("dependency cycle"));
        Assert.Contains(errors, error => error.Contains("invalid cron expression"));
        Assert.Contains(errors, error => error.Contains("unknown dynamic port"));
        Assert.Contains(errors, error => error.Contains("packetLossPercent must be between 0 and 100"));
    }

    [Fact]
    public void PluginLoader_IsEmptyByDefaultAndRejectsTraversal()
    {
        Assert.Empty(PluginLoader.Load(new DevRunnerConfig(), _workspace.FullName));
        Assert.Throws<ArgumentNullException>(() => PluginLoader.Load(null!, _workspace.FullName));
        Assert.Throws<InvalidDataException>(() => PluginLoader.Load(
            new DevRunnerConfig { Plugins = ["../outside.dll"] },
            _workspace.FullName));
    }

    public void Dispose() => _workspace.Delete(recursive: true);

    private static int GetUnusedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
