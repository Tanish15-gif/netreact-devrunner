using System.ComponentModel;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;
using Yarp.ReverseProxy.Configuration;

namespace NetReact.DevRunner.Cli.Commands;

public sealed class ProxyCommand : AsyncCommand<ProxyCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--config <PATH>")]
        [Description("Path to the devrunner YAML file.")]
        public string Config { get; init; } = "devrunner.yaml";
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var path = Path.GetFullPath(settings.Config);
        var directory = Path.GetDirectoryName(path)!;
        try
        {
            var config = YamlConfigFile.Read(path);
            var errors = YamlConfigFile.GetErrors(config, directory).ToArray();
            if (errors.Length > 0)
            {
                foreach (var error in errors) AnsiConsole.MarkupLine($"[red]{error.EscapeMarkup()}[/]");
                return 1;
            }
            if (config?.Proxy is not { } proxy)
            {
                AnsiConsole.MarkupLine("[red]No proxy section is configured.[/]");
                return 1;
            }

            var routes = new List<RouteConfig>();
            var clusters = new List<ClusterConfig>();
            var routeIndex = 0;
            foreach (var (prefix, route) in proxy.Routes!.OrderByDescending(entry => entry.Key.Length))
            {
                var routeId = $"route-{routeIndex}";
                var clusterId = $"cluster-{routeIndex++}";
                var pathPattern = prefix == "/" ? "/{**catch-all}" : $"{prefix.TrimEnd('/')}/{{**catch-all}}";
                routes.Add(new RouteConfig
                {
                    RouteId = routeId,
                    ClusterId = clusterId,
                    Order = -prefix.Length,
                    Match = new RouteMatch { Path = pathPattern },
                    Transforms = prefix == "/"
                        ? null
                        : [new Dictionary<string, string> { ["PathRemovePrefix"] = prefix }]
                });
                clusters.Add(new ClusterConfig
                {
                    ClusterId = clusterId,
                    Destinations = new Dictionary<string, DestinationConfig>
                    {
                        ["destination"] = new() { Address = config.Services![route!.Service!]!.ProxyUrl! }
                    }
                });
            }

            using var certificate = proxy.Https == true ? LoadDevelopmentCertificate() : null;
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls(proxy.ListenUrl!);
            if (certificate is not null)
            {
                builder.WebHost.ConfigureKestrel(options =>
                    options.ConfigureEndpointDefaults(endpoint => endpoint.UseHttps(certificate)));
            }
            builder.Services.AddReverseProxy().LoadFromMemory(routes, clusters);
            var app = builder.Build();

            var throttleRoutes = proxy.Routes!.ToArray();
            app.Use(async (http, next) =>
            {
                var selected = ResolveRoute(throttleRoutes, http.Request.Path);
                if (selected is not null)
                {
                    var setting = selected.Value.Value!;
                    if (setting.LatencyMs is int latency && latency > 0)
                        await Task.Delay(latency, http.RequestAborted);
                    if (setting.PacketLossPercent is double loss && Random.Shared.NextDouble() * 100 < loss)
                    {
                        http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                        await http.Response.WriteAsync(
                            "Request dropped by configured network simulation.",
                            cancellationToken: http.RequestAborted);
                        return;
                    }
                }
                await next();
            });
            app.MapReverseProxy();
            AnsiConsole.MarkupLine($"[green]Proxy listening on {proxy.ListenUrl!.EscapeMarkup()}[/]");
            await app.StartAsync(cancellationToken);
            await app.WaitForShutdownAsync(cancellationToken);
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or InvalidOperationException
            or System.Net.Sockets.SocketException or CryptographicException)
        {
            AnsiConsole.MarkupLine($"[red]Proxy could not start: {exception.Message.EscapeMarkup()}[/]");
            return 1;
        }
    }

    public static KeyValuePair<string, ProxyRouteConfig?>? ResolveRoute(
        IEnumerable<KeyValuePair<string, ProxyRouteConfig?>> routes,
        PathString requestPath)
    {
        var matches = routes
            .Where(entry => entry.Key == "/"
                || requestPath.Equals(entry.Key, StringComparison.OrdinalIgnoreCase)
                || requestPath.StartsWithSegments(entry.Key, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(entry => entry.Key.Length)
            .ToArray();
        return matches.Length == 0 ? null : matches[0];
    }

    private static X509Certificate2 LoadDevelopmentCertificate()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        var now = DateTime.Now;
        var certificate = store.Certificates
            .OfType<X509Certificate2>()
            .Where(item => item.HasPrivateKey && item.NotBefore <= now && item.NotAfter > now)
            .Where(item => item.GetNameInfo(X509NameType.DnsName, false) is "localhost" or "*.localhost")
            .OrderByDescending(item => item.NotAfter)
            .FirstOrDefault();
        return certificate ?? throw new InvalidOperationException(
            "No trusted localhost certificate found. Run 'netreact cert' first.");
    }
}

public sealed class CertCommand : AsyncCommand
{
    public override async Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        try
        {
            using var process = new System.Diagnostics.Process
            {
                StartInfo = new System.Diagnostics.ProcessStartInfo("dotnet")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };
            process.StartInfo.ArgumentList.Add("dev-certs");
            process.StartInfo.ArgumentList.Add("https");
            process.StartInfo.ArgumentList.Add("--trust");
            if (!process.Start()) throw new InvalidOperationException("Could not start dotnet dev-certs.");
            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var output = await stdout;
            var error = await stderr;
            if (process.ExitCode != 0)
            {
                AnsiConsole.MarkupLine($"[red]{(string.IsNullOrWhiteSpace(error) ? output : error).EscapeMarkup()}[/]");
                return process.ExitCode;
            }
            AnsiConsole.MarkupLine("[green]Local HTTPS development certificate is trusted.[/]");
            return 0;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception
            or InvalidOperationException or IOException or OperationCanceledException)
        {
            AnsiConsole.MarkupLine($"[red]Certificate setup failed: {exception.Message.EscapeMarkup()}[/]");
            return 1;
        }
    }
}
