#region Usings
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using SF.Engine;
using SF.Models;
using SF.Tests;
using SF.Utils;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// Updating a SQLite model from its file, through ModelUpdater and ModelReaders.
/// </summary>
public sealed class SqliteModelUpdaterTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id));
CREATE TABLE Old (Id INTEGER PRIMARY KEY);
CREATE TABLE Unselected (Id INTEGER PRIMARY KEY);
";

    [Fact]
    public void AnAddedColumnAndADroppedTableAreFound()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "update.db", _script);
            var container = CreateContainer(path, "Unselected");
            var model = container.Models[0];

            RunSql(path, "ALTER TABLE Region ADD COLUMN Notes TEXT; DROP TABLE Old;");
            var result = ModelUpdater.Update(container, model, NullProgressLog.Instance, ModelReaders.Instance);

            Assert.True(result.IsChanged);
            Assert.Equal(DatabaseKind.Sqlite, result.Model.ConInfo.Kind);
            Assert.Equal(path, result.Model.ConInfo.Server);
            Assert.Contains("Tables: Main.Old", result.Removed);
            Assert.Same(result.Model, container.Models[0]);

            var entities = result.Model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities;
            Assert.True(entities.GetByName("Region").Ps.Contains("Notes"));
            Assert.False(entities.Contains("Old"));
        }
    }

    [Fact]
    public void ATableTheModelDoesNotHaveStaysOut()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "stays.db", _script);
            var container = CreateContainer(path, "Unselected");

            RunSql(path, "CREATE TABLE Fresh (Id INTEGER PRIMARY KEY);");
            var result = ModelUpdater.Update(container, container.Models[0], NullProgressLog.Instance, ModelReaders.Instance);

            var entities = result.Model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities;
            Assert.False(entities.Contains("Unselected"));
            Assert.False(entities.Contains("Fresh"));
            Assert.True(entities.Contains("Region"));
            Assert.Empty(result.Removed);
        }
    }

    [Fact]
    public void TheJsonNamesCarryOver()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "json.db", _script);
            var container = CreateContainer(path, "Unselected");
            var model = container.Models[0];
            var region = model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities.GetByName("Region");
            region.Ps.GetByName("Name").JN = "Q";
            region.JL = "Q";

            var result = ModelUpdater.Update(container, model, NullProgressLog.Instance, ModelReaders.Instance);

            var updated = result.Model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities.GetByName("Region");
            Assert.Equal("Q", updated.Ps.GetByName("Name").JN);
            Assert.Equal("Q", updated.JL);
        }
    }

    [Fact]
    public void TheNotSupportedRecordsOfTheModelsObjectsAreReported()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "records.db", _script);
            var container = CreateContainer(path, "Unselected");
            var model = container.Models[0];

            //the table now has a column type the model cannot use: it drops out with its reason, not as removed
            RunSql(path, "DROP TABLE Old; CREATE TABLE Old (Id INT, Anything ANY) STRICT;");
            var result = ModelUpdater.Update(container, model, NullProgressLog.Instance, ModelReaders.Instance);

            Assert.Empty(result.Removed);
            Assert.Single(result.NotSupported);
            Assert.StartsWith("Tables: Main.Old (", result.NotSupported[0], System.StringComparison.Ordinal);
        }
    }

    //a selected view stays and picks up a new column; the model keeps its layers and its place among the file's models
    [Fact]
    public void AViewTheLayersAndTheModelsPlaceAreKept()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "view.db", _script + "CREATE VIEW RegionNames AS SELECT Id, Name FROM Region;");
            var container = CreateContainer(path, "Unselected");
            var model = container.Models[0];
            model.Layers.Entity.Namespace = "My.Custom.Entity";
            container.Models.Insert(0, CreateOtherModel("Before", path));
            container.Models.Add(CreateOtherModel("After", path));

            RunSql(path, "DROP VIEW RegionNames; CREATE VIEW RegionNames AS SELECT Id, Name, Name AS Label FROM Region;");
            var result = ModelUpdater.Update(container, model, NullProgressLog.Instance, ModelReaders.Instance);

            var view = FindByStoreName(result.Model.Categories.GetByName(CategoryNames.Views).Schemas.GetByName("Main").Views, "RegionNames");
            Assert.NotNull(view);
            Assert.True(view.Ps.Contains("Label"));
            Assert.Equal("My.Custom.Entity", result.Model.Layers.Entity.Namespace);
            Assert.Equal(3, container.Models.Count);
            Assert.Equal("Before", container.Models[0].Name);
            Assert.Same(result.Model, container.Models[1]);
            Assert.Equal("After", container.Models[2].Name);
        }
    }

    private static Model CreateOtherModel(string name, string path)
    {
        return new Model { Name = name, ConInfo = SqliteModelBuilder.CreateConnectionInfo(path), Categories = Defaults.Categories(), Layers = Defaults.ModelLayers() };
    }

    private static Entity FindByStoreName(EntityCollection entities, string storeName)
    {
        foreach(var entity in entities)
        {
            if(entity.SN == storeName)
                return entity;
        }

        return null;
    }

    private static ModelContainer CreateContainer(string path, string unselectedTable)
    {
        var categories = SqliteModelBuilder.ReadDatabaseObjects(path);
        foreach(var category in categories)
        {
            foreach(var schema in category.Schemas)
            {
                foreach(var o in schema.Objects)
                    o.IsSelected = o.Name != unselectedTable;
            }
        }

        var conInfo = SqliteModelBuilder.CreateConnectionInfo(path);
        var model = SqliteModelBuilder.Populate("Shop", conInfo, Defaults.ModelLayers(), categories, NullProgressLog.Instance, new List<string>());
        var container = ModelBuilder.CreateContainer("Shop", "Dependencies", 4, true);
        container.Models.Add(model);
        return container;
    }

    private static void RunSql(string path, string sql)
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
