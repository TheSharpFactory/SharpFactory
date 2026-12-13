#region Usings
using SF.Engine;
using SF.Models;
using SF.Tests;
using SF.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Xunit;
#endregion

namespace SF.Cli.Tests;

/// <summary>
/// --json (one JSON object on standard output, progress on standard error), sync --files, and the help.
/// </summary>
public sealed class JsonAndHelpTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id), Name TEXT);
CREATE VIEW RegionNames AS SELECT Id, Name FROM Region;
";

    //standard output is the JSON alone: the engine's progress went to standard error
    [Fact]
    public void NewWritesOnlyTheJsonToStandardOutput()
    {
        using(var folder = new TestFolder())
        {
            var database = Cli.CreateSqlite(folder, "shop.db", _script);
            var file = folder.Combine("shop.edmj");

            var result = Cli.Run(folder, "new", file, "Shop", "--root-namespace", "ShopApp", "--sqlite", database, "--objects", "Main.Region", "--json");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Reading SQLite file", result.Error, StringComparison.Ordinal);
            using(var json = JsonDocument.Parse(result.Output))
            {
                var model = json.RootElement.GetProperty("model");
                Assert.Equal("Shop", model.GetProperty("name").GetString());
                Assert.Equal("sqlite", model.GetProperty("database").GetProperty("kind").GetString());
                Assert.Equal(database, model.GetProperty("database").GetProperty("file").GetString());
                Assert.Equal(1, model.GetProperty("counts").GetProperty("tables").GetInt32());
                Assert.Equal("Main.Region", model.GetProperty("objects")[0].GetProperty("name").GetString());
                Assert.Equal("table", model.GetProperty("objects")[0].GetProperty("type").GetString());
                Assert.True(json.RootElement.GetProperty("allObjectsRead").GetBoolean());
            }
        }
    }

    [Fact]
    public void InfoJsonHasTheSettingsAndTheModels()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            using(var json = RunJson(folder, "info", file, "--json"))
            {
                var settings = json.RootElement.GetProperty("settings");
                Assert.Equal("ShopApp", settings.GetProperty("rootNamespace").GetString());
                Assert.Equal(4, settings.GetProperty("indent").GetInt32());
                Assert.True(settings.GetProperty("rootNamespaceInProjectNames").GetBoolean());
                Assert.False(settings.GetProperty("systemTextJson").GetBoolean());
                Assert.Equal("10", settings.GetProperty("dotnet").GetString());
                var model = json.RootElement.GetProperty("models")[0];
                Assert.Equal("Shop", model.GetProperty("name").GetString());
                Assert.Equal(1, model.GetProperty("counts").GetProperty("tables").GetInt32());
            }
        }
    }

    //a database before there is a model file, then the model's choice among the database's objects
    [Fact]
    public void ObjectsJsonListsTheDatabaseAndMarksTheModelsObjects()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);

            using(var json = RunJson(folder, "objects", "--sqlite", database, "--json"))
            {
                var objects = json.RootElement.GetProperty("objects");
                Assert.Equal(3, objects.GetArrayLength());
                Assert.Equal("view", objects[2].GetProperty("type").GetString());
                Assert.False(objects[0].TryGetProperty("inModel", out _));
            }

            using(var json = RunJson(folder, "objects", file, "--available", "--json"))
            {
                var objects = json.RootElement.GetProperty("models")[0].GetProperty("objects");
                Assert.True(objects[0].GetProperty("inModel").GetBoolean());
                Assert.Equal("Main.Store", objects[1].GetProperty("name").GetString());
                Assert.False(objects[1].GetProperty("inModel").GetBoolean());
            }
        }
    }

    [Fact]
    public void ObjectsOfADatabaseNeedAConnectionAndTakeNoModelOptions()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);

            Assert.Equal(2, Cli.Run(folder, "objects").ExitCode);
            Assert.Equal(2, Cli.Run(folder, "objects", "--sqlite", database, "--available").ExitCode);
            Assert.Equal(2, Cli.Run(folder, "objects", file, "--sqlite", database).ExitCode);
        }
    }

    [Fact]
    public void UpdateCheckJsonSaysWhatWouldChange()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            ExistingCommandsTests.RunSql(database, "ALTER TABLE Region ADD COLUMN Notes TEXT;");

            var result = Cli.Run(folder, "update", file, "--check", "--json");

            Assert.Equal(1, result.ExitCode);
            using(var json = JsonDocument.Parse(result.Output))
            {
                Assert.False(json.RootElement.GetProperty("saved").GetBoolean());
                Assert.False(json.RootElement.GetProperty("upToDate").GetBoolean());
                Assert.True(json.RootElement.GetProperty("models")[0].GetProperty("changed").GetBoolean());
            }
        }
    }

    [Fact]
    public void UpdateJsonListsTheAddedObjects()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            using(var json = RunJson(folder, "update", file, "--add", "Main.RegionNames", "--json"))
            {
                Assert.True(json.RootElement.GetProperty("saved").GetBoolean());
                var added = json.RootElement.GetProperty("models")[0].GetProperty("added");
                Assert.Equal("view", added[0].GetProperty("type").GetString());
                Assert.Equal("Main.RegionNames", added[0].GetProperty("name").GetString());
            }
        }
    }

    [Fact]
    public void ShowJsonHasTheColumns()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            using(var json = RunJson(folder, "show", file, "Main.Region", "--json"))
            {
                var table = json.RootElement.GetProperty("objects")[0];
                Assert.Equal("table", table.GetProperty("type").GetString());
                Assert.Equal("Region", table.GetProperty("csharpName").GetString());
                Assert.Equal("Id", table.GetProperty("primaryKey")[0].GetString());
                var id = table.GetProperty("columns")[0];
                Assert.True(id.GetProperty("key").GetBoolean());
                Assert.True(id.GetProperty("identity").GetBoolean());
                Assert.False(table.GetProperty("columns")[1].GetProperty("nullable").GetBoolean());
            }
        }
    }

    [Fact]
    public void SettingsAndLayersJson()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            using(var json = RunJson(folder, "settings", file, "--dotnet", "11", "--json"))
            {
                Assert.True(json.RootElement.GetProperty("saved").GetBoolean());
                Assert.Equal("11", json.RootElement.GetProperty("settings").GetProperty("dotnet").GetString());
            }

            using(var json = RunJson(folder, "layers", file, "--json"))
            {
                Assert.False(json.RootElement.GetProperty("saved").GetBoolean());
                var query = json.RootElement.GetProperty("common")[0];
                Assert.Equal("query", query.GetProperty("key").GetString());
                Assert.Equal("ShopApp.Query", query.GetProperty("fullNamespace").GetString());
                var model = json.RootElement.GetProperty("models")[0];
                Assert.Equal("entities", model.GetProperty("layers")[0].GetProperty("key").GetString());
            }
        }
    }

    //--preview --json: the files the sync would write, and nothing written
    [Fact]
    public void SyncJsonAndFilesListTheFiles()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);
            var solution = folder.Combine("app", "Shop.slnx");

            using(var json = RunJson(folder, "sync", file, solution, "--preview", "--json"))
            {
                Assert.True(json.RootElement.GetProperty("preview").GetBoolean());
                Assert.True(json.RootElement.GetProperty("solutionCreated").GetBoolean());
                Assert.Equal(0, json.RootElement.GetProperty("packagesAdded").GetArrayLength());//SQLite: no geography columns
                var files = json.RootElement.GetProperty("files");
                Assert.True(files.GetArrayLength() > 0);
                Assert.Equal("added", files[0].GetProperty("change").GetString());
            }

            var text = Cli.Run(folder, "sync", file, solution, "--preview", "--files");
            Assert.Contains("   added: ", text.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("   added: ", Cli.Run(folder, "sync", file, solution, "--preview").Output, StringComparison.Ordinal);
            Assert.False(System.IO.File.Exists(solution));
        }
    }

    [Fact]
    public void GenerateAndRemoveJson()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            using(var json = RunJson(folder, "generate", file, folder.Combine("generated"), "--json"))
                Assert.True(json.RootElement.GetProperty("files").GetInt32() > 0);

            using(var json = RunJson(folder, "remove", file, "Shop", "--json"))
                Assert.Equal("Shop", json.RootElement.GetProperty("removed").GetString());
        }
    }

    //a failure writes its error as text and no JSON
    [Fact]
    public void AFailureWritesNoJson()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            var result = Cli.Run(folder, "show", file, "Main.Nope", "--json");

            Assert.Equal(1, result.ExitCode);
            Assert.Equal("", result.Output);
            Assert.Contains("No object Main.Nope", result.Error, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void HelpShowsACommandsOptions()
    {
        using(var folder = new TestFolder())
        {
            var help = Cli.Run(folder, "help", "add");
            var flag = Cli.Run(folder, "add", "--help");

            Assert.Equal(0, help.ExitCode);
            Assert.Contains("--sqlite <file>", help.Output, StringComparison.Ordinal);
            Assert.Contains(ModelCommands.PasswordVariable, help.Output, StringComparison.Ordinal);
            Assert.Equal(help.Output, flag.Output);
            Assert.Equal(0, flag.ExitCode);
        }
    }

    [Fact]
    public void HelpListsEveryCommand()
    {
        using(var folder = new TestFolder())
        {
            var result = Cli.Run(folder, "help");

            Assert.Equal(0, result.ExitCode);
            foreach(var help in CommandHelp.GetAll())
                Assert.Contains(help.Synopsis, result.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnUnknownCommandIsAUsageError()
    {
        using(var folder = new TestFolder())
        {
            var unknown = Cli.Run(folder, "bogus");
            var unknownHelp = Cli.Run(folder, "help", "bogus");

            Assert.Equal(2, unknown.ExitCode);
            Assert.Contains("Unknown command: bogus", unknown.Error, StringComparison.Ordinal);
            Assert.Equal(2, unknownHelp.ExitCode);
        }
    }

    //standard output uses the console's code page on Windows: the JSON is ASCII, with \u escapes
    [Fact]
    public void JsonEscapesEveryCharacterOutsideAscii()
    {
        using(var folder = new TestFolder())
        {
            Directory.CreateDirectory(folder.Combine("Jos\u00e9"));
            var database = Cli.CreateSqlite(folder, "Jos\u00e9/caf\u00e9.db", _script + "CREATE TABLE \"Caf\u00e9\" (Id INTEGER PRIMARY KEY);");
            var file = folder.Combine("Jos\u00e9", "shop.edmj");

            var created = Cli.Run(folder, "new", file, "Shop", "--root-namespace", "ShopApp", "--sqlite", database, "--objects", "Main.Region", "--json");
            var objects = Cli.Run(folder, "objects", "--sqlite", database, "--json");

            Assert.Equal(0, created.ExitCode);
            AssertAscii(created.Output);
            AssertAscii(objects.Output);
            using(var json = JsonDocument.Parse(created.Output))
                Assert.Equal(Path.GetFullPath(file), json.RootElement.GetProperty("file").GetString());

            //the table is listed, or reported as not supported: either way its name reads back as written
            using(var json = JsonDocument.Parse(objects.Output))
            {
                var texts = new List<string>();
                foreach(var item in json.RootElement.GetProperty("objects").EnumerateArray())
                    texts.Add(item.GetProperty("name").GetString());

                foreach(var item in json.RootElement.GetProperty("notSupported").EnumerateArray())
                    texts.Add(item.GetString());

                Assert.Contains(texts, IsCafe);
            }
        }
    }

    [Fact]
    public void HelpAndVersionJson()
    {
        using(var folder = new TestFolder())
        {
            using(var all = RunJson(folder, "help", "--json"))
                Assert.Equal(CommandHelp.GetAll().Count, all.RootElement.GetProperty("commands").GetArrayLength());

            using(var one = RunJson(folder, "help", "add", "--json"))
            {
                var command = Assert.Single(one.RootElement.GetProperty("commands").EnumerateArray());
                Assert.Equal("add", command.GetProperty("name").GetString());
                Assert.True(command.GetProperty("details").GetArrayLength() > 0);
            }

            using(var flag = RunJson(folder, "add", "--help", "--json"))
                Assert.Equal("add", flag.RootElement.GetProperty("commands")[0].GetProperty("name").GetString());

            using(var version = RunJson(folder, "version", "--json"))
                Assert.False(string.IsNullOrEmpty(version.RootElement.GetProperty("version").GetString()));

            var versionHelp = Cli.Run(folder, "help", "version");
            Assert.Equal(0, versionHelp.ExitCode);
            Assert.StartsWith("sharpfactory --version", versionHelp.Output, StringComparison.Ordinal);
        }
    }

    //a file the model no longer produces is deleted, a file whose content differs is changed
    [Fact]
    public void SyncReportsChangedAndDeletedFiles()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            var solution = folder.Combine("app", "Shop.slnx");
            Assert.Equal(0, Cli.Run(folder, "update", file, "--add", "Main.Store").ExitCode);
            Assert.Equal(0, Cli.Run(folder, "sync", file, solution).ExitCode);
            ExistingCommandsTests.RunSql(database, "ALTER TABLE Region ADD COLUMN Notes TEXT;");
            Assert.Equal(0, Cli.Run(folder, "update", file, "--remove", "Main.Store").ExitCode);

            var text = Cli.Run(folder, "sync", file, solution, "--preview", "--files");
            Assert.Contains("   changed: ", text.Output, StringComparison.Ordinal);
            Assert.Contains("   deleted: ", text.Output, StringComparison.Ordinal);
            Assert.Contains("Region", text.Output, StringComparison.Ordinal);

            using(var json = RunJson(folder, "sync", file, solution, "--preview", "--json"))
            {
                var changes = new List<string>();
                foreach(var change in json.RootElement.GetProperty("files").EnumerateArray())
                    changes.Add(change.GetProperty("change").GetString() + " " + change.GetProperty("path").GetString());

                Assert.Contains(changes, IsDeletedStoreFile);
                Assert.Contains(changes, IsChangedRegionFile);
            }
        }
    }

    [Fact]
    public void UpdateJsonSaysWhatTheDatabaseNoLongerHas()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out var database);
            Assert.Equal(0, Cli.Run(folder, "update", file, "--add", "Main.Store").ExitCode);
            ExistingCommandsTests.RunSql(database, "DROP TABLE Store;");

            var result = Cli.Run(folder, "update", file, "--json");

            Assert.Equal(0, result.ExitCode);
            using(var json = JsonDocument.Parse(result.Output))
            {
                var model = json.RootElement.GetProperty("models")[0];
                Assert.Equal("Main.Store", model.GetProperty("noLongerInDatabase")[0].GetProperty("name").GetString());
                Assert.Equal(0, model.GetProperty("removed").GetArrayLength());
                Assert.Equal(0, model.GetProperty("leftOut").GetArrayLength());
            }
        }
    }

    [Fact]
    public void SettingsJsonHasEachJsonSetting()
    {
        using(var folder = new TestFolder())
        {
            var file = CreateFile(folder, out _);

            using(var json = RunJson(folder, "settings", file, "--system-text-json", "yes", "--json"))
            {
                Assert.True(json.RootElement.GetProperty("settings").GetProperty("systemTextJson").GetBoolean());
                Assert.False(json.RootElement.GetProperty("settings").GetProperty("optimizeJson").GetBoolean());
            }

            using(var json = RunJson(folder, "settings", file, "--system-text-json", "no", "--optimize-json", "yes", "--json"))
            {
                Assert.False(json.RootElement.GetProperty("settings").GetProperty("systemTextJson").GetBoolean());
                Assert.True(json.RootElement.GetProperty("settings").GetProperty("optimizeJson").GetBoolean());
                Assert.False(json.RootElement.GetProperty("settings").GetProperty("typescript").GetBoolean());
            }

            using(var json = RunJson(folder, "settings", file, "--typescript", "yes", "--json"))
            {
                Assert.True(json.RootElement.GetProperty("settings").GetProperty("typescript").GetBoolean());
            }
        }
    }

    //a SQL Server model signs in with Windows or a login: the JSON says which, and the login's user
    [Fact]
    public void InfoJsonSaysHowASqlServerModelSignsIn()
    {
        using(var folder = new TestFolder())
        {
            var file = folder.Combine("srv.edmj");
            var container = ModelBuilder.CreateContainer("ShopApp", "Dependencies", 4, true);
            container.Models.Add(CreateSqlServerModel("Windows", null));
            container.Models.Add(CreateSqlServerModel("Login", "app"));
            ModelUtils.Save(container, file);

            using(var json = RunJson(folder, "info", file, "--json"))
            {
                var windows = json.RootElement.GetProperty("models")[0].GetProperty("database");
                var login = json.RootElement.GetProperty("models")[1].GetProperty("database");
                Assert.Equal("sqlserver", windows.GetProperty("kind").GetString());
                Assert.Equal("windows", windows.GetProperty("signIn").GetString());
                Assert.False(windows.TryGetProperty("user", out _));
                Assert.Equal("login", login.GetProperty("signIn").GetString());
                Assert.Equal("app", login.GetProperty("user").GetString());
                Assert.Equal("Shop", login.GetProperty("database").GetString());
            }
        }
    }

    private static Model CreateSqlServerModel(string name, string user)
    {
        var conInfo = new ConnectionInfo { Server = "localhost", Database = "Shop", User = user, Password = user == null ? null : "secret", DisableIntegratedSecurity = user != null };
        return new Model { Name = name, ConInfo = conInfo, Categories = Defaults.Categories(), Layers = Defaults.ModelLayers() };
    }

    private static bool IsDeletedStoreFile(string change)
    {
        return change.StartsWith("deleted ", StringComparison.Ordinal) && change.Contains("Store", StringComparison.Ordinal);
    }

    private static bool IsChangedRegionFile(string change)
    {
        return change.StartsWith("changed ", StringComparison.Ordinal) && change.Contains("Region", StringComparison.Ordinal);
    }

    private static bool IsCafe(string text)
    {
        return text.Contains("Main.Caf\u00e9", StringComparison.Ordinal);
    }

    private static void AssertAscii(string text)
    {
        foreach(var c in text)
            Assert.True(c < 128, $"not ASCII: {c}");
    }

    private static JsonDocument RunJson(TestFolder folder, params string[] args)
    {
        var result = Cli.Run(folder, args);
        Assert.True(result.ExitCode == 0, result.Error);
        return JsonDocument.Parse(result.Output);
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
