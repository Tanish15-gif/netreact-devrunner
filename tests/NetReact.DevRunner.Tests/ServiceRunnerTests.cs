using System.Diagnostics;
using System.Text.Json;
using NetReact.DevRunner.Cli.Commands;
using NetReact.DevRunner.Infrastructure;

namespace NetReact.DevRunner.Tests;

public sealed class ServiceRunnerTests
{
    [Fact]
    public async Task RestartAndStopOnlyAffectTheRequestedService()
    {
        var directory = Directory.CreateTempSubdirectory("netreact-control-");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var token = timeout.Token;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "worker.cjs"),
                "console.log(process.pid); setInterval(() => {}, 1000);", token);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "devrunner.yaml"), """
                version: 1
                services:
                  api:
                    workingDirectory: .
                    command: node
                    args: [worker.cjs]
                  worker:
                    workingDirectory: .
                    command: node
                    args: [worker.cjs]
                  web:
                    dependsOn:
                      api: healthy
                    workingDirectory: .
                    command: node
                    args: [worker.cjs]
                """, token);

            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = directory.FullName,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                ArgumentList = { typeof(StartCommand).Assembly.Location, "start", "--format", "json" }
            };
            using var runner = Process.Start(start)!;
            try
            {
                var launches = new Dictionary<string, List<string>>();
                async Task ReadUntilAsync(Func<string?, string?, bool> done)
                {
                    while (true)
                    {
                        var line = await runner.StandardOutput.ReadLineAsync(token);
                        Assert.NotNull(line);
                        using var document = JsonDocument.Parse(line);
                        var update = document.RootElement;
                        var service = update.GetProperty("service").GetString();
                        var kind = update.GetProperty("kind").GetString();
                        if (service is not null && kind == "Output")
                        {
                            if (!launches.ContainsKey(service))
                                launches[service] = [];
                            launches[service].Add(update.GetProperty("message").GetString()!);
                        }
                        if (done(service, kind)) return;
                    }
                }

                async Task RequestAsync(string command)
                {
                    var response = await LocalControlServer.SendAsync(directory.FullName, command, token);
                    Assert.Equal("Request queued.", response);
                }

                await ReadUntilAsync((_, _) => launches.Count == 3);
                await RequestAsync("restart api");
                await ReadUntilAsync((_, _) => launches["api"].Count == 2);
                Assert.NotEqual(launches["api"][0], launches["api"][1]);
                Assert.Single(launches["web"]);

                await RequestAsync("stop web");
                await ReadUntilAsync((service, kind) => service == "web" && kind == "Stopped");
                // Allow more than one 500 ms dependency poll while the API stays alive.
                var samples = 0;
                await ReadUntilAsync((service, kind) =>
                    service == "api" && kind == "Metrics" && ++samples == 2);
                Assert.Single(launches["web"]);
                Assert.Equal("Running services: api, worker",
                    await LocalControlServer.SendAsync(directory.FullName, "status", token));

                await RequestAsync("start web");
                await ReadUntilAsync((_, _) => launches["web"].Count == 2);

                // A pending start can be canceled before its dependency becomes available.
                await RequestAsync("stop api");
                await ReadUntilAsync((service, kind) => service == "api" && kind == "Stopped");
                await RequestAsync("restart web");
                await ReadUntilAsync((service, kind) => service == "web" && kind == "WaitingForReady");
                await RequestAsync("stop web");
                await ReadUntilAsync((service, kind) => service == "web" && kind == "Stopped");
                await RequestAsync("start api");
                await ReadUntilAsync((_, _) => launches["api"].Count == 3);
                samples = 0;
                await ReadUntilAsync((service, kind) =>
                    service == "api" && kind == "Metrics" && ++samples == 2);
                Assert.Equal(2, launches["web"].Count);
                Assert.Single(launches["worker"]);

                await RequestAsync("stop all");
                await runner.WaitForExitAsync(token);
                Assert.Equal(0, runner.ExitCode);
            }
            finally
            {
                if (!runner.HasExited) runner.Kill(entireProcessTree: true);
                await runner.WaitForExitAsync();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
