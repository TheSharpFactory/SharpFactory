#region Usings
using System;
using System.IO;
using Xunit;
#endregion

namespace SF.Cli.Tests;

/// <summary>
/// install.sh and install.ps1 (at the repository's root) and the release workflow agree with the command line: the
/// release key they check with, the downloads they name, and the line endings a shell script needs.
/// </summary>
public sealed class InstallScriptTests
{
    private static readonly string[] _runtimes = { "win-x64", "win-arm64", "linux-x64", "osx-x64", "osx-arm64" };

    [Fact]
    public void TheScriptsCheckWithTheReleaseKey()
    {
        var key = ReadRepoFile("App", "SF.App", "Packaging", "update-signing-key.pem").Trim();
        Assert.Contains(key, ReadRepoFile("install.sh"), StringComparison.Ordinal);
        Assert.Contains(key, ReadRepoFile("install.ps1"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheShellScriptHasUnixLineEndings()
    {
        Assert.DoesNotContain("\r", File.ReadAllText(RepoPath("install.sh")), StringComparison.Ordinal);
        Assert.StartsWith("#!/bin/sh\n", File.ReadAllText(RepoPath("install.sh")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleaseHasEveryDownloadSelfUpdateAndTheScriptsAskFor()
    {
        var workflow = ReadRepoFile(".github", "workflows", "release.yml");
        foreach(var runtime in _runtimes)
        {
            foreach(var isLight in new[] { true, false })
            {
                var name = CliInstall.GetPackageName(runtime, isLight);
                var withVariable = name.Replace(runtime, "$rid", StringComparison.Ordinal);
                Assert.True(workflow.Contains(name, StringComparison.Ordinal) || workflow.Contains(withVariable, StringComparison.Ordinal), $"release.yml does not make {name}");
            }
        }

        Assert.Contains("sharpfactory-cli-light-$rid.tar.gz", ReadRepoFile("install.sh"), StringComparison.Ordinal);
        Assert.Contains("sharpfactory-cli-$rid.tar.gz", ReadRepoFile("install.sh"), StringComparison.Ordinal);
        Assert.Contains("sharpfactory-cli-light-$rid.zip", ReadRepoFile("install.ps1"), StringComparison.Ordinal);
        Assert.Contains("sharpfactory-cli-$rid.zip", ReadRepoFile("install.ps1"), StringComparison.Ordinal);
    }

    private static string ReadRepoFile(params string[] parts)
    {
        return File.ReadAllText(RepoPath(parts)).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string RepoPath(params string[] parts)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while(folder != null && !File.Exists(Path.Combine(folder.FullName, "SF.slnx")))
            folder = folder.Parent;

        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, Path.Combine(parts));
    }
}
