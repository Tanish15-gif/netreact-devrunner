using NetReact.DevRunner.Core;

namespace NetReact.DevRunner.Infrastructure;

public static class WorkflowRunner
{
    public static async Task<int> RunAsync(
        WorkflowConfig workflow,
        string configDirectory,
        Action<string> report,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(report);
        var tasks = workflow.Tasks ?? throw new ArgumentException("Workflow has no tasks.", nameof(workflow));
        if (tasks.Count == 0) throw new ArgumentException("Workflow has no tasks.", nameof(workflow));

        var completed = new HashSet<string>(StringComparer.Ordinal);
        while (completed.Count != tasks.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ready = tasks
                .Where(entry => !completed.Contains(entry.Key)
                    && entry.Value?.DependsOn?.All(completed.Contains) != false)
                .ToArray();
            if (ready.Length == 0)
                throw new InvalidDataException("Workflow has unresolved dependencies or a dependency cycle.");

            var results = await Task.WhenAll(ready.Select(async entry =>
            {
                var task = entry.Value ?? throw new InvalidDataException($"Workflow task '{entry.Key}' is null.");
                if (string.IsNullOrWhiteSpace(task.Command))
                    throw new InvalidDataException($"Workflow task '{entry.Key}' has no command.");
                var exitCode = await TaskProcessRunner.RunAsync(
                    entry.Key, task.Command, task.Args, task.WorkingDirectory,
                    configDirectory, report, cancellationToken);
                return (entry.Key, exitCode);
            }));

            foreach (var result in results)
            {
                if (result.exitCode != 0)
                {
                    report($"Workflow task '{result.Key}' failed with exit code {result.exitCode}; dependent tasks were not started.");
                    return result.exitCode;
                }
                completed.Add(result.Key);
            }
        }
        return 0;
    }
}
