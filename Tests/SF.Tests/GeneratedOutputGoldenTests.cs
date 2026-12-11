#region Usings
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using SF.Engine;
using Xunit;
#endregion

namespace SF.Tests;

/// <summary>
/// The SQL Server code generated from the public test model stays byte for byte the same: every file's SHA-256 is in
/// Fixtures/CoverageGenerated.sha256. When a change to the generated code is intended, the failure writes the new list
/// to the temp folder (its path is in the message); replace the fixture with it.
/// </summary>
public sealed class GeneratedOutputGoldenTests
{
    private const string _fixtureName = "CoverageGenerated.sha256";

    [Fact]
    public void TheSqlServerGeneratedCodeIsUnchanged()
    {
        using(var folder = new TestFolder())
        {
            var output = folder.Combine("gen");
            GenerationRunner.Run(Fixtures.LoadCoverage(), new FolderProjectHost(output), NullProgressLog.Instance);

            AssertMatchesFixture(output);
        }
    }

    //the app generates many times in one process: generating a SQLite model file first must not leak into the next SQL Server run
    [Fact]
    public void TheSqlServerGeneratedCodeIsUnchangedAfterASqliteRun()
    {
        using(var folder = new TestFolder())
        {
            var sqlite = Fixtures.LoadCoverage();
            foreach(var model in sqlite.Models)
                model.ConInfo.Kind = SF.Models.DatabaseKind.Sqlite;
            GenerationRunner.Run(sqlite, new FolderProjectHost(folder.Combine("sqlite")), NullProgressLog.Instance);

            var output = folder.Combine("gen");
            GenerationRunner.Run(Fixtures.LoadCoverage(), new FolderProjectHost(output), NullProgressLog.Instance);

            AssertMatchesFixture(output);
        }
    }

    private static void AssertMatchesFixture(string output)
    {
        var actual = ComposeHashLines(output);
        var expected = new List<string>(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", _fixtureName)));
        var differences = FindDifferences(expected, actual);
        if(differences.Count < 1)
            return;

        var actualFile = Path.Combine(Path.GetTempPath(), "sharpfactory-" + _fixtureName);
        File.WriteAllLines(actualFile, actual);
        Assert.Fail("The generated SQL Server code changed (" + differences.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " files): " + string.Join(", ", differences) + ". The new list is in " + actualFile + ".");
    }

    /// <summary>
    /// "relative/path sha256" for every generated file, sorted by path (ordinal), with '/' in the paths.
    /// </summary>
    private static List<string> ComposeHashLines(string folder)
    {
        var result = new List<string>();
        foreach(var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/');
            result.Add(relative + " " + ComputeHash(file));
        }

        result.Sort(StringComparer.Ordinal);
        return result;
    }

    private static string ComputeHash(string file)
    {
        var hash = SHA256.HashData(File.ReadAllBytes(file));
        var builder = new StringBuilder(hash.Length * 2);
        foreach(var b in hash)
            builder.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));

        return builder.ToString();
    }

    //the paths whose line differs, is missing or is new
    private static List<string> FindDifferences(List<string> expected, List<string> actual)
    {
        var expectedSet = new HashSet<string>(expected, StringComparer.Ordinal);
        var actualSet = new HashSet<string>(actual, StringComparer.Ordinal);
        var result = new List<string>();
        foreach(var line in expected)
        {
            if(!actualSet.Contains(line))
                result.Add(ReadPath(line));
        }

        foreach(var line in actual)
        {
            if(!expectedSet.Contains(line) && !result.Contains(ReadPath(line)))
                result.Add(ReadPath(line));
        }

        return result;
    }

    private static string ReadPath(string line)
    {
        var space = line.LastIndexOf(' ');
        return space < 0 ? line : line.Substring(0, space);
    }
}
