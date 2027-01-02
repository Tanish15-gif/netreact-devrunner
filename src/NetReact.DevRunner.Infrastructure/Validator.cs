using System;
using System.IO;

namespace NetReact.DevRunner.Infrastructure;

public static class Validator
{
    public static void ValidatePath(string path, string basePath)
    {
        var fullBasePath = Path.GetFullPath(basePath);
        var fullPath = Path.GetFullPath(Path.Combine(fullBasePath, path));
        var relative = Path.GetRelativePath(fullBasePath, fullPath);
        if (Path.IsPathRooted(relative)
            || relative.Equals("..", StringComparison.Ordinal)
            || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            || relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Path traversal detected: {path}");
        }
    }

    public static void ValidateCommand(string command)
    {
        if (command.Contains('&') || command.Contains('|') || command.Contains(';') ||
            command.Contains('>') || command.Contains('<') || command.Contains('$') ||
            command.Contains('`'))
        {
            throw new ArgumentException($"Potential command injection detected in: {command}");
        }
    }

    public static void ValidateArgument(string argument)
    {
        if (string.IsNullOrWhiteSpace(argument))
        {
            throw new ArgumentException("Service arguments cannot be null or whitespace.");
        }

        var normalized = argument.Replace('\\', '/');
        if (normalized.Contains("../", StringComparison.Ordinal)
            || normalized.StartsWith("../", StringComparison.Ordinal)
            || argument.Contains('\0'))
        {
            throw new ArgumentException($"Potential path traversal or unsafe argument: {argument}");
        }

        if (argument.Contains('\n') || argument.Contains('\r')
            || argument.Contains(";") || argument.Contains('|') || argument.Contains('&')
            || argument.Contains('`') || argument.Contains('$'))
        {
            throw new ArgumentException($"Potential command injection detected in argument: {argument}");
        }
    }
}
