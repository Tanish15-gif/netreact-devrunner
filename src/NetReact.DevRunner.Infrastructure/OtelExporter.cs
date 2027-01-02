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

    public static IDisposable? Initialize(string? endpoint = null, string? protocol = null)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
            return null;

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri))
            throw new ArgumentException("OTLP endpoint must be an absolute URI.", nameof(endpoint));

        var otlpProtocol = string.Equals(protocol, "grpc", StringComparison.OrdinalIgnoreCase)
            ? OtlpExportProtocol.Grpc
            : OtlpExportProtocol.HttpProtobuf;
        Uri SignalEndpoint(string signal)
        {
            if (otlpProtocol == OtlpExportProtocol.Grpc)
                return endpointUri;

            // Accept a collector base URL or a signal URL from an existing config.
            var path = endpointUri.AbsolutePath.TrimEnd('/');
            foreach (var suffix in new[] { "/v1/metrics", "/v1/traces" })
            {
                if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    return new UriBuilder(endpointUri) { Path = path[..^suffix.Length] + "/v1/" + signal }.Uri;
            }
            return path.Length == 0
                ? new UriBuilder(endpointUri) { Path = "/v1/" + signal }.Uri
                : endpointUri;
        }

        var tracerBuilder = Sdk.CreateTracerProviderBuilder();
        var meterBuilder = Sdk.CreateMeterProviderBuilder();

        tracerBuilder.AddSource(ActivitySource.Name).AddOtlpExporter(options =>
        {
            options.Endpoint = SignalEndpoint("traces");
            options.Protocol = otlpProtocol;
        });
        meterBuilder.AddMeter(Meter.Name).AddOtlpExporter(options =>
        {
            options.Endpoint = SignalEndpoint("metrics");
            options.Protocol = otlpProtocol;
        });

        var traces = tracerBuilder.Build();
        try
        {
            return new Session(traces, meterBuilder.Build());
        }
        catch
        {
            traces.Dispose();
            throw;
        }
    }

    private sealed class Session(TracerProvider traces, MeterProvider metrics) : IDisposable
    {
        public void Dispose()
        {
            traces.Dispose();
            metrics.Dispose();
        }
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
