using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using NetReact.DevRunner.Cli.Commands;
using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;

namespace NetReact.DevRunner.Tests;

public class ServiceRunnerTests
{
    private static readonly string HostAssembly = typeof(StartCommand).Assembly.Location;

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task PlainModeReturnsServiceExitCode(int code)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var services = new Dictionary<string, ServiceConfig?> { ["task"] = Node($"process.exit({code})") };
        Assert.Equal(code, await ServiceRunner.RunAsync(services, Environment.CurrentDirectory, false,
            null, _ => { }, timeout.Token, HostAssembly));
    }

    [Fact]
    public async Task ServicePassesCustomEnvironmentVariables()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var config = Node("console.log('ENV_VAL=' + process.env.TEST_CUSTOM_ENV)");
        config.Env = new Dictionary<string, string?> { ["TEST_CUSTOM_ENV"] = "HelloNetReactEnv" };
        var services = new Dictionary<string, ServiceConfig?> { ["envtest"] = config };

        var outputs = new List<string>();
        var exitCode = await ServiceRunner.RunAsync(services, Environment.CurrentDirectory, false,
            null, update => {
                if (update.Kind == ServiceUpdateKind.Output)
                {
                    outputs.Add(update.Message);
                }
            }, timeout.Token, HostAssembly);

        Assert.Equal(0, exitCode);
        Assert.Contains(outputs, m => m.Contains("ENV_VAL=HelloNetReactEnv"));
    }

    [Fact]
    public async Task RestartRebindsChildPortAndKeepsPeerAlive()
    {
        var childPort = AvailablePort();
        var peer = Node("console.log('peer ' + process.pid); setInterval(() => {}, 10000)");
        var worker = $"require('http').createServer((q,r)=>r.end('ok')).listen({childPort},'127.0.0.1',()=>console.log('child '+process.pid))";
        var wrapper = Node("require('child_process').spawn(process.execPath,['-e',process.argv[1]],{stdio:'inherit'})");
        wrapper.Args!.Add(worker);
        wrapper.ReadyUrl = $"http://127.0.0.1:{childPort}/";
        var services = new Dictionary<string, ServiceConfig?> { ["web"] = wrapper, ["peer"] = peer };
        var events = Channel.CreateUnbounded<ServiceUpdate>();
        var commands = Channel.CreateUnbounded<ServiceRequest>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var session = ServiceRunner.RunAsync(services, Environment.CurrentDirectory, false, commands.Reader,
            update => events.Writer.TryWrite(update), timeout.Token, HostAssembly);
        var children = new List<int>();
        var peers = new List<int>();
        async Task WaitFor(Func<ServiceUpdate, bool> condition)
        {
            while (true)
            {
                var update = await events.Reader.ReadAsync(timeout.Token);
                if (update.Kind == ServiceUpdateKind.Output)
                {
                    if (update.Message.StartsWith("child ")) children.Add(int.Parse(update.Message[6..]));
                    if (update.Message.StartsWith("peer ")) peers.Add(int.Parse(update.Message[5..]));
                }
                Assert.False(update.Kind == ServiceUpdateKind.Failure, update.Message);
                if (condition(update)) return;
            }
        }

        try
        {
            bool ready = false;
            await WaitFor(update =>
            {
                ready |= update.Kind == ServiceUpdateKind.Ready;
                return ready && children.Count == 1 && peers.Count == 1;
            });
            commands.Writer.TryWrite(new(ServiceAction.Restart, "web"));
            ready = false;
            await WaitFor(update =>
            {
                ready |= update.Kind == ServiceUpdateKind.Ready;
                return ready && children.Count == 2;
            });
            Assert.NotEqual(children[0], children[1]);
            Assert.Single(peers);
            using var peerProcess = System.Diagnostics.Process.GetProcessById(peers[0]);
            Assert.False(peerProcess.HasExited);
        }
        finally
        {
            await timeout.CancelAsync();
            Assert.Equal(130, await session.WaitAsync(TimeSpan.FromSeconds(15)));
        }
        using var listener = new TcpListener(IPAddress.Loopback, childPort);
        listener.Start();
    }

    private static int AvailablePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static ServiceConfig Node(string script) =>
        new() { Command = "node", WorkingDirectory = ".", Args = ["-e", script] };
}
