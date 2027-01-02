using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetReact.DevRunner.Cli.Commands;

public sealed class StartCommand : AsyncCommand<StartCommand.Settings>
{
    public sealed class Settings : ConfigSettings
    {
        [CommandArgument(0, "[SERVICE]")]
        [Description("Start only this configured service.")]
        public string? Service { get; init; }

        [CommandOption("--watch")]
        [Description("Run .NET apps with dotnet watch run.")]
        public bool Watch { get; init; }

        [CommandOption("--plain")]
        [Description("Stream labeled logs without the live console.")]
        public bool Plain { get; init; }

        [CommandOption("--format <FORMAT>")]
        [Description("Output format (text, json).")]
        [DefaultValue("text")]
        public string Format { get; init; } = "text";
    }

    public override async Task<int> ExecuteAsync
    (
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken
    )
    {
        var json = string.Equals(settings.Format, "json", StringComparison.OrdinalIgnoreCase);
        if (!json && !string.Equals(settings.Format, "text", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Use --format text or --format json.");
            return 1;
        }

        var configFileName = settings.Config;
        string configPath = string.Empty;
        string configDirectory = string.Empty;

        DevRunnerConfig? config;
        try
        {
            configPath = Path.GetFullPath(configFileName);
            configDirectory = Path.GetDirectoryName(configPath)!;
            config = YamlConfigFile.Read(configPath, settings.Env);
        }
        catch (FileNotFoundException e) when (e.FileName == configPath)
        {
            Console.Error.WriteLine($"{configFileName} was not found. Run netreact init or specify --config.");
            return 1;
        }
        catch (FileNotFoundException e)
        {
            Console.Error.WriteLine($"Environment configuration file '{Path.GetFileName(e.FileName)}' was not found for environment '{settings.Env}'.");
            return 1;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            Console.Error.WriteLine($"Could not read {configFileName}. {exception.Message}");
            return 1;
        }

        if (settings.Service is string selected && config?.Services is { Count: > 0 } available)
        {
            if (!available.TryGetValue(selected, out var service))
            {
                Console.Error.WriteLine($"Unknown service '{selected}'. Available: {string.Join(", ", available.Keys)}.");
                return 1;
            }

            var selectedServices = new Dictionary<string, ServiceConfig?>();
            var pending = new Stack<string>();
            pending.Push(selected);
            while (pending.Count > 0)
            {
                var name = pending.Pop();
                if (selectedServices.ContainsKey(name)) continue;
                if (!available.TryGetValue(name, out var selectedConfig) || selectedConfig is null)
                    continue;
                selectedServices[name] = selectedConfig;
                if (selectedConfig.DependsOn is not null)
                {
                    foreach (var dependency in selectedConfig.DependsOn.Keys)
                        pending.Push(dependency);
                }
            }
            config.Services = selectedServices;
        }

        if (config?.Services is { Count: > 0 } servicesToStart)
        {
            var userRole = Environment.GetEnvironmentVariable("NETREACT_USER_ROLE");
            foreach (var (name, service) in servicesToStart)
            {
                if (service?.AllowedRoles is { Count: > 0 } allowedRoles)
                {
                    if (string.IsNullOrEmpty(userRole) || !allowedRoles.Contains(userRole))
                    {
                        Console.Error.WriteLine($"User with role '{userRole ?? "none"}' is not authorized to start service '{name}'.");
                        return 1;
                    }
                }
            }
        }

        var errors = YamlConfigFile.GetErrors(config, configDirectory).ToArray();
        if (errors.Length != 0)
        {
            foreach (var error in errors)
            {
                Console.Error.WriteLine(error);
            }

            return 1;
        }

        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var terminate = OperatingSystem.IsWindows() ? null
            : PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal =>
            {
                signal.Cancel = true;
                shutdown.Cancel();
            });
        ConsoleCancelEventHandler onCancel = (_, args) =>
        {
            args.Cancel = true;
            try
            {
                shutdown.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // A console signal can arrive just as the command finishes.
            }
        };
        Console.CancelKeyPress += onCancel;

        try
        {
            var otlpEndpoint = config!.Services!.Values
                .Where(service => service is not null)
                .Select(service => service!.OtlpEndpoint)
                .FirstOrDefault(endpoint => !string.IsNullOrWhiteSpace(endpoint));
            var otlpProtocol = config.Services.Values
                .Where(service => service is not null)
                .Select(service => service!.OtlpProtocol)
                .FirstOrDefault(protocol => !string.IsNullOrWhiteSpace(protocol));
            using var telemetry = OtelExporter.Initialize(otlpEndpoint, otlpProtocol);
            var services = config!.Services!;
            var redactor = new SecretRedactor();
            var secretStorePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NetReact");
            if (Directory.Exists(secretStorePath))
            {
                var store = new SecretStore(secretStorePath);
                foreach (var file in Directory.GetFiles(secretStorePath, "*.secret"))
                {
                    var key = Path.GetFileNameWithoutExtension(file);
                    var secret = store.GetSecret(key);
                    if (secret != null)
                        redactor.AddSecret(secret);
                }
            }

            Action<ServiceUpdate> reporter = json
                ? update => JsonReporter.Report(update, redactor)
                : update => WritePlain(update, redactor);

            async Task<int> RunWithScheduleAsync(Func<Task<int>> runServices)
            {
                using var scheduleLifetime = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
                var scheduleTask = config.Schedule is { Count: > 0 } schedule
                    ? ScheduledTaskRunner.RunAsync(
                        schedule,
                        configDirectory,
                        message => reporter(new(null, ServiceUpdateKind.Notice, message)),
                        scheduleLifetime.Token)
                    : Task.CompletedTask;
                var serviceTask = runServices();
                try
                {
                    if (scheduleTask != Task.CompletedTask)
                    {
                        var completed = await Task.WhenAny(serviceTask, scheduleTask);
                        if (completed == scheduleTask && !shutdown.IsCancellationRequested)
                        {
                            try { await scheduleTask; }
                            catch (Exception exception) when (exception is not OperationCanceledException)
                            {
                                reporter(new(null, ServiceUpdateKind.Failure, $"Scheduler stopped: {exception.Message}"));
                            }
                            shutdown.Cancel();
                        }
                    }
                    return await serviceTask;
                }
                finally
                {
                    scheduleLifetime.Cancel();
                    try { await scheduleTask; }
                    catch (OperationCanceledException) when (scheduleLifetime.IsCancellationRequested) { }
                    catch (Exception exception)
                    {
                        reporter(new(null, ServiceUpdateKind.Failure, $"Scheduler stopped: {exception.Message}"));
                    }
                }
            }

            var capabilities = AnsiConsole.Profile.Capabilities;
            if (!json && !settings.Plain && capabilities.Ansi && capabilities.Interactive
                && !Console.IsInputRedirected && !Console.IsOutputRedirected)
            {
                var dashboard = new ServiceDashboard(services, configPath, settings.Watch);
                return await RunWithScheduleAsync(() => dashboard.RunAsync(
                    (requests, report) => ServiceRunner.RunAsync(
                        services, configDirectory, settings.Watch, requests, report, shutdown.Token),
                    shutdown));
            }

            if (!json)
                Console.WriteLine("Press Ctrl+C to stop all services.");
            return await RunWithScheduleAsync(() => ServiceRunner.RunAsync(
                services,
                configDirectory,
                settings.Watch,
                requests: null,
                reporter,
                shutdown.Token));
        }
        finally
        {
            Console.CancelKeyPress -= onCancel;
        }
    }

    private static void WritePlain(ServiceUpdate update, SecretRedactor? redactor)
    {
        var message = redactor?.Redact(update.Message) ?? update.Message;
        if (update.Service is null)
        {
            Console.WriteLine(message);
            return;
        }

        switch (update.Kind)
        {
            case ServiceUpdateKind.Output:
                Console.WriteLine($"[{update.Service} stdout] {message}");
                break;
            case ServiceUpdateKind.ErrorOutput:
                Console.Error.WriteLine($"[{update.Service} stderr] {message}");
                break;
            case ServiceUpdateKind.Failure:
                Console.Error.WriteLine($"[{update.Service}] {message}");
                break;
            default:
                Console.WriteLine($"[{update.Service}] {message}");
                break;
        }
    }
}
