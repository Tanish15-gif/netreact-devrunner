using System;
using System.Collections.Generic;
using System.IO;
using NetReact.DevRunner.Infrastructure;
using Xunit;

namespace NetReact.DevRunner.Tests;

public class SecurityValidationTests
{
    [Theory]
    [InlineData("safe/path", "D:/base")]
    [InlineData("sub/dir/file.txt", "D:/base")]
    public void ValidatePath_ValidPath_DoesNotThrow(string path, string basePath)
    {
        Validator.ValidatePath(path, basePath);
    }

    [Theory]
    [InlineData("../outside", "D:/base")]
    [InlineData("C:/windows/system32/cmd.exe", "D:/base")]
    [InlineData("../base2/secret", "D:/base")]
    public void ValidatePath_PathTraversal_ThrowsException(string path, string basePath)
    {
        Assert.Throws<ArgumentException>(() => Validator.ValidatePath(path, basePath));
    }

    [Theory]
    [InlineData("echo")]
    [InlineData("dotnet")]
    [InlineData("my-app.exe")]
    public void ValidateCommand_ValidCommand_DoesNotThrow(string command)
    {
        Validator.ValidateCommand(command);
    }

    [Theory]
    [InlineData("cmd /c dir & format c:")]
    [InlineData("echo hello | sh")]
    [InlineData("command; rm -rf /")]
    [InlineData("command > file.txt")]
    [InlineData("command < input.txt")]
    [InlineData("echo $VAR")]
    [InlineData("`rm -rf /`")]
    public void ValidateCommand_CommandInjection_ThrowsException(string command)
    {
        Assert.Throws<ArgumentException>(() => Validator.ValidateCommand(command));
    }
}
