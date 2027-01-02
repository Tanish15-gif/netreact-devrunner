using Cronos;
using NetReact.DevRunner.Core;

namespace NetReact.DevRunner.Infrastructure;

public static class ScheduledTaskRunner
{
    public static Task RunAsync(
        IReadOnlyDictionary<string, ScheduledTaskConfig?> schedule,
        string configDirectory,
        Action<string> report,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(report);
        return Task.WhenAll(schedule.Select(entry => RunEntryAsync(
            entry.Key, entry.Value, configDirectory, report, cancellationToken)));
    }

    private static async Task RunEntryAsync(
        string name,
        ScheduledTaskConfig? task,
        string configDirectory,
        Action<string> report,
        CancellationToken cancellationToken)
    {
        if (task is null || string.IsNullOrWhiteSpace(task.Cron) || string.IsNullOrWhiteSpace(task.Command))
            throw new InvalidDataException($"Scheduled task '{name}' is incomplete.");
        var expression = CronExpression.Parse(task.Cron);

        while (!cancellationToken.IsCancellationRequested)
        {
            var next = expression.GetNextOccurrence(DateTimeOffset.UtcNow, TimeZoneInfo.Local);
            if (next is null) throw new InvalidDataException($"Scheduled task '{name}' has no next occurrence.");
            var delay = next.Value - DateTimeOffset.UtcNow;
            await Task.Delay(delay > TimeSpan.Zero ? delay : TimeSpan.Zero, cancellationToken);
            try
            {
                report($"Scheduled task '{name}' started.");
                var exitCode = await TaskProcessRunner.RunAsync(
                    name, task.Command, task.Args, task.WorkingDirectory,
                    configDirectory, report, cancellationToken);
                if (exitCode != 0)
                    report($"Scheduled task '{name}' failed with exit code {exitCode}.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
        }
    }
}
