using NetReact.DevRunner.Core;
using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public sealed class YamlConfigFileSecurityTests
{
    [Fact]
    public void GetErrors_PathTraversal_ReturnsUnsafeWorkingDirectoryError()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(tempDir);

        try
        {
            var config = new DevRunnerConfig
            {
                Version = 1,
                Services = new Dictionary<string, ServiceConfig?>
                {
                    ["service"] = new ServiceConfig
                    {
                        Command = "dotnet",
                        WorkingDirectory = "../outside"
                    }
                }
            };

            var errors = YamlConfigFile.GetErrors(config, tempDir).ToList();
            Assert.Contains(errors, e => e.Contains("unsafe workingDirectory outside the configuration root"));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }
}
