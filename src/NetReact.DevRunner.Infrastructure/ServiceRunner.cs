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
        // Only services waiting for a dependency are eligible for polling.
        var waitingForDependencies = new HashSet<string>(StringComparer.Ordinal);
        var restartAttempts = new Dictionary<string, int>();
        var allocatedPorts = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        bool showMetrics = true;
        using var requestsLifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var controlRequests = Channel.CreateUnbounded<ServiceRequest>();
        using var controlLifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        string statusSnapshot = "DevRunner is running.";
        var controlServer = RunControlServerAsync();
        var host = serviceHostAssembly ?? System.Reflection.Assembly.GetEntryAssembly()!.Location;
        var build = Task.CompletedTask;
        string[] building = [];

        async Task<bool> DependenciesHealthyAsync(string name)
        {
            if (!services.TryGetValue(name, out var service) || service?.DependsOn is null)
                return true;
            foreach (var (dependency, condition) in service.DependsOn)
            {
                if (!running.TryGetValue(dependency, out var runningDependency))
                    return false;
                if (condition is null || condition.Equals("healthy", StringComparison.OrdinalIgnoreCase))
                {
                    if (!IsRunning(runningDependency))
                        return false;
                    if (services[dependency]?.ReadyUrl is not null && !runningDependency.Ready)
                        return false;
                }
                else if (condition.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase)
                    || condition.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
                {
                    var endpoint = condition.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase)
                        ? condition["tcp://".Length..]
                        : condition["tcp:".Length..];
                    var separator = endpoint.LastIndexOf(':');
                    if (separator <= 0
                        || !int.TryParse(endpoint[(separator + 1)..], out var port)
                        || port is < 1 or > 65535)
                        return false;
                    using var tcp = new System.Net.Sockets.TcpClient();
                    try
                    {
                        await tcp.ConnectAsync(endpoint[..separator], port).WaitAsync(TimeSpan.FromSeconds(1), requestsLifetime.Token);
                        if (!tcp.Connected) return false;
                    }
                    catch (Exception exception) when (
                        exception is System.Net.Sockets.SocketException
                        or TimeoutException
                        or OperationCanceledException)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        try
        {
            foreach (var name in services.Keys)
            {
                if (!await StartWhenReadyAsync(name) && requests is null)
                {
                    return 1;
                }
            }

            var pendingRequest = requests?.ReadAsync(requestsLifetime.Token).AsTask();
            var pendingControlRequest = controlRequests.Reader.ReadAsync(controlLifetime.Token).AsTask();
            Task? pendingSample = null;
            Task? pendingDependencyCheck = null;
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
                pending.Add(pendingControlRequest);

                if (waitingForDependencies.Count > 0)
                {
                    pendingDependencyCheck ??= Task.Delay(500, requestsLifetime.Token);
                    pending.Add(pendingDependencyCheck);
                }

                var completed = await Task.WhenAny(pending).WaitAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                if (completed == pendingSample)
                {
                    var thresholdTargets = SampleMetrics();
                    pendingSample = null;
                    if (thresholdTargets.Count > 0)
                    {
                        var targets = thresholdTargets
                            .Where(running.ContainsKey)
                            .Select(name => running[name])
                            .ToArray();
                        await StopAsync(targets, report);
                        foreach (var target in targets)
                            RemoveStopped(target);
                        foreach (var target in thresholdTargets)
                        {
                            if (services.ContainsKey(target) && !running.ContainsKey(target))
                                await StartWhenReadyAsync(target);
                        }
                    }
                    continue;
                }

                if (completed == pendingDependencyCheck)
                {
                    pendingDependencyCheck = null;
                    foreach (var name in waitingForDependencies.ToArray())
                    {
                        if (!await StartWhenReadyAsync(name) && requests is null)
                            return 1;
                    }
                    continue;
                }

                if (pendingRequest is not null && completed == pendingRequest)
                {
                    var request = await pendingRequest;
                    await ApplyRequestAsync(request);
                    pendingRequest = requests!.ReadAsync(requestsLifetime.Token).AsTask();
                    continue;
                }

                if (completed == pendingControlRequest)
                {
                    await ApplyRequestAsync(await pendingControlRequest);
                    pendingControlRequest = controlRequests.Reader.ReadAsync(controlLifetime.Token).AsTask();
                    continue;
                }

                var exited = running.Values.First(service => service.ExitCode == completed);
                var code = await exited.ExitCode;
                // StopServiceAsync emits Stopped once cleanup is complete.
                var outcome = code == 0 ? ServiceUpdateKind.Notice : ServiceUpdateKind.Failure;
                if (requests is null)
                {
                    var plainExitedConfig = services[exited.Name];
                    if (plainExitedConfig?.RestartPolicy == true && code != 0)
                    {
                        restartAttempts.TryGetValue(exited.Name, out var attempt);
                        var delay = RestartBackoff.Calculate(
                            attempt,
                            plainExitedConfig.RestartInitialDelayMs ?? 1000,
                            plainExitedConfig.RestartMaxDelayMs ?? 30000,
                            plainExitedConfig.RestartJitterRatio ?? 0.2);
                        restartAttempts[exited.Name] = attempt + 1;
                        report(new(exited.Name, ServiceUpdateKind.Notice,
                            $"Auto-restarting in {delay.TotalMilliseconds:F0}ms."));
                        await Task.Delay(delay, requestsLifetime.Token);
                        running.Remove(exited.Name);
                        exited.Dispose();
                        if (await StartWhenReadyAsync(exited.Name))
                            continue;
                    }
                    report(new(exited.Name, outcome,
                        $"Exited with code {code}. Stopping the other services."));
                    return code;
                }
                    await StopAsync([exited], report);
                    RemoveStopped(exited);
                    var exitedConfig = services[exited.Name];
                    if (exitedConfig?.RestartPolicy == true && code != 0)
                    {
                        restartAttempts.TryGetValue(exited.Name, out var attempt);
                        var delay = RestartBackoff.Calculate(
                            attempt,
                            exitedConfig.RestartInitialDelayMs ?? 1000,
                            exitedConfig.RestartMaxDelayMs ?? 30000,
                            exitedConfig.RestartJitterRatio ?? 0.2);
                        restartAttempts[exited.Name] = attempt + 1;
                        report(new(exited.Name, ServiceUpdateKind.Notice,
                            $"Auto-restarting in {delay.TotalMilliseconds:F0}ms."));
                        await Task.Delay(delay, requestsLifetime.Token);
                        if (!running.ContainsKey(exited.Name))
                            await StartWhenReadyAsync(exited.Name);
                    }
                    else
                    {
                        report(new(exited.Name, outcome,
                            $"Exited with code {code}. Ctrl+D starts this service again."));
                    }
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
            controlLifetime.Cancel();
            try
            {
                await Task.WhenAll(build, StopAsync(running.Values.ToArray(), report));
                try { await controlServer; }
                catch (OperationCanceledException) when (controlLifetime.IsCancellationRequested) { }
            }
            finally
            {
                foreach (var service in running.Values)
                {
                    service.Dispose();
                }
            }
        }

        List<string> SampleMetrics()
        {
            var thresholdTargets = new List<string>();
            foreach (var service in running.Values)
            {
                var cpu = SampleCpu(service);
                var mem = service.Group.ReadWorkingSetBytes();
                report(new(service.Name, ServiceUpdateKind.Metrics, "")
                {
                    CpuPercent = cpu,
                    MemoryBytes = mem
                });
                if (cpu.HasValue) OtelExporter.RecordCpu(service.Name, cpu.Value);
                if (mem.HasValue) OtelExporter.RecordMemory(service.Name, mem.Value);

                var thresholdConfig = services[service.Name];
                var windowSeconds = thresholdConfig?.ThresholdWindowSeconds ?? 60;
                var minSamples = thresholdConfig?.ThresholdMinSamples ?? 3;
                var now = DateTime.UtcNow;
                service.ThresholdSamples.Enqueue((now, cpu, mem));
                while (service.ThresholdSamples.TryPeek(out var oldest)
                    && now - oldest.Timestamp > TimeSpan.FromSeconds(windowSeconds))
                {
                    service.ThresholdSamples.Dequeue();
                }

                if (cpu != null && ThresholdChecker.IsHighCpu(
                    cpu.Value,
                    services[service.Name]?.CpuThresholdPercent))
                {
                    report(new(service.Name, ServiceUpdateKind.Alert, $"High CPU usage: {cpu:F0}%"));
                }

                if (mem.HasValue && ThresholdChecker.IsHighMemory(
                    mem.Value,
                    services[service.Name]?.MemoryThresholdBytes))
                {
                    report(new(service.Name, ServiceUpdateKind.Alert, $"High Memory usage: {mem.Value / 1024 / 1024}MB"));
                }

                if (thresholdConfig?.AutoRestartOnThreshold == true
                    && IsThresholdSustained(service, thresholdConfig, minSamples))
                {
                    thresholdTargets.Add(service.Name);
                }
            }
            return thresholdTargets;
        }

        bool IsThresholdSustained(RunningService service, ServiceConfig? config, int minSamples)
        {
            if (config is null || service.ThresholdSamples.Count < minSamples)
                return false;

            var samples = service.ThresholdSamples.ToArray();
            var cpuExceeded = config.CpuThresholdPercent is double cpuThreshold
                && samples.All(sample => sample.Cpu is double cpu && cpu > cpuThreshold);
            var memoryExceeded = config.MemoryThresholdBytes is long memoryThreshold
                && samples.All(sample => sample.Memory is long memory && memory > memoryThreshold);
            return cpuExceeded || memoryExceeded;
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

        async Task<bool> StartWhenReadyAsync(string name)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await DependenciesHealthyAsync(name))
            {
                if (waitingForDependencies.Add(name))
                    report(new(name, ServiceUpdateKind.WaitingForReady, "Waiting for dependencies to become healthy."));
                return true;
            }

            waitingForDependencies.Remove(name);
            using var activity = OtelExporter.StartServiceActivity(name, "start");
            report(new(name, ServiceUpdateKind.Starting, "Starting..."));
            try
            {
                var service = services[name]!;
                var environment = service.Env is null
                    ? new Dictionary<string, string?>()
                    : new Dictionary<string, string?>(service.Env);
                allocatedPorts.TryGetValue(name, out var previousPorts);
                var servicePorts = new Dictionary<string, int>(StringComparer.Ordinal);
                if (service.PortBindings is not null)
                {
                    var reservedPorts = allocatedPorts.Values
                        .SelectMany(bindings => bindings.Values)
                        .ToHashSet();
                    foreach (var (variable, preferredPort) in service.PortBindings)
                    {
                        var port = previousPorts is not null
                            && previousPorts.TryGetValue(variable, out var previousPort)
                            && PortAllocator.IsAvailable(previousPort)
                                ? previousPort
                                : PortAllocator.Allocate(preferredPort, reservedPorts);
                        reservedPorts.Add(port);
                        servicePorts[variable] = port;
                        environment[variable] = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                }
                allocatedPorts[name] = servicePorts;
                foreach (var key in environment.Keys.ToArray())
                {
                    if (environment[key] is string value)
                        environment[key] = PortAllocator.ResolveReferences(value, allocatedPorts);
                }
                if (!string.IsNullOrWhiteSpace(service.PreStart))
                {
                    report(new(name, ServiceUpdateKind.Notice, $"Running PreStart: {service.PreStart}"));
                    var directory = Path.GetFullPath(service.WorkingDirectory!, configDirectory);
                    var exitCode = RunHook(service.PreStart, directory, name, report);
                    if (exitCode != 0)
                    {
                        activity?.SetStatus(ActivityStatusCode.Error);
                        report(new(name, ServiceUpdateKind.Failure, $"PreStart failed with exit code {exitCode}."));
                        return false;
                    }
                }

                var child = StartService(name, service, configDirectory, watch, report, host, environment);
                running.Add(name, child);
                UpdateStatusSnapshot();
                ReleaseProcess(child);
                report(new(name, ServiceUpdateKind.Started, $"Started (PID {child.Process.Id})."));
                if (showMetrics && child.Group.TryReadCpuTime(out TimeSpan cpuTime))
                    child.CpuBaseline = (cpuTime, Stopwatch.GetTimestamp());
                if (service.ReadyUrl is string url)
                {
                    report(new(name, ServiceUpdateKind.WaitingForReady, $"Waiting for {url}"));
                    child.Probe = ProbeAsync(
                        name,
                        url,
                        report,
                        child.LatencyHistogram,
                        child.ProbeLifetime.Token,
                        service.TraceHeader,
                        () => child.Ready = true);
                }
                return true;
            }
            catch (Exception exception) when (
                exception is Win32Exception or InvalidOperationException or ArgumentException or IOException)
            {
                activity?.SetStatus(ActivityStatusCode.Error);
                allocatedPorts.Remove(name);
                report(new(name, ServiceUpdateKind.Failure, $"Could not start. {exception.Message}"));
                return false;
            }
        }

        async Task ApplyRequestAsync(ServiceRequest request)
        {
            var targets = request.Service is null ? services.Keys.ToArray() : [request.Service];
            var selected = targets.Where(running.ContainsKey).Select(name => running[name]).ToArray();
            var action = request.Action;
            if (action == ServiceAction.Toggle)
            {
                action = selected.Any(IsRunning) || targets.Any(waitingForDependencies.Contains)
                    ? ServiceAction.Stop
                    : ServiceAction.Start;
            }
            var role = Environment.GetEnvironmentVariable("NETREACT_USER_ROLE");
            var policy = new LocalPolicyStore();
            var permission = action switch
            {
                ServiceAction.Restart => "restart",
                ServiceAction.Start => "start",
                _ => "stop"
            };
            if (policy.Rules.Count > 0
                && !policy.IsAllowed(role, permission))
            {
                report(new(request.Service, ServiceUpdateKind.Failure,
                    $"User role '{role ?? "none"}' is not authorized to {permission} the requested service."));
                return;
            }
            foreach (var target in targets)
            {
                if (services.TryGetValue(target, out var restrictedService)
                    && restrictedService?.AllowedRoles is { Count: > 0 } allowedRoles
                    && (string.IsNullOrWhiteSpace(role) || !allowedRoles.Contains(role)))
                {
                    report(new(target, ServiceUpdateKind.Failure,
                        $"User role '{role ?? "none"}' is not authorized to {permission} service '{target}'."));
                    return;
                }
            }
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

            if (action != ServiceAction.Start)
            {
                CancelPendingStarts(targets);
                await StopAsync(selected, report);
                foreach (var service in selected)
                    RemoveStopped(service);
            }

            if (action is ServiceAction.Start or ServiceAction.Restart)
            {
                foreach (var name in targets.Where(services.ContainsKey))
                {
                    if (!running.ContainsKey(name))
                        await StartWhenReadyAsync(name);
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
            CancelPendingStarts(commands.Keys);
            building = commands.Keys.ToArray();
            build = RunBuildsAsync(commands, configDirectory, report, host, requestsLifetime.Token);
        }

        void CancelPendingStarts(IEnumerable<string> names)
        {
            foreach (var name in names)
            {
                if (waitingForDependencies.Remove(name))
                    report(new(name, ServiceUpdateKind.Stopped, "Canceled pending start."));
            }
        }

        void RemoveStopped(RunningService service)
        {
            if (service.Process.HasExited)
            {
                running.Remove(service.Name);
                service.Dispose();
                UpdateStatusSnapshot();
            }
        }

        void UpdateStatusSnapshot()
        {
            Volatile.Write(ref statusSnapshot, running.Count == 0
                ? "No services are currently running."
                : $"Running services: {string.Join(", ", running.Keys)}");
        }

        async Task RunControlServerAsync()
        {
            try
            {
                await LocalControlServer.RunAsync(
                    configDirectory,
                    controlRequests.Writer,
                    () => Volatile.Read(ref statusSnapshot),
                    controlLifetime.Token,
                    services.Keys.ToArray());
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                report(new(null, ServiceUpdateKind.ErrorOutput,
                    $"Local control is unavailable: {exception.Message}"));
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
        string serviceHostAssembly,
        IReadOnlyDictionary<string, string?>? environmentOverrides = null)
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

        // Target Ctrl+Break at this service's helper and its descendants only.
        if (OperatingSystem.IsWindows())
            startInfo.CreateNewProcessGroup = true;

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
        if (environmentOverrides is not null)
        {
            foreach (var (overrideKey, overrideValue) in environmentOverrides)
            {
                if (overrideValue is not null)
                    startInfo.EnvironmentVariables[overrideKey] = overrideValue;
            }
        }

        var redactor = new SecretRedactor();
        if (service.Secrets is not null)
        {
            var store = new SecretStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NetReact"));
            foreach (var (envKey, secretKey) in service.Secrets)
            {
                if (envKey is not null && secretKey is not null)
                {
                    var secretValue = store.GetSecret(secretKey);
                    if (secretValue != null)
                    {
                        startInfo.EnvironmentVariables[envKey] = secretValue;
                        redactor.AddSecret(secretValue);
                    }
                    else
                    {
                        report(new(name, ServiceUpdateKind.ErrorOutput, $"Secret '{secretKey}' not found."));
                    }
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
            line = redactor.Redact(line);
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

            return new RunningService(
                name,
                process,
                exit.Task,
                new ServiceProcessGroup(process),
                service.PostStop,
                Path.GetFullPath(service.WorkingDirectory!, configDirectory),
                service.StopSignal,
                service.StopTimeout);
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

    private static async Task ProbeAsync(
        string name,
        string url,
        Action<ServiceUpdate> report,
        LatencyHistogram histogram,
        CancellationToken token,
        string? traceHeader,
        Action? ready)
    {
        try
        {
            while (true)
            {
                try
                {
                    var sw = Stopwatch.StartNew();
                    var traceId = Environment.GetEnvironmentVariable("NETREACT_TRACE_ID");
                    if (string.IsNullOrWhiteSpace(traceId))
                        traceId = Guid.NewGuid().ToString();
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    var headerName = string.IsNullOrWhiteSpace(traceHeader) ? "X-Trace-Id" : traceHeader;
                    request.Headers.Add(headerName, traceId);
                    using var response = await ProbeClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
                    sw.Stop();

                    histogram.Add(sw.Elapsed.TotalMilliseconds);
                    OtelExporter.RecordProbeLatency(name, sw.Elapsed.TotalMilliseconds);
                    report(new(name, ServiceUpdateKind.ProbeLatency, $"Latency: {sw.Elapsed.TotalMilliseconds:F0}ms") { LatencyMs = sw.Elapsed.TotalMilliseconds, TraceId = traceId });

                    if (response.IsSuccessStatusCode)
                    {
                        var stats = histogram.GetStats();
                        var percentiles = histogram.GetPercentiles();
                        report(new(name, ServiceUpdateKind.ProbeStats,
                            $"Latency stats: min {stats.Min:F0}ms, p95 {percentiles.P95:F0}ms, p99 {percentiles.P99:F0}ms, avg {stats.Average:F0}ms")
                        {
                            MinLatency = stats.Min,
                            MaxLatency = stats.Max,
                            AverageLatency = stats.Average,
                            LatencyCount = stats.Count,
                            P95Latency = percentiles.P95,
                            P99Latency = percentiles.P99,
                            TraceId = traceId
                        });
                        report(new(name, ServiceUpdateKind.Ready, $"Ready at {url}"));
                        OtelExporter.RecordServiceStatus(name, "ready");
                        ready?.Invoke();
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

    private static int RunHook(string path, string directory, string name, Action<ServiceUpdate> report)
    {
        using var hook = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = Path.GetFullPath(path, directory),
                WorkingDirectory = directory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        hook.OutputDataReceived += (_, args) =>
        {
            if (args.Data is string line) report(new(name, ServiceUpdateKind.Output, line));
        };
        hook.ErrorDataReceived += (_, args) =>
        {
            if (args.Data is string line) report(new(name, ServiceUpdateKind.ErrorOutput, line));
        };
        hook.Start();
        hook.BeginOutputReadLine();
        hook.BeginErrorReadLine();
        hook.WaitForExit();
        return hook.ExitCode;
    }

    private static Task StopAsync(IReadOnlyList<RunningService> running, Action<ServiceUpdate> report) =>
        Task.WhenAll(running.Select(service => StopServiceAsync(service, report)));

    private static async Task StopServiceAsync(RunningService service, Action<ServiceUpdate> report)
    {
        using var activity = OtelExporter.StartServiceActivity(service.Name, "stop");
        service.ProbeLifetime.Cancel();
        try
        {
            if (IsRunning(service))
            {
                report(new(service.Name, ServiceUpdateKind.Stopping, "Stopping..."));
                service.Group.RequestStop(service.StopSignal);
            }
            await service.Probe;
            var timeout = service.StopTimeout is int milliseconds
                ? TimeSpan.FromMilliseconds(Math.Max(0, milliseconds))
                : ShutdownTimeout;
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed < timeout && IsRunning(service))
                await Task.Delay(50);

            // Keep control of descendants even when their original parent has already exited.
            if (service.Group.IsActive()) service.Group.ForceStop();
            if (!service.Process.HasExited) service.Process.Kill(entireProcessTree: true);
            await service.Process.WaitForExitAsync().WaitAsync(ShutdownTimeout);
            report(new(service.Name, ServiceUpdateKind.Stopped, "Stopped."));
            OtelExporter.RecordServiceStatus(service.Name, "stopped");

            if (!string.IsNullOrWhiteSpace(service.PostStop))
            {
                report(new(service.Name, ServiceUpdateKind.Notice, $"Running PostStop: {service.PostStop}"));
                var exitCode = RunHook(service.PostStop, service.WorkingDirectory, service.Name, report);
                if (exitCode != 0)
                {
                    activity?.SetStatus(ActivityStatusCode.Error);
                    report(new(service.Name, ServiceUpdateKind.Failure, $"PostStop failed with exit code {exitCode}."));
                }
            }
        }
        catch (Exception ex) when (ex is Win32Exception or TimeoutException or InvalidOperationException or AggregateException)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            report(new(service.Name, ServiceUpdateKind.Failure, $"Could not finish shutdown. {ex.Message}"));
        }
    }

    private sealed record RunningService(
        string Name,
        Process Process,
        Task<int> ExitCode,
        ServiceProcessGroup Group,
        string? PostStop,
        string WorkingDirectory,
        string? StopSignal,
        int? StopTimeout) : IDisposable
    {
        public CancellationTokenSource ProbeLifetime { get; } = new();
        public Task Probe { get; set; } = Task.CompletedTask;
        public bool Ready { get; set; }
        public Queue<(DateTime Timestamp, double? Cpu, long? Memory)> ThresholdSamples { get; } = new();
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
