using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using NetReact.DevRunner.Core;

namespace NetReact.DevRunner.Infrastructure;

public static class ServiceRunner
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan MetricsSampleInterval = TimeSpan.FromSeconds(1);
    private static readonly Regex PortConflict = new(
        @"\bport\s+(?<port>[0-9]{1,5})\s+is already in use\b|"
        + @"failed to bind to address https?://\S+:(?<port>[0-9]{1,5})\b.*address already in use|"
        + @"EADDRINUSE: address already in use[^\r\n]*?:(?<port>[0-9]{1,5})\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly HttpClient ProbeClient = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    { Timeout = TimeSpan.FromSeconds(2) };

    public static async Task<int> RunAsync
    (
        IReadOnlyDictionary<string, ServiceConfig?> services,
        string configDirectory,
        bool watch,
        ChannelReader<ServiceRequest>? requests,
        Action<ServiceUpdate> report,
        CancellationToken cancellationToken,
        string? serviceHostAssembly = null
    )
    {
        var running = new Dictionary<string, RunningService>();
        bool showMetrics = requests is not null && OperatingSystem.IsWindows();
        using var requestsLifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var host = serviceHostAssembly ?? System.Reflection.Assembly.GetEntryAssembly()!.Location;
        var build = Task.CompletedTask;
        string[] building = [];

        try
        {
            foreach (var name in services.Keys)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Start(name) && requests is null)
                {
                    return 1;
                }
            }

            var pendingRequest = requests?.ReadAsync(requestsLifetime.Token).AsTask();
            Task? pendingSample = null;
            while (true)
            {
                if (running.Count == 0 && pendingRequest is null)
                {
                    return 0;
                }

                var pending = running.Values
                    .Select(service => (Task)service.ExitCode)
                    .ToList();

                if (showMetrics && running.Count > 0)
                {
                    pendingSample ??= Task.Delay(MetricsSampleInterval, requestsLifetime.Token);
                    pending.Add(pendingSample);
                }
                else
                {
                    pendingSample = null;
                }

                if (pendingRequest is not null)
                {
                    pending.Add(pendingRequest);
                }

                var completed = await Task.WhenAny(pending).WaitAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                if (completed == pendingSample)
                {
                    SampleMetrics();
                    pendingSample = null;
                    continue;
                }

                if (pendingRequest is not null && completed == pendingRequest)
                {
                    var request = await pendingRequest;
                    await ApplyRequestAsync(request);
                    pendingRequest = requests!.ReadAsync(requestsLifetime.Token).AsTask();
                    continue;
                }

                var exited = running.Values.First(service => service.ExitCode == completed);
                var code = await exited.ExitCode;
                var outcome = code == 0 ? ServiceUpdateKind.Stopped : ServiceUpdateKind.Failure;
                if (requests is null)
                {
                    report(new(exited.Name, outcome,
                        $"Exited with code {code}. Stopping the other services."));
                    return code;
                }

                await StopAsync([exited], report);
                RemoveStopped(exited);
                report(new(exited.Name, outcome,
                    $"Exited with code {code}. Ctrl+D starts this service again."));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            report(new(null, ServiceUpdateKind.Notice, "Stopping services..."));
            return 130;
        }
        finally
        {
            requestsLifetime.Cancel();
            try
            {
                await Task.WhenAll(build, StopAsync(running.Values.ToArray(), report));
            }
            finally
            {
                foreach (var service in running.Values)
                {
                    service.Dispose();
                }
            }
        }

        void SampleMetrics()
        {
            foreach (var service in running.Values)
            {
                report(new(service.Name, ServiceUpdateKind.Metrics, "")
                {
                    CpuPercent = SampleCpu(service),
                    MemoryBytes = service.Group.ReadWorkingSetBytes()
                });
            }
        }

        static double? SampleCpu(RunningService service)
        {
            if (!service.Group.TryReadCpuTime(out var currentCpuTime))
            {
                service.CpuBaseline = null;
                return null;
            }

            long timestamp = Stopwatch.GetTimestamp();
            var previous = service.CpuBaseline;
            service.CpuBaseline = (currentCpuTime, timestamp);
            if (previous is not { } baseline)
                return null;

            double elapsedSeconds = Stopwatch.GetElapsedTime(baseline.Timestamp, timestamp).TotalSeconds;
            double cpuSeconds = (currentCpuTime - baseline.CpuTime).TotalSeconds;
            return elapsedSeconds > 0 && cpuSeconds >= 0
                ? cpuSeconds / (elapsedSeconds * Environment.ProcessorCount) * 100
                : null;
        }

        bool Start(string name)
        {
            report(new(name, ServiceUpdateKind.Starting, "Starting..."));
            try
            {
                var service = services[name]!;
                if (!string.IsNullOrWhiteSpace(service.PreStart))
                {
                    report(new(name, ServiceUpdateKind.Notice, $"Running PreStart: {service.PreStart}"));
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = service.PreStart,
                        WorkingDirectory = Path.GetFullPath(service.WorkingDirectory!, configDirectory),
                        UseShellExecute = false
                    };
                    using var process = Process.Start(startInfo);
                    if (process is not null)
                    {
                        process.WaitForExit();
                        if (process.ExitCode != 0)
                        {
                            report(new(name, ServiceUpdateKind.Failure, $"PreStart failed with exit code {process.ExitCode}."));
                            return false;
                        }
                    }
                }

                var child = StartService(name, service, configDirectory, watch, report, host);
                running.Add(name, child);
                ReleaseProcess(child);
                report(new(name, ServiceUpdateKind.Started, $"Started (PID {child.Process.Id})."));
                if (showMetrics && child.Group.TryReadCpuTime(out TimeSpan cpuTime))
                    child.CpuBaseline = (cpuTime, Stopwatch.GetTimestamp());
                if (service.ReadyUrl is string url)
                {
                    report(new(name, ServiceUpdateKind.WaitingForReady, $"Waiting for {url}"));
                    child.Probe = ProbeAsync(name, url, report, child.LatencyHistogram, child.ProbeLifetime.Token);
                }
                return true;
            }
            catch (Exception exception) when (
                exception is Win32Exception or InvalidOperationException or ArgumentException or IOException)
            {
                report(new(name, ServiceUpdateKind.Failure, $"Could not start. {exception.Message}"));
                return false;
            }
        }

        async Task ApplyRequestAsync(ServiceRequest request)
        {
            var targets = request.Service is null ? services.Keys.ToArray() : [request.Service];
            if (request.Action == ServiceAction.Build)
            {
                await StartBuildAsync(targets, request.ApprovedStops);
                return;
            }

            if (!build.IsCompleted && targets.Any(building.Contains))
            {
                report(new(null, ServiceUpdateKind.ErrorOutput, "Wait for the build to finish before starting or restarting its services."));
                return;
            }

            var selected = targets.Where(running.ContainsKey).Select(name => running[name]).ToArray();
            var startAfterStop = request.Action == ServiceAction.Restart
                || selected.All(service => service.Process.HasExited);

            await StopAsync(selected, report);
            foreach (var service in selected)
            {
                RemoveStopped(service);
            }

            if (startAfterStop)
            {
                foreach (var name in targets.Where(services.ContainsKey))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!running.ContainsKey(name))
                    {
                        Start(name);
                    }
                }
            }
        }

        async Task StartBuildAsync(string[] targets, IReadOnlyCollection<string>? approvedStops)
        {
            if (!build.IsCompleted)
            {
                report(new(null, ServiceUpdateKind.ErrorOutput, "A build is already running."));
                return;
            }
            await build;

            var commands = new Dictionary<string, ServiceConfig>();
            foreach (var name in targets)
            {
                if (services.TryGetValue(name, out var service) && ServiceBuild.Resolve(service!, configDirectory) is { } command)
                    commands.Add(name, command);
                else
                    report(new(null, ServiceUpdateKind.ErrorOutput, $"[{name}] No build command found. .NET uses dotnet build and npm projects need a build script."));
            }
            if (commands.Count == 0)
                return;

            var selected = commands.Keys.Where(running.ContainsKey).Select(name => running[name]).ToArray();
            var active = selected.Where(IsRunning).ToArray();
            if (active.Any(service => approvedStops?.Contains(service.Name) != true))
            {
                var names = string.Join(", ", active.Select(service => service.Name));
                report(new(null, ServiceUpdateKind.ErrorOutput, $"Stop {names} before building, then retry the build."));
                return;
            }

            await StopAsync(selected, report);
            if (selected.Any(IsRunning))
            {
                report(new(null, ServiceUpdateKind.ErrorOutput, "Build canceled because a service could not finish stopping."));
                return;
            }

            foreach (var service in selected)
                RemoveStopped(service);

            cancellationToken.ThrowIfCancellationRequested();
            building = commands.Keys.ToArray();
            build = RunBuildsAsync(commands, configDirectory, report, host, requestsLifetime.Token);
        }

        void RemoveStopped(RunningService service)
        {
            if (service.Process.HasExited)
            {
                running.Remove(service.Name);
                service.Dispose();
            }
        }
    }

    private static bool IsRunning(RunningService service) => !service.Process.HasExited || service.Group.IsActive();

    private static void ReleaseProcess(RunningService service)
    {
        service.Process.StandardInput.BaseStream.WriteByte(1);
        service.Process.StandardInput.Close();
        service.Process.BeginOutputReadLine();
        service.Process.BeginErrorReadLine();
    }

    private static async Task RunBuildsAsync(
        Dictionary<string, ServiceConfig> commands, string configDirectory, Action<ServiceUpdate> report,
        string host, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var (name, config) in commands)
            {
                cancellationToken.ThrowIfCancellationRequested();
                report(new(null, ServiceUpdateKind.Notice, $"[{name}] Running {Path.GetFileName(config.Command)} {string.Join(' ', config.Args!)}"));
                RunningService? process = null;
                ServiceUpdate result;
                try
                {
                    process = StartService(name, config, configDirectory, false,
                        update => report(new(null, update.Kind, $"[{name}] {update.Message}") { BuildService = name }),
                        host);
                    ReleaseProcess(process);
                    var code = await process.ExitCode.WaitAsync(cancellationToken);
                    await process.Process.WaitForExitAsync(cancellationToken);
                    result = code == 0
                        ? new(null, ServiceUpdateKind.Ready, $"[{name}] Build succeeded.")
                        : new(null, ServiceUpdateKind.Failure, $"[{name}] Build failed (exit code {code}).");
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or ArgumentException or IOException)
                {
                    result = new(null, ServiceUpdateKind.Failure, $"[{name}] Could not build. {error.Message}");
                }
                finally
                {
                    if (process is not null)
                    {
                        using (process)
                            await StopAsync([process], update =>
                            {
                                if (update.Kind == ServiceUpdateKind.Failure)
                                    report(new(null, update.Kind, $"[{name}] {update.Message}"));
                            });
                    }
                }
                report(result with { BuildService = name });
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            report(new(null, ServiceUpdateKind.Notice, "Build canceled."));
        }
    }

    private static RunningService StartService(
        string name,
        ServiceConfig service,
        string configDirectory,
        bool watch,
        Action<ServiceUpdate> report,
        string serviceHostAssembly)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = service.Command!,
            WorkingDirectory = Path.GetFullPath(service.WorkingDirectory!, configDirectory),
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        if (OperatingSystem.IsWindows())
        {
            // startInfo.CreateNewProcessGroup = true; // Available in .NET 9+
        }

        if (OperatingSystem.IsWindows() && string.Equals(service.Command, "npm", StringComparison.OrdinalIgnoreCase))
        {
            // The standard Windows Node installer provides npm as a batch file.
            // Start its JavaScript entry point directly to avoid shell parsing.
            var (node, npmCli) = FindWindowsNpm();
            startInfo.FileName = node;
            startInfo.ArgumentList.Add(npmCli);
        }

        foreach (var argument in DotNetLaunch.GetArguments(service, watch))
        {
            startInfo.ArgumentList.Add(argument!);
        }

        if (service.Env is not null)
        {
            foreach (var (envKey, envVal) in service.Env)
            {
                if (envKey is not null && envVal is not null)
                {
                    startInfo.EnvironmentVariables[envKey] = envVal;
                }
            }
        }

        ServiceProcessGroup.Prepare(startInfo, serviceHostAssembly);
        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var portConflictReported = 0;

        void ReportOutput(ServiceUpdateKind kind, string? line)
        {
            if (line is null) return;
            report(new(name, kind, line));
            if (Volatile.Read(ref portConflictReported) != 0) return;

            var conflict = PortConflict.Match(line);
            if (conflict.Success && Interlocked.Exchange(ref portConflictReported, 1) == 0)
            {
                var port = conflict.Groups["port"].Value;
                report(new(name, ServiceUpdateKind.ErrorOutput,
                    $"Port {port} is already in use. Stop the process using it or configure a different port for {name}."));
            }
        }

        process.Exited += (_, _) =>
        {
            try
            {
                exit.TrySetResult(process.ExitCode);
            }
            catch (InvalidOperationException)
            {
                // Cleanup may dispose the handle while an exit notification is pending.
                exit.TrySetCanceled();
            }
        };
        process.OutputDataReceived += (_, args) => ReportOutput(ServiceUpdateKind.Output, args.Data);
        process.ErrorDataReceived += (_, args) => ReportOutput(ServiceUpdateKind.ErrorOutput, args.Data);

        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException("The process did not start.");
            }

            return new RunningService(name, process, exit.Task, new ServiceProcessGroup(process), service.PostStop, Path.GetFullPath(service.WorkingDirectory!, configDirectory));
        }
        catch
        {
            try { process.StandardInput.Close(); } catch (InvalidOperationException) { }
            process.Dispose();
            throw;
        }
    }

    internal static (string Node, string NpmCli) FindWindowsNpm()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var entry in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = entry.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(directory))
            {
                continue;
            }

            var node = Path.Combine(directory, "node.exe");
            var npmCli = Path.Combine(directory, "node_modules", "npm", "bin", "npm-cli.js");
            if (File.Exists(node) && File.Exists(npmCli))
            {
                return (node, npmCli);
            }
        }

        throw new InvalidOperationException(
            "Could not locate npm alongside node.exe. Add your Node.js installation folder to PATH.");
    }

    private static async Task ProbeAsync(string name, string url, Action<ServiceUpdate> report, LatencyHistogram histogram, CancellationToken token)
    {
        try
        {
            while (true)
            {
                try
                {
                    var sw = Stopwatch.StartNew();
                    using var response = await ProbeClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
                    sw.Stop();

                    histogram.Add(sw.Elapsed.TotalMilliseconds);
                    report(new(name, ServiceUpdateKind.ProbeLatency, $"Latency: {sw.Elapsed.TotalMilliseconds:F0}ms") { LatencyMs = sw.Elapsed.TotalMilliseconds });

                    if (response.IsSuccessStatusCode)
                    {
                        var stats = histogram.GetStats();
                        report(new(name, ServiceUpdateKind.ProbeStats,
                            $"Latency stats: min {stats.Min:F0}ms, max {stats.Max:F0}ms, avg {stats.Average:F0}ms, count {stats.Count}")
                        {
                            MinLatency = stats.Min,
                            MaxLatency = stats.Max,
                            AverageLatency = stats.Average,
                            LatencyCount = stats.Count
                        });
                        report(new(name, ServiceUpdateKind.Ready, $"Ready at {url}"));
                        return;
                    }
                }
                catch (HttpRequestException) { }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                await Task.Delay(500, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private static async Task StopAsync(IReadOnlyList<RunningService> running, Action<ServiceUpdate> report)
    {
        foreach (var service in running)
        {
            service.ProbeLifetime.Cancel();
            if (service.Group.IsActive() || !service.Process.HasExited)
            {
                report(new(service.Name, ServiceUpdateKind.Stopping, "Stopping..."));
                service.Group.RequestStop();
            }
        }
        await Task.WhenAll(running.Select(service => service.Probe));
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < ShutdownTimeout && running.Any(service => !service.Process.HasExited || service.Group.IsActive()))
            await Task.Delay(50);

        foreach (var service in running)
        {
            try
            {
                // Keep control of descendants even when their original parent has already exited.
                if (service.Group.IsActive()) service.Group.ForceStop();
                if (!service.Process.HasExited) service.Process.Kill(entireProcessTree: true);
                await service.Process.WaitForExitAsync().WaitAsync(ShutdownTimeout);
                report(new(service.Name, ServiceUpdateKind.Stopped, "Stopped."));

                if (!string.IsNullOrWhiteSpace(service.PostStop))
                {
                    report(new(service.Name, ServiceUpdateKind.Notice, $"Running PostStop: {service.PostStop}"));
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = service.PostStop,
                        WorkingDirectory = service.WorkingDirectory,
                        UseShellExecute = false
                    };
                    using var process = Process.Start(startInfo);
                    process?.WaitForExit();
                }
            }
            catch (Exception ex) when (ex is Win32Exception or TimeoutException or InvalidOperationException or AggregateException)
            {
                report(new(service.Name, ServiceUpdateKind.Failure, $"Could not finish shutdown. {ex.Message}"));
            }
        }
    }

    private sealed record RunningService(string Name, Process Process, Task<int> ExitCode, ServiceProcessGroup Group, string? PostStop, string WorkingDirectory) : IDisposable
    {
        public CancellationTokenSource ProbeLifetime { get; } = new();
        public Task Probe { get; set; } = Task.CompletedTask;
        public (TimeSpan CpuTime, long Timestamp)? CpuBaseline { get; set; }
        public LatencyHistogram LatencyHistogram { get; } = new();

        public void Dispose()
        {
            Group.Dispose();
            Process.Dispose();
            ProbeLifetime.Dispose();
        }
    }
}
