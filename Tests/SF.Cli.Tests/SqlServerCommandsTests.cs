#region Usings
using SF.Engine;
using SF.Models;
using SF.Tests;
using System;
using System.Text.Json;
using Xunit;
#endregion

namespace SF.Cli.Tests;

/// <summary>
/// databases and new on SQL Server: the test database of SHARPFACTORY_DOCS_DB ("server;database" signs in with
/// Windows, "server;database;user;password" with a login, as CI sets it).
/// </summary>
public sealed class SqlServerCommandsTests
{
    private const string _variable = "SHARPFACTORY_DOCS_DB";

    [Fact]
    public void DatabasesListsTheTestDatabase()
    {
        var setting = ReadSetting();
        using(var folder = new TestFolder())
        {
            var result = Cli.RunWithPassword(folder, setting.Password, AddLogin(setting, "databases", "--server", setting.Server));

            Assert.Equal(0, result.ExitCode);
            Assert.Contains(setting.Database, result.Output.Split(Environment.NewLine));
        }
    }

    [Fact]
    public void DatabasesJsonListsTheTestDatabase()
    {
        var setting = ReadSetting();
        using(var folder = new TestFolder())
        {
            var result = Cli.RunWithPassword(folder, setting.Password, AddLogin(setting, "databases", "--server", setting.Server, "--json"));

            Assert.Equal(0, result.ExitCode);
            using(var json = JsonDocument.Parse(result.Output))
            {
                var found = false;
                foreach(var database in json.RootElement.GetProperty("databases").EnumerateArray())
                    found |= database.GetString() == setting.Database;

                Assert.True(found);
            }
        }
    }

    [Fact]
    public void NewBuildsAModelFromTheChosenTables()
    {
        var setting = ReadSetting();
        using(var folder = new TestFolder())
        {
            var file = folder.Combine("docs.edmj");
            var args = AddLogin(setting, "new", file, "Docs", "--root-namespace", "ShopApp", "--server", setting.Server, "--database", setting.Database, "--objects", "Coverage.Employee,coverage.categories");

            var result = Cli.RunWithPassword(folder, setting.Password, args);

            Assert.True(result.ExitCode == 0, result.Error);
            var model = Assert.Single(ModelCommandsTests.Load(file).Models);
            Assert.Equal(DatabaseKind.SqlServer, model.ConInfo.Kind);
            Assert.Equal(setting.Database, model.ConInfo.Database);
            Assert.Equal(setting.User, model.ConInfo.User);
            Assert.Equal(new[] { "Tables: Coverage.Categories", "Tables: Coverage.Employee" }, ModelUpdater.ObjectNames(model).ToArray());
        }
    }

    //show for what only SQL Server has: a procedure's parameters, a function's return, a sequence
    [Fact]
    public void ShowDescribesAProcedureAFunctionAndASequence()
    {
        var setting = ReadSetting();
        using(var folder = new TestFolder())
        {
            var file = folder.Combine("docs.edmj");
            var args = AddLogin(setting, "new", file, "Docs", "--root-namespace", "ShopApp", "--server", setting.Server, "--database", setting.Database, "--objects", "Coverage.GetEmployees,Coverage.FullName,Coverage.InvoiceNumber");
            var created = Cli.RunWithPassword(folder, setting.Password, args);
            Assert.True(created.ExitCode == 0, created.Error);

            var procedure = ShowJson(folder, file, "Coverage.GetEmployees");
            var function = ShowJson(folder, file, "coverage.fullname");
            var sequence = ShowJson(folder, file, "Coverage.InvoiceNumber");

            Assert.Equal("procedure", procedure.GetProperty("type").GetString());
            Assert.Equal(JsonValueKind.Array, procedure.GetProperty("parameters").ValueKind);
            //as the Models page shows a return column: the store type, and the size apart
            var id = procedure.GetProperty("returnColumns")[0];
            Assert.Equal("Id", id.GetProperty("name").GetString());
            Assert.Equal("int", id.GetProperty("storeType").GetString());
            Assert.Equal(4, id.GetProperty("maxLength").GetInt32());
            Assert.Equal("function", function.GetProperty("type").GetString());
            Assert.False(string.IsNullOrEmpty(function.GetProperty("returns").GetString()));
            Assert.True(function.GetProperty("parameters").GetArrayLength() > 0);
            Assert.False(string.IsNullOrEmpty(function.GetProperty("parameters")[0].GetProperty("mode").GetString()));
            Assert.Equal("sequence", sequence.GetProperty("type").GetString());
            Assert.Contains("(", sequence.GetProperty("returns").GetString(), StringComparison.Ordinal);
        }
    }

    private static JsonElement ShowJson(TestFolder folder, string file, string name)
    {
        var result = Cli.Run(folder, "show", file, name, "--json");
        Assert.True(result.ExitCode == 0, result.Error);
        using(var json = JsonDocument.Parse(result.Output))
            return json.RootElement.GetProperty("objects")[0].Clone();
    }

    private static DocsSetting ReadSetting()
    {
        var value = Environment.GetEnvironmentVariable(_variable);
        if(string.IsNullOrWhiteSpace(value) || value.IndexOf(';') < 0)
            Assert.Skip($"{_variable} is not set to \"server;database\".");

        var parts = value.Split(';');
        var setting = new DocsSetting { Server = parts[0], Database = parts[1] };
        if(parts.Length >= 4)
        {
            setting.User = parts[2];
            setting.Password = parts[3];
        }

        return setting;
    }

    /// <summary>
    /// The arguments, with --user when the setting has a login.
    /// </summary>
    private static string[] AddLogin(DocsSetting setting, params string[] args)
    {
        if(setting.User == null)
            return args;

        var result = new string[args.Length + 2];
        args.CopyTo(result, 0);
        result[args.Length] = "--user";
        result[args.Length + 1] = setting.User;
        return result;
    }

    private sealed class DocsSetting
    {
        public string Server { get; set; }
        public string Database { get; set; }
        public string User { get; set; }
        public string Password { get; set; }
    }
}
