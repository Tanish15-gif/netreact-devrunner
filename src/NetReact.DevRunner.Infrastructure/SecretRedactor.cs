namespace NetReact.DevRunner.Infrastructure;

public sealed class SecretRedactor
{
    private readonly HashSet<string> _secrets = new(StringComparer.Ordinal);
    private readonly ReaderWriterLockSlim _lock = new();

    public void AddSecret(string? secret)
    {
        if (string.IsNullOrEmpty(secret) || secret.Length < 3) return;
        _lock.EnterWriteLock();
        try
        {
            _secrets.Add(secret);
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    public string Redact(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input ?? string.Empty;
        }

        List<string> snapshot;
        _lock.EnterReadLock();
        try
        {
            snapshot = _secrets.Where(s => !string.IsNullOrEmpty(s)).OrderByDescending(s => s.Length).ToList();
        }
        finally
        {
            _lock.ExitReadLock();
        }

        var result = input;
        foreach (var secret in snapshot)
        {
            result = result.Replace(secret, "***REDACTED***", StringComparison.Ordinal);
        }
        return result;
    }
}
