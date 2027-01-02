using System.Text.Json;

namespace NetReact.DevRunner.Infrastructure;

public static class JsonReporter
{
    public static void Report(ServiceUpdate update)
    {
        Write(update, Console.Out);
    }

    public static void Write(ServiceUpdate update, TextWriter writer)
    {
        var obj = new
        {
            timestamp = DateTime.UtcNow,
            service = update.Service,
            kind = update.Kind.ToString(),
            message = update.Message,
            buildService = update.BuildService,
            cpuPercent = update.CpuPercent,
            memoryBytes = update.MemoryBytes,
            latencyMs = update.LatencyMs,
            minLatency = update.MinLatency,
            maxLatency = update.MaxLatency,
            averageLatency = update.AverageLatency,
            latencyCount = update.LatencyCount
        };
        writer.WriteLine(JsonSerializer.Serialize(obj));
    }
}
