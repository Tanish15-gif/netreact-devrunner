namespace NetReact.DevRunner.Infrastructure;

public interface ISecretStore
{
    void SetSecret(string key, string value);
    string? GetSecret(string key);
}
