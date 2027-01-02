using System.Diagnostics;
using System.Text;
using NetReact.DevRunner.Core;

namespace NetReact.DevRunner.Infrastructure;

internal static class TaskProcessRunner
{
    public static async Task<int> RunAsync(
        string name,
        string command,
        IReadOnlyList<string?>? arguments,
        string? workingDirectory,
        string configDirectory,
        Action<string> report,
        CancellationToken cancellationToken)
    {
        Validator.ValidateCommand(command);
        if (arguments?.Any(argument => argument is null) == true)
            throw new ArgumentException($"Task '{name}' contains a null argument.");
        if (arguments is not null)
            foreach (var argument in arguments)
                Validator.ValidateArgument(argument!);

        var root = Path.GetFullPath(configDirectory);
        var taskDirectory = Path.GetFullPath(Path.Combine(root, workingDirectory ?? "."));
        var relative = Path.GetRelativePath(root, taskDirectory);
        if (Path.IsPathRooted(relative)
            || relative == ".."
            || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            || relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal)
            || !Directory.Exists(taskDirectory))
            throw new ArgumentException($"Task '{name}' has an invalid workingDirectory.");

        var startInfo = new ProcessStartInfo
        {
            FileName = command,
            WorkingDirectory = taskDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        if (arguments is not null)
            foreach (var argument in arguments) startInfo.ArgumentList.Add(argument!);

        var redactor = new SecretRedactor();
        var secretStorePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "NetReact");
        if (Directory.Exists(secretStorePath))
        {
            var store = new SecretStore(secretStorePath);
            foreach (var file in Directory.GetFiles(secretStorePath, "*.secret"))
            {
                var secret = store.GetSecret(Path.GetFileNameWithoutExtension(file));
                if (secret is not null) redactor.AddSecret(secret);
            }
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start()) throw new InvalidOperationException($"Could not start task '{name}'.");
        var stdout = PumpAsync(process.StandardOutput, name, report, redactor);
        var stderr = PumpAsync(process.StandardError, name, report, redactor);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
        await Task.WhenAll(stdout, stderr);
        return process.ExitCode;
    }

    private static async Task PumpAsync(
        StreamReader reader,
        string name,
        Action<string> report,
        SecretRedactor redactor)
    {
        while (await reader.ReadLineAsync() is { } line)
            report(redactor.Redact($"[{name}] {line}"));
    }
}
