using System.Diagnostics;
using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class MetricsTests
{
    [Fact]
    public void LatencyHistogram_RecordsStats()
    {
        var histogram = new LatencyHistogram();
        histogram.Add(10);
        histogram.Add(20);
        histogram.Add(30);

        var stats = histogram.GetStats();
        Assert.Equal(10, stats.Min);
        Assert.Equal(30, stats.Max);
        Assert.Equal(20, stats.Average);
        Assert.Equal(3, stats.Count);
    }

    [Fact]
    public async Task Metrics_AreReported()
    {
        var updates = new List<ServiceUpdate>();
        var reporter = new Action<ServiceUpdate>(updates.Add);

        var histogram = new LatencyHistogram();
        histogram.Add(10);
        histogram.Add(20);
        histogram.Add(30);

        var stats = histogram.GetStats();

        var update = new ServiceUpdate("test", ServiceUpdateKind.ProbeStats, "Latency stats")
        {
            MinLatency = stats.Min,
            MaxLatency = stats.Max,
            AverageLatency = stats.Average,
            LatencyCount = stats.Count
        };

        reporter(update);

        var reportedUpdate = updates.Single();
        Assert.Equal(ServiceUpdateKind.ProbeStats, reportedUpdate.Kind);
        Assert.Equal(10, reportedUpdate.MinLatency);
        Assert.Equal(30, reportedUpdate.MaxLatency);
        Assert.Equal(20, reportedUpdate.AverageLatency);
        Assert.Equal(3, reportedUpdate.LatencyCount);
    }

    [Fact]
    public void ProbeStats_IncludesTraceId()
    {
        var updates = new List<ServiceUpdate>();
        var reporter = new Action<ServiceUpdate>(updates.Add);

        var update = new ServiceUpdate("test", ServiceUpdateKind.ProbeStats, "Latency stats")
        {
            TraceId = "test-trace-id"
        };

        reporter(update);

        var reportedUpdate = updates.Single();
        Assert.Equal("test-trace-id", reportedUpdate.TraceId);
    }

    [Theory]
    [InlineData(89.9, false)]
    [InlineData(90.0, false)]
    [InlineData(90.1, true)]
    public void IsHighCpu_ReturnsCorrectResult(double cpu, bool expected)
    {
        Assert.Equal(expected, ThresholdChecker.IsHighCpu(cpu));
    }

    [Theory]
    [InlineData(1024 * 1024 * 1024, false)]
    [InlineData(1024L * 1024 * 1024 + 1, true)]
    public void IsHighMemory_ReturnsCorrectResult(long memory, bool expected)
    {
        Assert.Equal(expected, ThresholdChecker.IsHighMemory(memory));
    }
}
