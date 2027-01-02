using System.Text.RegularExpressions;

namespace NetReact.DevRunner.Infrastructure;

public sealed class SecretRedactor
{
    private static readonly Regex[] KnownSecretPatterns =
    [
        new(@"(?i)\bBearer\s+[A-Za-z0-9._~+\/=-]+", RegexOptions.Compiled),
        new(@"(?i)\b(?:api[_-]?key|token|secret|password|pwd)\s*[:=]\s*[^\s,""']+", RegexOptions.Compiled),
        new(@"(?i)(?:Server|Data Source|AccountKey|Password|User ID|UserName)\s*=\s*[^;\r\n]+", RegexOptions.Compiled),
        new(@"(?i)(?:mongodb(?:\+srv)?|postgres(?:ql)?|mysql|redis|amqps?|sqlserver)://[^\s]+", RegexOptions.Compiled),
        new(@"(?i)\b(?:sk|pk|rk)_(?:live|test)_[A-Za-z0-9]+", RegexOptions.Compiled)
    ];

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
        foreach (var pattern in KnownSecretPatterns)
        {
            result = pattern.Replace(result, "***REDACTED***");
        }
        return result;
    }
}
