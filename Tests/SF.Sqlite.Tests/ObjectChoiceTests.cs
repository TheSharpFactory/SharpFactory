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
/// Choosing objects by name and building or updating a model with them, through <see cref="IModelSource"/>: the steps
/// of the app's wizards without the window, as the command line runs them.
/// </summary>
public sealed class ObjectChoiceTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id));
CREATE TABLE Old (Id INTEGER PRIMARY KEY);
CREATE VIEW RegionNames AS SELECT Id, Name FROM Region;
";

    [Fact]
    public void ANewModelHasTheChosenObjects()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "new.db", _script);
            var source = (IModelSource)ModelReaders.Instance;
            var conInfo = SqliteModelBuilder.CreateConnectionInfo(path);

            Assert.True(source.ValidateConnection(conInfo, out _));
            var categories = source.Read(conInfo);
            Assert.Equal(0, ObjectSelection.CountSelected(categories));

            var notFound = ObjectSelection.Select(categories, new List<string> { "Main.Region", "main.regionnames" }, true);
            Assert.Empty(notFound);
            Assert.Equal(2, ObjectSelection.CountSelected(categories));

            var model = source.Populate("Shop", conInfo, Defaults.ModelLayers(), categories, NullProgressLog.Instance, null);

            var entities = model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities;
            Assert.Single(entities);
            Assert.True(entities.Contains("Region"));
            Assert.Single(model.Categories.GetByName(CategoryNames.Views).Schemas.GetByName("Main").Views);
        }
    }

    [Fact]
    public void SelectAllChoosesEveryObject()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "all.db", _script);
            var categories = ModelReaders.Instance.Read(SqliteModelBuilder.CreateConnectionInfo(path));

            ObjectSelection.SelectAll(categories);

            Assert.Equal(4, ObjectSelection.CountSelected(categories));
        }
    }

    //a name is Schema.Name: a bare name or a missing object comes back, in the order given
    [Fact]
    public void NamesThatMatchNoObjectAreReturned()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "names.db", _script);
            var categories = ModelReaders.Instance.Read(SqliteModelBuilder.CreateConnectionInfo(path));

            var notFound = ObjectSelection.Select(categories, new List<string> { "Main.Nope", "Region", "Main.Store" }, true);

            Assert.Equal(new List<string> { "Main.Nope", "Region" }, notFound);
            Assert.Equal(1, ObjectSelection.CountSelected(categories));
        }
    }

    //the update's choice: a new table comes in, an unselected one goes out, the rest stays
    [Fact]
    public void AnUpdateAddsAndRemovesTheChosenObjects()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "update.db", _script);
            var container = CreateContainer(path);
            var model = container.Models[0];
            RunSql(path, "CREATE TABLE Fresh (Id INTEGER PRIMARY KEY);");

            var result = ModelUpdater.Update(container, model, NullProgressLog.Instance, ModelReaders.Instance, new List<string> { "main.fresh" }, new List<string> { "Main.Old" });

            var entities = result.Model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities;
            Assert.True(result.IsChanged);
            Assert.True(entities.Contains("Fresh"));
            Assert.False(entities.Contains("Old"));
            Assert.True(entities.Contains("Region"));
            Assert.True(entities.Contains("Store"));
            Assert.Equal(new List<string> { "Tables: Main.Old" }, result.Removed);
            Assert.Empty(result.NotFound);
            Assert.Same(result.Model, container.Models[0]);
        }
    }

    //adding an object the model has and removing one it does not have change nothing
    [Fact]
    public void AnUpdateWithTheModelsOwnChoiceChangesNothing()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "same.db", _script);
            var container = CreateContainer(path);
            var model = container.Models[0];

            var result = ModelUpdater.Update(container, model, NullProgressLog.Instance, ModelReaders.Instance, new List<string> { "Main.Region" }, new List<string> { "Main.RegionNames" });

            Assert.False(result.IsChanged);
            Assert.Empty(result.Removed);
        }
    }

    private static ModelContainer CreateContainer(string path)
    {
        var conInfo = SqliteModelBuilder.CreateConnectionInfo(path);
        var categories = ModelReaders.Instance.Read(conInfo);
        ObjectSelection.Select(categories, new List<string> { "Main.Region", "Main.Store", "Main.Old" }, true);
        var model = ModelReaders.Instance.Populate("Shop", conInfo, Defaults.ModelLayers(), categories, NullProgressLog.Instance, null);
        var container = ModelBuilder.CreateContainer("ShopApp", "Dependencies", 4, true);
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
