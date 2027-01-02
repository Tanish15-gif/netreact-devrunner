using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NetReact.DevRunner.Infrastructure;

public static class PortAllocator
{
    public static int Allocate(int preferredPort, IEnumerable<int>? excludedPorts = null)
    {
        if (preferredPort is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(preferredPort), "Port must be between 1 and 65535.");

        var excluded = excludedPorts is null ? [] : new HashSet<int>(excludedPorts);
        if (!excluded.Contains(preferredPort) && IsAvailable(preferredPort)) return preferredPort;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var candidate = ((IPEndPoint)listener.LocalEndpoint).Port;
            if (!excluded.Contains(candidate)) return candidate;
        }
        throw new SocketException((int)SocketError.AddressAlreadyInUse);
    }

    public static bool IsAvailable(int port)
    {
        if (port is < 1 or > 65535) return false;
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public static string ResolveReferences(
        string value,
        IReadOnlyDictionary<string, Dictionary<string, int>> ports)
    {
        return Regex.Replace(value, @"\$\{(?<service>[A-Za-z0-9_-]+)\.(?<variable>[A-Za-z_][A-Za-z0-9_]*)\}", match =>
        {
            var service = match.Groups["service"].Value;
            var variable = match.Groups["variable"].Value;
            return ports.TryGetValue(service, out var servicePorts) && servicePorts.TryGetValue(variable, out var port)
                ? port.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : throw new InvalidOperationException($"Port reference '{match.Value}' is unresolved; start its service first.");
        });
    }
}
