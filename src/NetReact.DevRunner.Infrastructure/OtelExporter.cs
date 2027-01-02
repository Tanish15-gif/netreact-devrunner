using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using OpenTelemetry.Exporter;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace NetReact.DevRunner.Infrastructure;

public static class OtelExporter
{
    private static readonly Meter Meter = new("NetReact.DevRunner");
    private static readonly ActivitySource ActivitySource = new("NetReact.DevRunner");
    private static readonly Counter<long> ServiceStatus = Meter.CreateCounter<long>("devrunner.service.status");
    private static readonly Histogram<double> ProbeLatency = Meter.CreateHistogram<double>("devrunner.probe.latency_ms");
    private static readonly Histogram<double> Cpu = Meter.CreateHistogram<double>("devrunner.service.cpu_percent");
    private static readonly Histogram<long> Memory = Meter.CreateHistogram<long>("devrunner.service.memory_bytes");

    public static void Initialize(string? endpoint = null, string? protocol = null)
    {
        var tracerBuilder = Sdk.CreateTracerProviderBuilder();
        var meterBuilder = Sdk.CreateMeterProviderBuilder();

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            tracerBuilder.AddSource(ActivitySource.Name).AddConsoleExporter();
            meterBuilder.AddMeter(Meter.Name).AddConsoleExporter();
        }
        else if (!Uri.TryCreate(endpoint, UriKind.Absolute, out _))
        {
            throw new ArgumentException("OTLP endpoint must be an absolute URI.", nameof(endpoint));
        }
        else
        {
            var otlpProtocol = string.Equals(protocol, "grpc", StringComparison.OrdinalIgnoreCase)
                ? OtlpExportProtocol.Grpc
                : OtlpExportProtocol.HttpProtobuf;
            tracerBuilder.AddSource(ActivitySource.Name).AddOtlpExporter(options =>
            {
                options.Endpoint = new Uri(endpoint);
                options.Protocol = otlpProtocol;
            });
            meterBuilder.AddMeter(Meter.Name).AddOtlpExporter(options =>
            {
                options.Endpoint = new Uri(endpoint);
                options.Protocol = otlpProtocol;
            });
        }

        tracerBuilder.Build();
        meterBuilder.Build();
    }

    public static Activity? StartServiceActivity(string service, string operation)
    {
        var activity = ActivitySource.StartActivity($"devrunner.{operation}");
        activity?.SetTag("devrunner.service", service);
        return activity;
    }

    public static void RecordServiceStatus(string service, string status) =>
        ServiceStatus.Add(1, new KeyValuePair<string, object?>("service", service),
            new KeyValuePair<string, object?>("status", status));

    public static void RecordProbeLatency(string service, double latencyMs) =>
        ProbeLatency.Record(latencyMs, new KeyValuePair<string, object?>("service", service));

    public static void RecordCpu(string service, double cpuPercent) =>
        Cpu.Record(cpuPercent, new KeyValuePair<string, object?>("service", service));

    public static void RecordMemory(string service, long memoryBytes) =>
        Memory.Record(memoryBytes, new KeyValuePair<string, object?>("service", service));
}
