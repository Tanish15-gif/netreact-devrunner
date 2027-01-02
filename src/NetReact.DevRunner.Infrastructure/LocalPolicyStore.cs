using System.Text.Json;

namespace NetReact.DevRunner.Infrastructure;

public sealed class LocalPolicyStore
{
    private readonly string _policyPath;
    private readonly Dictionary<string, HashSet<string>> _rules;

    public LocalPolicyStore(string? policyPath = null)
    {
        _policyPath = policyPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "NetReact",
            "policy.json");
        _rules = Load();
    }

    public IReadOnlyDictionary<string, IReadOnlyCollection<string>> Rules =>
        _rules.ToDictionary(pair => pair.Key, pair => (IReadOnlyCollection<string>)pair.Value.ToArray());

    public void Grant(string role, string action)
    {
        Validate(role, action);
        if (!_rules.TryGetValue(role, out var actions))
        {
            actions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _rules[role] = actions;
        }
        actions.Add(action.ToLowerInvariant());
        Save();
    }

    public void Deny(string role, string action)
    {
        Validate(role, action);
        if (_rules.TryGetValue(role, out var actions))
        {
            actions.Remove(action.ToLowerInvariant());
            if (actions.Count == 0) _rules.Remove(role);
            Save();
        }
    }

    public bool IsAllowed(string? role, string action)
    {
        if (string.IsNullOrWhiteSpace(role)) return false;
        return _rules.TryGetValue(role, out var actions)
            && actions.Contains(action.ToLowerInvariant());
    }

    private Dictionary<string, HashSet<string>> Load()
    {
        if (!File.Exists(_policyPath)) return new(StringComparer.OrdinalIgnoreCase);
        var data = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(
            File.ReadAllText(_policyPath));
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        if (data is null) return result;
        foreach (var (role, actions) in data)
        {
            result[role] = new HashSet<string>(
                actions.Select(action => action.ToLowerInvariant()),
                StringComparer.OrdinalIgnoreCase);
        }
        return result;
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_policyPath)!);
        var data = _rules.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.OrderBy(action => action).ToArray());
        File.WriteAllText(_policyPath, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Validate(string role, string action)
    {
        if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("Role is required.", nameof(role));
        if (action is not ("stop" or "restart" or "wipe" or "start" or "policy"))
            throw new ArgumentException("Action must be start, stop, restart, wipe, or policy.", nameof(action));
    }
}
