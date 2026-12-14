#region Usings
using SF.Models;
using SF.Tests;
using System;
using System.IO;
using Xunit;
#endregion

namespace SF.Cli.Tests;

/// <summary>
/// objects, show, settings and layers: the Models, Settings and Layers pages from the command line.
/// </summary>
public sealed class FileCommandsTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id), Name TEXT DEFAULT 'new');
CREATE VIEW RegionNames AS SELECT Id, Name FROM Region;
";

    [Fact]
    public void ObjectsListsTheModelsObjects()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "objects", file);

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("   Tables: Main.Region", result.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("Main.Store", result.Output, StringComparison.Ordinal);
        }
    }

    //--available: the database's objects, marked when the model has them
    [Fact]
    public void ObjectsAvailableMarksWhatTheModelHas()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "objects", file, "--available", "--model", "SHOP");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("[x] Tables: Main.Region", result.Output, StringComparison.Ordinal);
            Assert.Contains("[ ] Tables: Main.Store", result.Output, StringComparison.Ordinal);
            Assert.Contains("[ ] Views: Main.RegionNames", result.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ObjectsOfAModelTheFileDoesNotHaveIsAUsageError()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            Assert.Equal(2, Cli.Run(folder, "objects", file, "--model", "Nope").ExitCode);
        }
    }

    [Fact]
    public void ShowDescribesATable()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            Assert.Equal(0, Cli.Run(folder, "update", file, "--add", "Main.Store").ExitCode);

            var result = Cli.Run(folder, "show", file, "main.store");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Table Main.Store in model Shop", result.Output, StringComparison.Ordinal);
            Assert.Contains("primary key: Id", result.Output, StringComparison.Ordinal);
            Assert.Contains("Id: ", result.Output, StringComparison.Ordinal);
            Assert.Contains("key, identity", result.Output, StringComparison.Ordinal);
            Assert.Contains("default", result.Output, StringComparison.Ordinal);
            Assert.Contains("navigation properties: Region", result.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ShowOfAnObjectTheModelDoesNotHaveFails()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "show", file, "Main.Store");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("No object Main.Store", result.Error, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SettingsShowsTheSettingsWithoutSaving()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var before = File.ReadAllText(file);

            var result = Cli.Run(folder, "settings", file);

            Assert.Equal(0, result.ExitCode);
            var expected = string.Join(Environment.NewLine, "root namespace: ShopApp", "dependencies folder: Dependencies", "root namespace in project names: yes",
                "indent: 4", "System.Text.Json: no", "optimize JSON: no", "TypeScript: no", "TypeScript folder: ShopApp.TypeScript (in the dependencies folder)", ".NET version: .NET 10") + Environment.NewLine;
            Assert.Equal(expected, result.Output);
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    [Fact]
    public void SettingsSetsEverySetting()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "settings", file, "--root-namespace", "My App", "--dependencies-folder", "Libs", "--indent", "2",
                "--root-namespace-in-project-names", "no", "--system-text-json", "YES", "--optimize-json", "yes", "--typescript", "yes", "--dotnet", "11");

            Assert.Equal(0, result.ExitCode);
            var settings = ModelCommandsTests.Load(file).CommonSettings;
            Assert.Equal("My_App", settings.RootNamespace);
            Assert.Equal("Libs", settings.DependenciesFolder);
            Assert.Equal(2, settings.IndentSize);
            Assert.Equal(YesOrNo.No, settings.UseRootNSInProjectName);
            Assert.Equal(YesOrNo.Yes, settings.EnableSystemTextJson);
            Assert.Equal(YesOrNo.Yes, settings.OptimizeJson);
            Assert.Equal(YesOrNo.Yes, settings.GenerateTypeScript);
            Assert.Equal(TargetFrameworks.NET11, settings.TargetFramework);
        }
    }

    //each yes/no option sets its own setting only
    [Theory]
    [InlineData("--system-text-json", "System.Text.Json: yes")]
    [InlineData("--optimize-json", "optimize JSON: yes")]
    [InlineData("--typescript", "TypeScript: yes")]
    [InlineData("--root-namespace-in-project-names", "root namespace in project names: no")]
    public void EachYesNoOptionSetsItsSetting(string option, string line)
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var value = option == "--root-namespace-in-project-names" ? "no" : "yes";

            var result = Cli.Run(folder, "settings", file, option, value);

            Assert.Equal(0, result.ExitCode);
            Assert.Contains(line, result.Output, StringComparison.Ordinal);
            var settings = ModelCommandsTests.Load(file).CommonSettings;
            var changed = 0;
            changed += settings.EnableSystemTextJson == YesOrNo.Yes ? 1 : 0;
            changed += settings.OptimizeJson == YesOrNo.Yes ? 1 : 0;
            changed += settings.GenerateTypeScript == YesOrNo.Yes ? 1 : 0;
            changed += settings.UseRootNSInProjectName == YesOrNo.No ? 1 : 0;
            Assert.Equal(1, changed);
            Assert.Equal(option == "--system-text-json", settings.EnableSystemTextJson == YesOrNo.Yes);
            Assert.Equal(option == "--optimize-json", settings.OptimizeJson == YesOrNo.Yes);
            Assert.Equal(option == "--typescript", settings.GenerateTypeScript == YesOrNo.Yes);
        }
    }

    //one wrong value: nothing is saved, not even the right ones before it
    [Theory]
    [InlineData("--indent", "0")]
    [InlineData("--dotnet", "9")]
    [InlineData("--optimize-json", "maybe")]
    [InlineData("--dependencies-folder", " ")]
    [InlineData("--root-namespace", " ")]
    [InlineData("--typescript", " ")]
    public void SettingsWithAWrongValueSavesNothing(string option, string value)
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var before = File.ReadAllText(file);

            var result = Cli.Run(folder, "settings", file, "--system-text-json", "yes", option, value);

            Assert.Equal(2, result.ExitCode);
            Assert.Equal(before, File.ReadAllText(file));
        }
    }

    //a folder turns TypeScript on and puts it there (forward slashes, no slash at the end); no and yes keep the folder
    [Fact]
    public void TypeScriptTakesAFolder()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "settings", file, "--typescript", "web\\src\\models\\");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("TypeScript: yes", result.Output, StringComparison.Ordinal);
            Assert.Contains("TypeScript folder: web/src/models", result.Output, StringComparison.Ordinal);
            var settings = ModelCommandsTests.Load(file).CommonSettings;
            Assert.Equal(YesOrNo.Yes, settings.GenerateTypeScript);
            Assert.Equal("web/src/models", settings.TypeScriptFolder);

            Assert.Equal(0, Cli.Run(folder, "settings", file, "--typescript", "no").ExitCode);
            settings = ModelCommandsTests.Load(file).CommonSettings;
            Assert.Equal(YesOrNo.No, settings.GenerateTypeScript);
            Assert.Equal("web/src/models", settings.TypeScriptFolder);

            result = Cli.Run(folder, "settings", file, "--typescript", "yes", "--json");
            Assert.Equal(0, result.ExitCode);
            using(var json = System.Text.Json.JsonDocument.Parse(result.Output))
                Assert.Equal("web/src/models", json.RootElement.GetProperty("settings").GetProperty("typescriptFolder").GetString());

            settings = ModelCommandsTests.Load(file).CommonSettings;
            Assert.Equal(YesOrNo.Yes, settings.GenerateTypeScript);
            Assert.Equal("web/src/models", settings.TypeScriptFolder);
        }
    }

    [Fact]
    public void SettingsRefusesARootNamespaceThatIsAModelsName()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "settings", file, "--root-namespace", "Shop");

            Assert.Equal(1, result.ExitCode);
            Assert.Equal("ShopApp", ModelCommandsTests.Load(file).CommonSettings.RootNamespace);
        }
    }

    [Fact]
    public void LayersShowsEveryLayerWithItsKey()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "layers", file);

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("repository-common: project Repository, namespace Repository.Common (ShopApp.Repository, ShopApp.Repository.Common)", result.Output, StringComparison.Ordinal);
            Assert.Contains("Model Shop layers", result.Output, StringComparison.Ordinal);
            Assert.Contains("   entities: project Entity, namespace Entity", result.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LayersSetsAModelLayerAndACommonLayer()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            Assert.Equal(0, Cli.Run(folder, "layers", file, "--layer", "Entities", "--project", "Data", "--namespace", "Data.Entities").ExitCode);
            Assert.Equal(0, Cli.Run(folder, "layers", file, "--layer", "query", "--namespace", "Data.Query").ExitCode);

            var container = ModelCommandsTests.Load(file);
            Assert.Equal("Data", container.Models[0].Layers.Entity.Project);
            Assert.Equal("Data.Entities", container.Models[0].Layers.Entity.Namespace);
            Assert.Equal("Data.Query", container.CommonLayers.Query.Namespace);
            Assert.Equal("Query", container.CommonLayers.Query.Project);
        }
    }

    [Fact]
    public void LayersNeedsTheModelForAModelLayerWhenTheFileHasMore()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            Assert.Equal(0, Cli.Run(folder, "add", file, "Reports", "--sqlite", database, "--all").ExitCode);
            var before = File.ReadAllText(file);

            Assert.Equal(2, Cli.Run(folder, "layers", file, "--layer", "entities", "--namespace", "X").ExitCode);
            Assert.Equal(before, File.ReadAllText(file));

            Assert.Equal(0, Cli.Run(folder, "layers", file, "--model", "Reports", "--layer", "entities", "--namespace", "X").ExitCode);
            var container = ModelCommandsTests.Load(file);
            Assert.Equal("Entity", container.Models[0].Layers.Entity.Namespace);
            Assert.Equal("X", container.Models[1].Layers.Entity.Namespace);
        }
    }

    [Theory]
    [InlineData("--layer", "nope", "--namespace", "X")]
    [InlineData("--layer", "entities")]
    [InlineData("--namespace", "X")]
    [InlineData("--layer", "entities", "--project", " ")]
    public void LayersWithWrongOptionsSavesNothing(params string[] options)
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var before = File.ReadAllText(file);
            var args = new string[options.Length + 2];
            args[0] = "layers";
            args[1] = file;
            options.CopyTo(args, 2);

            Assert.Equal(2, Cli.Run(folder, args).ExitCode);
            Assert.Equal(before, File.ReadAllText(file));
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
}
