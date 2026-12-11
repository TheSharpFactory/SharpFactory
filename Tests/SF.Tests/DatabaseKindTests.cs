#region Usings
using SF.Engine;
using SF.Models;
using SF.Utils;
using Xunit;
using CodeGenCommon = SF.CodeGeneration.Common;
#endregion

namespace SF.Tests;

/// <summary>
/// The database type of a model (ConnectionInfo.Kind): SQL Server is never written to the model file, SQLite is, a
/// copy keeps it, and the generator reads it per model file.
/// </summary>
public sealed class DatabaseKindTests
{
    [Fact]
    public void ACopyOfTheConnectionKeepsTheKind()
    {
        var conInfo = new ConnectionInfo { Server = "shop.db", Database = "shop", Kind = DatabaseKind.Sqlite };

        Assert.Equal(DatabaseKind.Sqlite, conInfo.Clone().Kind);
    }

    [Fact]
    public void SqlServerIsNotWrittenAndSqliteIsWrittenAndReadBack()
    {
        var sqlServer = CreateModel("SqlServerModel", DatabaseKind.SqlServer);
        Assert.DoesNotContain("\"Kind\"", ModelUtils.ToJson(sqlServer), System.StringComparison.Ordinal);

        using(var folder = new TestFolder())
        {
            var container = ModelBuilder.CreateContainer("SFTest", "DataAccess", 4, true);
            container.Models.Add(CreateModel("SqliteModel", DatabaseKind.Sqlite));
            var file = folder.Combine("kind.edmj");
            ModelUtils.Save(container, file);

            Assert.Contains("\"Kind\":1", System.IO.File.ReadAllText(file), System.StringComparison.Ordinal);
            Assert.Equal(DatabaseKind.Sqlite, ModelUtils.Load(file).Models[0].ConInfo.Kind);
        }
    }

    [Fact]
    public void AModelFileIsSqliteOnlyWhenItHasModelsAndAllAreSqlite()
    {
        var empty = ModelBuilder.CreateContainer("SFTest", "DataAccess", 4, true);
        Assert.False(CodeGenCommon.IsSqlite(empty));

        var sqlServer = ModelBuilder.CreateContainer("SFTest", "DataAccess", 4, true);
        sqlServer.Models.Add(CreateModel("A", DatabaseKind.SqlServer));
        Assert.False(CodeGenCommon.IsSqlite(sqlServer));

        var mixed = ModelBuilder.CreateContainer("SFTest", "DataAccess", 4, true);
        mixed.Models.Add(CreateModel("A", DatabaseKind.Sqlite));
        mixed.Models.Add(CreateModel("B", DatabaseKind.SqlServer));
        Assert.False(CodeGenCommon.IsSqlite(mixed));

        var sqlite = ModelBuilder.CreateContainer("SFTest", "DataAccess", 4, true);
        sqlite.Models.Add(CreateModel("A", DatabaseKind.Sqlite));
        sqlite.Models.Add(CreateModel("B", DatabaseKind.Sqlite));
        Assert.True(CodeGenCommon.IsSqlite(sqlite));
    }

    [Fact]
    public void SqlServerKeepsItsSingleUsingAndSqliteGetsTheAliases()
    {
        var sqlServer = ModelBuilder.CreateContainer("SFTest", "DataAccess", 4, true);
        sqlServer.Models.Add(CreateModel("A", DatabaseKind.SqlServer));
        var sqlServerUsings = CodeGenCommon.CreateDataClientUsings(sqlServer);
        Assert.Single(sqlServerUsings);
        Assert.Equal("Microsoft.Data.SqlClient", sqlServerUsings[0].Name);
        Assert.False(sqlServerUsings[0].AliasRequired);

        var sqlite = ModelBuilder.CreateContainer("SFTest", "DataAccess", 4, true);
        sqlite.Models.Add(CreateModel("A", DatabaseKind.Sqlite));
        var sqliteUsings = CodeGenCommon.CreateDataClientUsings(sqlite);
        Assert.Equal(5, sqliteUsings.Count);
        Assert.Equal("Microsoft.Data.Sqlite", sqliteUsings[0].Name);
        Assert.Equal("SqlDataReader", sqliteUsings[3].Alias);
        Assert.Equal("Microsoft.Data.Sqlite.SqliteDataReader", sqliteUsings[3].Name);
        Assert.True(sqliteUsings[3].AliasRequired);
    }

    private static Model CreateModel(string name, DatabaseKind kind)
    {
        return new Model
        {
            Name = name,
            ConInfo = new ConnectionInfo { Server = "localhost", Database = "Shop", Kind = kind },
            Categories = Defaults.Categories(),
            Layers = Defaults.ModelLayers(),
        };
    }
}
