#region Usings
using SF.Tests;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Xunit;
#endregion

namespace SF.Cli.Tests;

/// <summary>
/// From a SQLite database to a solution that builds, with the command line alone, as an agent would do it: new,
/// settings, layers, sync, dotnet build; then update --add, sync and build again.
/// </summary>
public sealed class EndToEndTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id), Name TEXT);
CREATE VIEW RegionNames AS SELECT Id, Name FROM Region;
";

    [Fact]
    public void TheCommandLineAloneMakesASolutionThatBuilds()
    {
        using(var folder = new TestFolder())
        {
            var database = Cli.CreateSqlite(folder, "shop.db", _script);
            var file = folder.Combine("shop.edmj");
            var solution = folder.Combine("app", "ShopApp.slnx");

            Run(folder, "new", file, "Shop", "--sqlite", database, "--objects", "Main.Region", "--root-namespace", "ShopApp");
            Run(folder, "settings", file, "--system-text-json", "yes", "--indent", "2");
            Run(folder, "layers", file, "--layer", "entities", "--namespace", "Data.Entities");
            Run(folder, "sync", file, solution);

            //the settings and the layer are in the generated code
            var region = File.ReadAllText(FindFile(folder.Combine("app"), "Region.cs"));
            Assert.Contains("namespace ShopApp.Data.Entities", region, StringComparison.Ordinal);
            Assert.Contains(Environment.NewLine + "  public", region.Replace("\r\n", Environment.NewLine, StringComparison.Ordinal), StringComparison.Ordinal);
            var context = FindFileContaining(folder.Combine("app"), "JsonSerializerContext");
            Assert.NotNull(context);
            //the context states its names: the C# names (a SQLite model has no xml column, so this is its only option)
            Assert.Contains("[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.Unspecified)]", File.ReadAllText(context), StringComparison.Ordinal);

            var first = RunDotnet(folder.Combine("app"), "build", "-c", "Release");
            Assert.True(first.ExitCode == 0, first.Output);

            Run(folder, "update", file, "--add", "Main.Store,Main.RegionNames");
            Run(folder, "sync", file, solution);
            Assert.True(File.Exists(folder.Combine("app", "Dependencies", "ShopApp.Repository", "Shop", "Main", "StoreRepository.cs")));
            Assert.NotNull(FindFile(folder.Combine("app"), "RegionNameRepository.cs"));

            var second = RunDotnet(folder.Combine("app"), "build", "-c", "Release");
            Assert.True(second.ExitCode == 0, second.Output);
        }
    }

    private static string FindFile(string folder, string name)
    {
        var found = Directory.GetFiles(folder, name, SearchOption.AllDirectories);
        Assert.True(found.Length > 0, $"no {name} under {folder}");
        return found[0];
    }

    private static string FindFileContaining(string folder, string text)
    {
        foreach(var path in Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories))
        {
            if(File.ReadAllText(path).Contains(text, StringComparison.Ordinal))
                return path;
        }

        return null;
    }

    private static void Run(TestFolder folder, params string[] args)
    {
        var result = Cli.Run(folder, args);
        Assert.True(result.ExitCode == 0, string.Join(" ", args) + Environment.NewLine + result.Error);
    }

    /// <summary>
    /// dotnet with the arguments in the folder; returns its exit code and everything it printed.
    /// </summary>
    private static CliResult RunDotnet(string folder, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach(var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        //the test host's MSBuild settings would point the inner build at the test run's
        var inherited = new List<string>();
        foreach(var key in startInfo.Environment.Keys)
        {
            if(key.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase))
                inherited.Add(key);
        }

        foreach(var key in inherited)
            startInfo.Environment.Remove(key);

        using(var process = Process.Start(startInfo))
        {
            //both streams are read in the background, so the time limit applies while the build runs
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if(!process.WaitForExit(TimeSpan.FromMinutes(5)))
            {
                process.Kill(true);
                process.WaitForExit();
                return new CliResult { ExitCode = -1, Output = output.Result + errors.Result + Environment.NewLine + "(stopped after 5 minutes)" };
            }

            process.WaitForExit();
            return new CliResult { ExitCode = process.ExitCode, Output = output.Result + errors.Result };
        }
    }
}
