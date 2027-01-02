using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;
using Xunit;
using Xunit.Abstractions;

namespace NetReact.DevRunner.Tests;

public class ServiceRunnerTests
{
    private readonly ITestOutputHelper _output;

    public ServiceRunnerTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task StopAsync_ShouldNotCrash()
    {
        _output.WriteLine("Starting test...");

        var services = new Dictionary<string, ServiceConfig?>
        {
            {
                "test-service", new ServiceConfig
                {
                    Command = "cmd",
                    Args = new List<string> { "/c", "timeout 10" }
                }
            }
        };

        using var cts = new CancellationTokenSource();

        _output.WriteLine("Calling ServiceRunner.RunAsync...");

        // This is the call that we suspect is problematic.
        // We'll wrap it and add logging.
        try
        {
            await ServiceRunner.RunAsync(
                services,
                Directory.GetCurrentDirectory(),
                false,
                null,
                update => _output.WriteLine($"[{update.Service}] {update.Message}"),
                cts.Token);

            _output.WriteLine("ServiceRunner.RunAsync finished.");
        }
        catch (Exception ex)
        {
            _output.WriteLine($"ServiceRunner.RunAsync threw exception: {ex}");
            throw;
        }
    }
}
