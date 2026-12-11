#region Usings
using SF.Engine;
using SF.Models;
using SF.Tests;
using System;
using System.IO;
using Xunit;
#endregion

namespace SF.Cli.Tests;

/// <summary>
/// new, add and remove on SQLite files: the app's New, Add model and Delete model from the command line.
/// </summary>
public sealed class ModelCommandsTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id), Name TEXT);
CREATE VIEW RegionNames AS SELECT Id, Name FROM Region;
";

    [Fact]
    public void NewMakesAFileWithTheSettingsAndTheChosenObjects()
    {
        using(var folder = new TestFolder())
        {
            var database = Cli.CreateSqlite(folder, "shop.db", _script);
            var file = folder.Combine("models", "shop.edmj");

            var result = Cli.Run(folder, "new", file, "Shop", "--sqlite", database, "--objects", "Main.Region, main.store",
                "--root-namespace", "Shop App", "--dependencies-folder", "Libs", "--indent", "2", "--root-namespace-in-project-names", "NO");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Added model Shop", result.Output, StringComparison.Ordinal);
            var container = Load(file);
            Assert.Equal("Shop_App", container.CommonSettings.RootNamespace);
            Assert.Equal("Libs", container.CommonSettings.DependenciesFolder);
            Assert.Equal(2, container.CommonSettings.IndentSize);
            Assert.Equal(YesOrNo.No, container.CommonSettings.UseRootNSInProjectName);

            var model = Assert.Single(container.Models);
            Assert.Equal("Shop", model.Name);
            Assert.Equal(DatabaseKind.Sqlite, model.ConInfo.Kind);
            Assert.Equal(database, model.ConInfo.Server);
            Assert.Equal(new[] { "Tables: Main.Region", "Tables: Main.Store" }, ModelUpdater.ObjectNames(model).ToArray());
        }
    }

    //the New wizard's Common settings step starts with these
    [Fact]
    public void NewWithoutSettingsUsesTheWizardsDefaults()
    {
        using(var folder = new TestFolder())
        {
            var database = Cli.CreateSqlite(folder, "shop.db", _script);
            var file = folder.Combine("shop.edmj");

            Assert.Equal(0, Cli.Run(folder, "new", file, "Shop", "--sqlite", database, "--all").ExitCode);

            var settings = Load(file).CommonSettings;
            Assert.True(string.IsNullOrEmpty(settings.RootNamespace));
            Assert.Equal("Dependencies", settings.DependenciesFolder);
            Assert.Equal(4, settings.IndentSize);
            Assert.Equal(YesOrNo.Yes, settings.UseRootNSInProjectName);
        }
    }

    [Fact]
    public void NewDoesNotOverwriteAFile()
    {
        using(var folder = new TestFolder())
        {
            var database = Cli.CreateSqlite(folder, "shop.db", _script);
            var file = folder.Combine("shop.edmj");
            File.WriteAllText(file, "keep");

            var result = Cli.Run(folder, "new", file, "Shop", "--sqlite", database, "--all");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("already exists", result.Error, StringComparison.Ordinal);
            Assert.Equal("keep", File.ReadAllText(file));
        }
    }

    [Fact]
    public void NewWritesNothingWhenTheModelIsNamedAfterTheRootNamespace()
    {
        using(var folder = new TestFolder())
        {
            var database = Cli.CreateSqlite(folder, "shop.db", _script);
            var file = folder.Combine("shop.edmj");

            var result = Cli.Run(folder, "new", file, "Shop", "--sqlite", database, "--all", "--root-namespace", "Shop");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains(ModelValidation.ModelNameIsRootNamespace, result.Error, StringComparison.Ordinal);
            Assert.False(File.Exists(file));
        }
    }

    [Fact]
    public void NewRefusesAWrongIndent()
    {
        using(var folder = new TestFolder())
        {
            var database = Cli.CreateSqlite(folder, "shop.db", _script);
            var file = folder.Combine("shop.edmj");

            var result = Cli.Run(folder, "new", file, "Shop", "--sqlite", database, "--all", "--indent", "0");

            Assert.Equal(2, result.ExitCode);
            Assert.Contains(ModelValidation.IndentSizeInvalid, result.Error, StringComparison.Ordinal);
            Assert.False(File.Exists(file));
        }
    }

    [Fact]
    public void AddAddsAModelWithEveryObject()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);

            var result = Cli.Run(folder, "add", file, "Reports", "--sqlite", database, "--all");

            Assert.Equal(0, result.ExitCode);
            var container = Load(file);
            Assert.Equal(2, container.Models.Count);
            var names = ModelUpdater.ObjectNames(container.Models[1]);
            Assert.Equal(new[] { "Tables: Main.Region", "Tables: Main.Store", "Views: Main.RegionNames" }, names.ToArray());
        }
    }

    [Fact]
    public void AddWritesNothingWhenAnObjectIsNotInTheDatabase()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            var before = File.ReadAllText(file);

            var result = Cli.Run(folder, "add", file, "Reports", "--sqlite", database, "--objects", "Main.Region,Main.Nope,Region");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("Not in the database: Main.Nope, Region", result.Error, StringComparison.Ordinal);
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    [Fact]
    public void AddRefusesANameTheFileHasAndAnotherDatabaseType()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            var before = File.ReadAllText(file);

            var sameName = Cli.Run(folder, "add", file, "Shop", "--sqlite", database, "--all");
            var otherType = Cli.Run(folder, "add", file, "Orders", "--server", "localhost", "--database", "Orders", "--all");

            Assert.Equal(1, sameName.ExitCode);
            Assert.Contains(ModelValidation.ModelNameExists, sameName.Error, StringComparison.Ordinal);
            Assert.Equal(1, otherType.ExitCode);
            Assert.Contains("holds SQLite models", otherType.Error, StringComparison.Ordinal);
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    [Fact]
    public void AddReportsAMissingSqliteFile()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "add", file, "Reports", "--sqlite", folder.Combine("missing.db"), "--all");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains(ModelValidation.SqliteFileNotFound, result.Error, StringComparison.Ordinal);
        }
    }

    //the objects and the connection must be said, once, and without options of the other database type
    [Theory]
    [InlineData("--sqlite", "DB")]
    [InlineData("--sqlite", "DB", "--all", "--objects", "Main.Region")]
    [InlineData("--sqlite", "DB", "--all", "--database", "Shop")]
    [InlineData("--all")]
    [InlineData("--sqlite", "DB", "--sqlite", "DB", "--all")]
    [InlineData("--sqlite", "DB", "--all", "--objects")]
    [InlineData("--sqlite", "DB", "--all", "--bogus")]
    [InlineData("--sqlite", "DB", "--all", "extra")]
    public void AddWithWrongOptionsIsAUsageErrorAndWritesNothing(params string[] options)
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            var before = File.ReadAllText(file);
            var args = new string[options.Length + 3];
            args[0] = "add";
            args[1] = file;
            args[2] = "Reports";
            for(var i = 0; i < options.Length; i++)
                args[i + 3] = options[i] == "DB" ? database : options[i];

            var result = Cli.Run(folder, args);

            Assert.Equal(2, result.ExitCode);
            Assert.Contains("sharpfactory add", result.Error, StringComparison.Ordinal);
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    [Fact]
    public void AddToAMissingFileIsAUsageError()
    {
        using(var folder = new TestFolder())
        {
            var database = Cli.CreateSqlite(folder, "shop.db", _script);

            var result = Cli.Run(folder, "add", folder.Combine("missing.edmj"), "Shop", "--sqlite", database, "--all");

            Assert.Equal(2, result.ExitCode);
            Assert.Contains("Model file not found", result.Error, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RemoveTakesTheModelOut()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            Assert.Equal(0, Cli.Run(folder, "add", file, "Reports", "--sqlite", database, "--all").ExitCode);

            var result = Cli.Run(folder, "remove", file, "SHOP");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Removed model Shop", result.Output, StringComparison.Ordinal);
            var model = Assert.Single(Load(file).Models);
            Assert.Equal("Reports", model.Name);
        }
    }

    [Fact]
    public void RemoveOfAModelTheFileDoesNotHaveChangesNothing()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var before = File.ReadAllText(file);

            var result = Cli.Run(folder, "remove", file, "Nope");

            Assert.Equal(2, result.ExitCode);
            Assert.Contains("No model named Nope", result.Error, StringComparison.Ordinal);
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    //the login's password comes from the variable, which is checked before any connection
    [Fact]
    public void ALoginWithoutThePasswordVariableIsRefused()
    {
        using(var folder = new TestFolder())
        {
            var result = Cli.Run(folder, "databases", "--server", "localhost", "--user", "sa");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains(ModelCommands.PasswordVariable, result.Error, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DatabasesNeedsAServer()
    {
        using(var folder = new TestFolder())
        {
            Assert.Equal(2, Cli.Run(folder, "databases").ExitCode);
            Assert.Equal(2, Cli.Run(folder, "databases", "localhost").ExitCode);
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

    internal static ModelContainer Load(string file)
    {
        var container = ModelFileCheck.Load(file, out var problem);
        Assert.True(container != null, problem);
        return container;
    }
}
