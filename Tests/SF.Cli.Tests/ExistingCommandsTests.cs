#region Usings
using Microsoft.Data.Sqlite;
using SF.Engine;
using SF.Tests;
using System;
using System.IO;
using Xunit;
#endregion

namespace SF.Cli.Tests;

/// <summary>
/// sync, generate, update and info on a SQLite model file: the options they take, and the command lines they refuse.
/// </summary>
public sealed class ExistingCommandsTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id), Name TEXT);
CREATE TABLE Other (Id INTEGER PRIMARY KEY);
";

    [Fact]
    public void UpdateCheckSavesNothingAndSaysWhetherTheModelWouldChange()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);

            var same = Cli.Run(folder, "update", file, "--check", "--check");
            Assert.Equal(0, same.ExitCode);
            Assert.Contains("up to date", same.Output, StringComparison.Ordinal);

            RunSql(database, "ALTER TABLE Region ADD COLUMN Notes TEXT;");
            var before = File.ReadAllText(file);
            var changed = Cli.Run(folder, "update", file, "--check");

            Assert.Equal(1, changed.ExitCode);
            Assert.Contains("would change", changed.Output, StringComparison.Ordinal);
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    [Fact]
    public void UpdateSavesTheChange()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            RunSql(database, "ALTER TABLE Region ADD COLUMN Notes TEXT;");

            var result = Cli.Run(folder, "update", file, "--model", "shop");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Saved", result.Output, StringComparison.Ordinal);
            Assert.Equal(0, Cli.Run(folder, "update", file, "--check").ExitCode);
        }
    }

    [Fact]
    public void UpdateAddsAndRemovesTheNamedObjects()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "update", file, "--add", "main.store", "--remove", "Main.Region");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("added: Tables: Main.Store", result.Output, StringComparison.Ordinal);
            Assert.Contains("removed: Tables: Main.Region", result.Output, StringComparison.Ordinal);
            var model = Assert.Single(ModelCommandsTests.Load(file).Models);
            Assert.Equal(new[] { "Tables: Main.Store" }, ModelUpdater.ObjectNames(model).ToArray());
        }
    }

    [Fact]
    public void UpdateDoesNotEmptyAModel()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var before = File.ReadAllText(file);

            var result = Cli.Run(folder, "update", file, "--remove", "Main.Region");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("no objects", result.Error, StringComparison.Ordinal);
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    [Fact]
    public void UpdateWithANameTheDatabaseDoesNotHaveSavesNothing()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var before = File.ReadAllText(file);

            var result = Cli.Run(folder, "update", file, "--add", "Main.Store,Main.Nope");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("Not in the database: Main.Nope", result.Error, StringComparison.Ordinal);
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    //--add and --remove change one model: with two in the file, the model must be named
    [Fact]
    public void UpdateAddNeedsTheModelWhenTheFileHasMore()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            Assert.Equal(0, Cli.Run(folder, "add", file, "Reports", "--sqlite", database, "--all").ExitCode);

            Assert.Equal(2, Cli.Run(folder, "update", file, "--add", "Main.Store").ExitCode);
            Assert.Equal(0, Cli.Run(folder, "update", file, "--model", "Shop", "--add", "Main.Store").ExitCode);
        }
    }

    [Theory]
    [InlineData("update", "FILE", "--model")]
    [InlineData("update", "FILE", "--model", "Nope")]
    [InlineData("update", "FILE", "--model", "Shop", "--model", "Shop")]
    [InlineData("update", "FILE", "--bogus")]
    [InlineData("update", "FILE", "--add", ",")]
    [InlineData("info", "FILE", "extra")]
    [InlineData("info")]
    [InlineData("generate", "FILE")]
    [InlineData("sync", "FILE", "OUT/app.sln", "--preveiw")]
    [InlineData("sync", "FILE", "OUT/app.txt")]
    [InlineData("bogus")]
    public void WrongCommandLinesAreUsageErrorsThatWriteNothing(params string[] template)
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var before = File.ReadAllText(file);
            var args = new string[template.Length];
            for(var i = 0; i < template.Length; i++)
                args[i] = template[i].Replace("FILE", file, StringComparison.Ordinal).Replace("OUT", folder.Combine("out"), StringComparison.Ordinal);

            var result = Cli.Run(folder, args);

            Assert.Equal(2, result.ExitCode);
            Assert.Equal(before, File.ReadAllText(file));
            Assert.False(Directory.Exists(folder.Combine("out")));
        }
    }

    [Fact]
    public void InfoShowsTheSettingsAndTheModels()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);

            var result = Cli.Run(folder, "info", file);

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("root namespace: ShopApp", result.Output, StringComparison.Ordinal);
            Assert.Contains($"SQLite file {database}", result.Output, StringComparison.Ordinal);
            Assert.Contains("1 table,", result.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void GenerateWritesTheFilesIntoTheFolder()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var output = folder.Combine("generated");

            var result = Cli.Run(folder, "generate", file, output);

            Assert.Equal(0, result.ExitCode);
            Assert.NotEmpty(Directory.GetFiles(output, "*.cs", SearchOption.AllDirectories));
        }
    }

    //--preview writes nothing; the sync itself writes the solution
    [Fact]
    public void SyncPreviewWritesNothingAndSyncWritesTheSolution()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var solution = folder.Combine("app", "Shop.slnx");

            var preview = Cli.Run(folder, "sync", file, solution, "--PREVIEW");
            Assert.Equal(0, preview.ExitCode);
            Assert.Contains("Preview (nothing was written)", preview.Output, StringComparison.Ordinal);
            Assert.False(File.Exists(solution));

            var sync = Cli.Run(folder, "sync", "--preview", file, solution);
            Assert.Equal(0, sync.ExitCode);
            Assert.False(File.Exists(solution));

            Assert.Equal(0, Cli.Run(folder, "sync", file, solution).ExitCode);
            Assert.True(File.Exists(solution));
        }
    }

    //a login's password is read from the variable: with it set, only the missing server is reported
    [Fact]
    public void ThePasswordComesFromTheVariable()
    {
        using(var folder = new TestFolder())
        {
            var file = folder.Combine("srv.edmj");
            var args = new[] { "new", file, "Shop", "--root-namespace", "ShopApp", "--server", " ", "--database", "Shop", "--user", "sa", "--all" };

            var without = Cli.Run(folder, args);
            var with = Cli.RunWithPassword(folder, "secret", args);

            Assert.Contains(ModelCommands.PasswordVariable, without.Error, StringComparison.Ordinal);
            Assert.Equal(1, with.ExitCode);
            Assert.Contains(ModelValidation.ServerRequired, with.Error, StringComparison.Ordinal);
            Assert.DoesNotContain(ModelCommands.PasswordVariable, with.Error, StringComparison.Ordinal);
            Assert.False(File.Exists(file));
        }
    }

    private static string CreateFile(TestFolder folder, out string database)
    {
        database = Cli.CreateSqlite(folder, "shop.db", _script);
        var file = folder.Combine("shop.edmj");
        var result = Cli.Run(folder, "new", file, "Shop", "--sqlite", database, "--objects", "Main.Region", "--root-namespace", "ShopApp");
        Assert.True(result.ExitCode == 0, result.Error);
        return file;
    }

    internal static void RunSql(string path, string sql)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
        };

        using(var connection = new SqliteConnection(builder.ToString()))
        {
            connection.Open();
            using(var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
        }
    }
}
