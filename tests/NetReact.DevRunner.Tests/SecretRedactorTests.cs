using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class SecretRedactorTests
{
    [Fact]
    public void Redact_HappyPath_MasksSecrets()
    {
        var redactor = new SecretRedactor();
        redactor.AddSecret("supersecret");
        redactor.AddSecret("token123");

        var input = "Connecting with token123 using supersecret password.";
        var result = redactor.Redact(input);

        Assert.Equal("Connecting with ***REDACTED*** using ***REDACTED*** password.", result);
    }

    [Fact]
    public void Redact_ShortSecret_Ignored()
    {
        var redactor = new SecretRedactor();
        redactor.AddSecret("ab"); // Too short (< 3 chars)

        var input = "ab should not be redacted";
        var result = redactor.Redact(input);

        Assert.Equal(input, result);
    }

    [Fact]
    public void Redact_NullOrEmptyInput_ReturnsEmptyOrNull()
    {
        var redactor = new SecretRedactor();
        Assert.Equal(string.Empty, redactor.Redact(null));
        Assert.Equal(string.Empty, redactor.Redact(string.Empty));
    }

    [Fact]
    public void Redact_NullOrEmptySecret_Ignored()
    {
        var redactor = new SecretRedactor();
        redactor.AddSecret(null);
        redactor.AddSecret("");

        Assert.Equal("test", redactor.Redact("test"));
    }

    [Fact]
    public void Redact_RaceConditions_ConcurrentRedaction()
    {
        var redactor = new SecretRedactor();
        redactor.AddSecret("secret-abc");

        Parallel.For(0, 200, i =>
        {
            redactor.AddSecret($"dyn-secret-{i}");
            var output = redactor.Redact($"Log message with secret-abc and dyn-secret-{i}");
            Assert.Contains("***REDACTED***", output);
        });
    }
}
