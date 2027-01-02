using System.Text.Json;
using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class JsonReporterTests
{
    [Fact]
    public void Write_WritesValidJson()
    {
        var update = new ServiceUpdate("api", ServiceUpdateKind.Output, "hello")
        {
            BuildService = "builder",
            CpuPercent = 10.5,
            MemoryBytes = 1024
        };
        var writer = new StringWriter();

        JsonReporter.Write(update, writer);

        var json = writer.ToString();
        var doc = JsonDocument.Parse(json);

        Assert.Equal("api", doc.RootElement.GetProperty("service").GetString());
        Assert.Equal("Output", doc.RootElement.GetProperty("kind").GetString());
        Assert.Equal("hello", doc.RootElement.GetProperty("message").GetString());
        Assert.Equal("builder", doc.RootElement.GetProperty("buildService").GetString());
        Assert.Equal(10.5, doc.RootElement.GetProperty("cpuPercent").GetDouble());
        Assert.Equal(1024, doc.RootElement.GetProperty("memoryBytes").GetInt64());
        Assert.True(doc.RootElement.TryGetProperty("timestamp", out _));
    }
}
