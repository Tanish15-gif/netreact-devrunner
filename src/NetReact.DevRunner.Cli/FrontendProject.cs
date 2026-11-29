using System.Text.Json;

namespace NetReact.DevRunner.Cli;

internal static class FrontendProject
{
    public static bool IsExpo(JsonElement manifest) =>
        manifest.ValueKind == JsonValueKind.Object
        && (HasExpo(manifest, "dependencies") || HasExpo(manifest, "devDependencies"));

    public static string GetTitle(string directory)
    {
        if (File.Exists(Path.Combine(directory, "angular.json")))
            return "Angular";

        var manifest = Path.Combine(directory, "package.json");
        try
        {
            using var file = File.OpenRead(manifest);
            using var json = JsonDocument.Parse(file);
            return IsExpo(json.RootElement) ? "Expo" : "React";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return "React";
        }
    }

    private static bool HasExpo(JsonElement manifest, string section) =>
        manifest.TryGetProperty(section, out var dependencies)
        && dependencies.ValueKind == JsonValueKind.Object
        && dependencies.TryGetProperty("expo", out var version)
        && version.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(version.GetString());
}
