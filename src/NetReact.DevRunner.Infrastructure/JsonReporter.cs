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
            memoryBytes = update.MemoryBytes
        };
        writer.WriteLine(JsonSerializer.Serialize(obj));
    }
}
