#region Usings
using System;
using System.Collections.Generic;
using System.IO;
using SF.Engine;
using SF.Models;
using SF.Tests;
using SF.Utils;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The connection information, the reading of the database objects and building a model (SqliteModelBuilder).
/// </summary>
public sealed class SqliteModelBuilderTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id));
CREATE TABLE Unselected (Id INTEGER PRIMARY KEY);
CREATE TABLE ""bad-name"" (Id INTEGER PRIMARY KEY);
CREATE TABLE Loose (Id INT, Anything ANY) STRICT;
CREATE VIEW StoreView AS SELECT Id, RegionId FROM Store;
CREATE VIEW ""bad view!"" AS SELECT Id FROM Region;
";

    private sealed class CollectingLog : IProgressLog
    {
        public List<string> Messages { get; } = new List<string>();

        public void Info(string message)
        {
            Messages.Add(message);
        }

        public void Error(string message, string userMessage)
        {
            Messages.Add("ERROR " + message);
        }
    }

    [Fact]
    public void TheConnectionInfoServerIsTheFullPath()
    {
        var conInfo = SqliteModelBuilder.CreateConnectionInfo(Path.Combine("some", "..", "shop.db"));

        Assert.Equal(Path.GetFullPath("shop.db"), conInfo.Server);
        Assert.Equal("shop", conInfo.Database);
    }

    [Fact]
    public void TheConnectionInfoDatabaseIsCleaned()
    {
        Assert.Equal("my_shop_v2", SqliteModelBuilder.CreateConnectionInfo("my-shop.v2.db").Database);
        Assert.Equal("my shop_1", SqliteModelBuilder.CreateConnectionInfo("my shop_1.db").Database);
        Assert.Equal("___", SqliteModelBuilder.CreateConnectionInfo("@#$.db").Database);
        Assert.Equal("Sqlite", SqliteModelBuilder.CreateConnectionInfo("   .db").Database);
        Assert.Equal("Sqlite", SqliteModelBuilder.CreateConnectionInfo(".db").Database);
    }

    [Fact]
    public void TheConnectionInfoPassesTheModelFileChecks()
    {
        var conInfo = SqliteModelBuilder.CreateConnectionInfo("my-shop.v2.db");

        Assert.True(NameRules.IsSupportedObjectName(conInfo.Database));
        Assert.False(string.IsNullOrWhiteSpace(conInfo.Server));
    }

    [Fact]
    public void TablesAndViewsAreReadSortedUnderMain()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "read.db", _script);
            var categories = SqliteModelBuilder.ReadDatabaseObjects(path);

            var tables = categories.GetByName(DbCategoryNames.Entities).Schemas;
            Assert.Single(tables);
            var main = tables.GetByName("Main");
            Assert.Equal(DbObjectType.Table, main.CategoryType);
            Assert.Equal(new[] { "Region", "Store", "Unselected" }, GetNames(main.Objects));
            Assert.Equal("Main", main.Objects[0].SchemaName);
            Assert.Equal(DbObjectType.Table, main.Objects[0].Type);

            var views = categories.GetByName(DbCategoryNames.Views).Schemas;
            Assert.Single(views);
            Assert.Equal(new[] { "StoreView" }, GetNames(views.GetByName("Main").Objects));
            Assert.Equal(DbObjectType.View, views.GetByName("Main").Objects[0].Type);
        }
    }

    [Fact]
    public void SqliteSequenceIsNotListed()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "seq.db", _script);
            var categories = SqliteModelBuilder.ReadDatabaseObjects(path);

            foreach(var o in categories.GetByName(DbCategoryNames.Entities).Schemas.GetByName("Main").Objects)
                Assert.NotEqual("sqlite_sequence", o.Name);
        }
    }

    [Fact]
    public void ObjectsThatCannotBeUsedAreLeftOutWithTheirReason()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "left.db", _script);
            var categories = SqliteModelBuilder.ReadDatabaseObjects(path);

            //tables first, then views, as the SQL Server reader lists them
            var expected = new[]
            {
                "Tables: Main.bad-name (the name has characters that are not supported)",
                "Tables: Main.Loose (column 'Anything' has the type ANY, which is not supported)",
                "Views: Main.bad view! (the name has characters that are not supported)",
            };
            Assert.Equal(expected, categories.NotSupported);

            var main = categories.GetByName(DbCategoryNames.Entities).Schemas.GetByName("Main");
            Assert.False(main.Objects.Contains("bad-name"));
            Assert.False(main.Objects.Contains("Loose"));
        }
    }

    //SQLite lets a table be dropped under a view: the view is left out with the reason, and the rest still builds
    [Fact]
    public void AViewThatCannotBeReadIsLeftOutAndTheRestBuilds()
    {
        using(var folder = new TestFolder())
        {
            var script = "CREATE TABLE Gone (Id INTEGER PRIMARY KEY); CREATE VIEW Broken AS SELECT Id FROM Gone; DROP TABLE Gone; CREATE TABLE Other (Id INTEGER PRIMARY KEY);";
            var path = SqliteTestDatabase.Create(folder, "broken.db", script);
            var categories = SqliteModelBuilder.ReadDatabaseObjects(path);

            Assert.Single(categories.NotSupported);
            Assert.StartsWith("Views: Main.Broken (its columns cannot be read: ", categories.NotSupported[0], StringComparison.Ordinal);
            Assert.Empty(categories.GetByName(DbCategoryNames.Views).Schemas);

            SelectAll(categories);
            var model = SqliteModelBuilder.Populate("M", SqliteModelBuilder.CreateConnectionInfo(path), Defaults.ModelLayers(), categories, NullProgressLog.Instance, new List<string>());
            Assert.True(model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities.Contains("Other"));
        }
    }

    [Fact]
    public void TheFileIsNotLockedAfterReadingOrBuilding()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "free.db", _script);
            var categories = SqliteModelBuilder.ReadDatabaseObjects(path);
            SelectAll(categories);
            SqliteModelBuilder.Populate("M", SqliteModelBuilder.CreateConnectionInfo(path), Defaults.ModelLayers(), categories, NullProgressLog.Instance, new List<string>());

            File.Delete(path);
            Assert.False(File.Exists(path));
        }
    }

    [Fact]
    public void ThereAreNoProceduresFunctionsOrSequences()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "none.db", _script);
            var categories = SqliteModelBuilder.ReadDatabaseObjects(path);

            Assert.Empty(categories.GetByName(DbCategoryNames.Procs).Schemas);
            Assert.Empty(categories.GetByName(DbCategoryNames.Funcs).Schemas);
            Assert.Empty(categories.GetByName(DbCategoryNames.Seqs).Schemas);
        }
    }

    [Fact]
    public void PopulateBuildsTheSelectedObjects()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "model.db", _script);
            var notSupported = new List<string>();
            var model = CreateModel(path, notSupported, new CollectingLog());

            var entities = model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities;
            Assert.NotNull(entities.GetByName("Region"));
            Assert.NotNull(entities.GetByName("Store"));

            var region = entities.GetByName("Region");
            Assert.Equal(YesOrNo.Yes, region.HId);
            Assert.Equal(YesOrNo.Yes, region.Ps.GetByStoreName("Id").Ide);

            var store = entities.GetByName("Store");
            Assert.Single(store.NPs);
            Assert.Equal("Region", store.NPs[0].N);
            Assert.Equal(NavPropertyEnd.Parent, store.NPs[0].End);
            Assert.Single(model.FKeys);

            var views = model.Categories.GetByName(CategoryNames.Views).Schemas.GetByName("Main").Views;
            Assert.NotNull(views.GetByName("StoreView"));
        }
    }

    [Fact]
    public void OnlySelectedObjectsAreBuilt()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "selected.db", _script);
            var categories = SqliteModelBuilder.ReadDatabaseObjects(path);
            SelectAll(categories);
            categories.GetByName(DbCategoryNames.Entities).Schemas.GetByName("Main").Objects.GetByName("Unselected").IsSelected = false;
            var conInfo = SqliteModelBuilder.CreateConnectionInfo(path);

            var model = SqliteModelBuilder.Populate("M", conInfo, Defaults.ModelLayers(), categories, NullProgressLog.Instance, new List<string>());

            var entities = model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities;
            Assert.False(entities.Contains("Unselected"));
            Assert.NotNull(entities.GetByName("Region"));
        }
    }

    [Fact]
    public void TheNotSupportedRecordsGoToTheListWhenItIsGiven()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "list.db", _script);
            var notSupported = new List<string>();
            var log = new CollectingLog();
            CreateModel(path, notSupported, log);

            var expected = SqliteModelBuilder.ReadDatabaseObjects(path).NotSupported;
            Assert.Equal(expected.Count, notSupported.Count);
            foreach(var record in expected)
                Assert.Contains(record, notSupported);

            foreach(var message in log.Messages)
                Assert.DoesNotContain("Not supported, left out", message);
        }
    }

    [Fact]
    public void TheNotSupportedRecordsGoToTheLogWithoutAList()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "log.db", _script);
            var log = new CollectingLog();
            CreateModel(path, null, log);

            var expected = SqliteModelBuilder.ReadDatabaseObjects(path).NotSupported;
            Assert.Equal("Starting Model Generation Engine.....", log.Messages[0]);
            foreach(var record in expected)
                Assert.Contains("Not supported, left out: " + record, log.Messages);
        }
    }

    [Fact]
    public void ASavedModelPassesTheChecksAndReloadsTheSame()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "saved.db", _script);
            var model = CreateModel(path, new List<string>(), NullProgressLog.Instance);
            var container = ModelBuilder.CreateContainer("Shop", "Dependencies", 4, true);
            container.Models.Add(model);
            var file = folder.Combine("saved.edmj");
            ModelUtils.Save(container, file);

            var loaded = ModelFileCheck.Load(file, out var problem);
            Assert.Null(problem);
            Assert.NotNull(loaded);
            Assert.Empty(ModelNameCheck.Find(loaded));
            Assert.Empty(ModelNameCheck.Find(container));
            Assert.Equal(ModelUtils.ToJson(model), ModelUtils.ToJson(loaded.Models[0]));
            Assert.Equal(ModelUtils.ToJson(model), ModelUtils.ToJson(ModelUtils.Load(file).Models[0]));
        }
    }

    private static Model CreateModel(string path, List<string> notSupported, IProgressLog log)
    {
        var categories = SqliteModelBuilder.ReadDatabaseObjects(path);
        SelectAll(categories);
        var conInfo = SqliteModelBuilder.CreateConnectionInfo(path);
        return SqliteModelBuilder.Populate("Shop", conInfo, Defaults.ModelLayers(), categories, log, notSupported);
    }

    private static void SelectAll(DBObjectCategoryCollection categories)
    {
        foreach(var category in categories)
        {
            foreach(var schema in category.Schemas)
            {
                foreach(var o in schema.Objects)
                    o.IsSelected = true;
            }
        }
    }

    private static string[] GetNames(DbObjectCollection objects)
    {
        var names = new List<string>();
        foreach(var o in objects)
            names.Add(o.Name);

        return names.ToArray();
    }
}
