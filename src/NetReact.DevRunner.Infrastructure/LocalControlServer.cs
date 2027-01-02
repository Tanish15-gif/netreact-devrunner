using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace NetReact.DevRunner.Infrastructure;

public static class LocalControlServer
{
    public static string GetPipeName(string configDirectory)
    {
        var identity = Path.GetFullPath(configDirectory).TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..20];
        return $"netreact-{hash}";
    }

    public static async Task RunAsync(
        string configDirectory,
        ChannelWriter<ServiceRequest> requests,
        Func<string> getStatus,
        CancellationToken cancellationToken,
        IReadOnlyCollection<string>? serviceNames = null)
    {
        var pipeName = GetPipeName(configDirectory);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await using var pipe = new NamedPipeServerStream(
                    pipeName,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(cancellationToken);
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
                var line = await reader.ReadLineAsync(cancellationToken);
                var response = Handle(line, requests, getStatus, serviceNames);
                await writer.WriteLineAsync(response.AsMemory(), cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private static string Handle(
        string? input,
        ChannelWriter<ServiceRequest> requests,
        Func<string> getStatus,
        IReadOnlyCollection<string>? serviceNames)
    {
        if (string.IsNullOrWhiteSpace(input)) return "Empty command.";
        var parts = input.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var command = parts[0].ToLowerInvariant();
        if (command == "status" && parts.Length == 1) return getStatus();
        var action = command switch
        {
            "start" => ServiceAction.Start,
            "stop" => ServiceAction.Stop,
            "restart" => ServiceAction.Restart,
            _ => (ServiceAction?)null
        };
        if (action is null) return "Use status, start [SERVICE|all], stop [SERVICE|all], or restart [SERVICE|all].";
        var serviceName = parts.Length == 2 ? parts[1].Trim() : null;
        if (serviceName?.Equals("all", StringComparison.OrdinalIgnoreCase) == true)
            serviceName = null;
        if (serviceName is { Length: 0 }) return "Service name cannot be empty.";
        if (serviceName is not null && serviceNames is not null
            && !serviceNames.Contains(serviceName, StringComparer.Ordinal))
            return $"Unknown service '{serviceName}'.";
        return requests.TryWrite(new ServiceRequest(action.Value, serviceName))
            ? "Request queued."
            : "The local control channel is unavailable.";
    }

    public static async Task<string> SendAsync(
        string configDirectory,
        string command,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        await using var pipe = new NamedPipeClientStream(
            ".",
            GetPipeName(configDirectory),
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(1000, cancellationToken);
        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
        await writer.WriteLineAsync(command.AsMemory(), cancellationToken);
        return await reader.ReadLineAsync(cancellationToken) ?? "Control server closed the connection.";
    }
}
