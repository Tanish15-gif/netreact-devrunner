using System.Text.Json;

namespace NetReact.DevRunner.Infrastructure;

public static class JsonReporter
{
    public static void Report(ServiceUpdate update, SecretRedactor? redactor = null)
    {
        Write(update, Console.Out, redactor);
    }

    public static void Write(ServiceUpdate update, TextWriter writer, SecretRedactor? redactor = null)
    {
        var message = redactor?.Redact(update.Message) ?? update.Message;
        var obj = new
        {
            timestamp = DateTime.UtcNow,
            service = update.Service,
            kind = update.Kind.ToString(),
            message = message,
            buildService = update.BuildService,
            cpuPercent = update.CpuPercent,
            memoryBytes = update.MemoryBytes,
            latencyMs = update.LatencyMs,
            minLatency = update.MinLatency,
            maxLatency = update.MaxLatency,
            averageLatency = update.AverageLatency,
            latencyCount = update.LatencyCount,
            p95Latency = update.P95Latency,
            p99Latency = update.P99Latency,
            traceId = update.TraceId
        };
        writer.WriteLine(JsonSerializer.Serialize(obj));
    }
}
