namespace NetReact.DevRunner.Core;

public sealed class SecretResolver
{
    private readonly Dictionary<string, string> _secrets;
    private readonly ReaderWriterLockSlim _lock = new();

    public SecretResolver(IDictionary<string, string>? initialSecrets = null)
    {
        _secrets = initialSecrets is not null ? new Dictionary<string, string>(initialSecrets) : new Dictionary<string, string>();
    }

    public void SetSecret(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        _lock.EnterWriteLock();
        try
        {
            _secrets[key] = value;
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    public string? Resolve(string? secretReference)
    {
        if (string.IsNullOrEmpty(secretReference))
        {
            return secretReference;
        }

        if (secretReference.StartsWith("secret:", StringComparison.OrdinalIgnoreCase))
        {
            var key = secretReference[7..];
            _lock.EnterReadLock();
            try
            {
                return _secrets.TryGetValue(key, out var val) ? val : null;
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }

        return secretReference;
    }

    public void ResolveConfig(DevRunnerConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (config.Services is null) return;

        foreach (var service in config.Services.Values)
        {
            if (service?.Env is null) continue;
            var keys = service.Env.Keys.ToList();
            foreach (var key in keys)
            {
                var val = service.Env[key];
                if (val is not null && val.StartsWith("secret:", StringComparison.OrdinalIgnoreCase))
                {
                    service.Env[key] = Resolve(val);
                }
            }
        }
    }
}
