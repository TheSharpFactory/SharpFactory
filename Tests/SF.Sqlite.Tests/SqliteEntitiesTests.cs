#region Usings
using System;
using System.Collections.Generic;
using SF.Models;
using SF.Tests;
using SF.Utils;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The entities, properties, primary and unique keys the model gets (SqliteEntities.cs).
/// </summary>
public sealed class SqliteEntitiesTests
{
    private const string _script = @"
CREATE TABLE Item (Id INTEGER PRIMARY KEY, Name nvarchar(50) NOT NULL, Note TEXT, Qty int DEFAULT 0, Code TEXT UNIQUE);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, Title TEXT);
CREATE TABLE Plain (A INT, B INT);
CREATE TABLE ""Order Line"" (Id INTEGER PRIMARY KEY, Qty int);
CREATE VIEW ItemView AS SELECT Id, Name FROM Item;
CREATE TRIGGER Store_Insert AFTER INSERT ON store BEGIN SELECT 1; END;
CREATE TRIGGER Item_Insert AFTER INSERT ON Item BEGIN SELECT 1; END;
";

    private const string _unsupportedScript = @"
CREATE TABLE Good (Id INTEGER PRIMARY KEY);
CREATE TABLE ""Caf" + "\u00e9" + @""" (Id INTEGER PRIMARY KEY);
CREATE TABLE ""Odd.Column"" (Id INTEGER PRIMARY KEY, ""a.b"" INT);
CREATE TABLE Underscore (Id INTEGER PRIMARY KEY, ""_"" INT);
";

    [Fact]
    public void TablesBecomeEntitiesWithPropertiesAndKeys()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "entities.db", _script);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var model = CreateModel();
                var schemas = CreateSchemas(new[] { "Item", "Order Line", "Plain", "Store" }, new string[0]);

                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, schemas, ModelObjectType.Entities, new List<string>());

                var cat = model.Categories.GetByName(CategoryNames.Entities);
                Assert.Single(cat.Schemas);
                var schema = cat.Schemas.GetByName(SqliteSchema.SchemaName);
                Assert.Equal(SqliteSchema.SchemaName, schema.Name);
                Assert.Equal(4, schema.Entities.Count);

                var item = schema.Entities.GetByName("Item");
                Assert.Equal("Item", item.SN);
                Assert.Equal(5, item.Ps.Count);
                Assert.Equal("Id", item.Ps[0].SN);
                Assert.Equal("Name", item.Ps[1].SN);
                Assert.Equal("Note", item.Ps[2].SN);
                Assert.Equal("Qty", item.Ps[3].SN);
                Assert.Equal("Code", item.Ps[4].SN);
                Assert.Equal(Lookup.GetTypeId("nvarchar"), item.Ps[1].TId);
                Assert.Equal(YesOrNo.No, item.Ps[1].Nul);
                Assert.Equal(YesOrNo.Yes, item.Ps[2].Nul);
                Assert.Equal("((0))", item.Ps[3].Def);

                Assert.NotNull(item.PK);
                Assert.Equal("PK_Item", item.PK.N);
                Assert.Single(item.PK.Ps);
                Assert.Equal(item.Ps.GetByStoreName("Id").N, item.PK.Ps[0].N);

                Assert.Single(item.UKs);
                Assert.Single(item.UKs[0].Ps);
                Assert.Equal(item.Ps.GetByStoreName("Code").N, item.UKs[0].Ps[0].N);

                var plain = schema.Entities.GetByName("Plain");
                Assert.Null(plain.PK);
                Assert.Null(plain.UKs);
            }
        }
    }

    [Fact]
    public void ViewsGoToTheViewsCategory()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "entities.db", _script);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var model = CreateModel();
                var schemas = CreateSchemas(new string[0], new[] { "ItemView" });

                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, schemas, ModelObjectType.Views, new List<string>());

                Assert.Empty(model.Categories.GetByName(CategoryNames.Entities).Schemas);
                var schema = model.Categories.GetByName(CategoryNames.Views).Schemas.GetByName(SqliteSchema.SchemaName);
                Assert.Equal(ModelObjectType.Views, schema.Type);
                Assert.Single(schema.Views);
                var view = schema.Views.GetByName("ItemView");
                Assert.Equal(2, view.Ps.Count);
                Assert.Equal("Id", view.Ps[0].SN);
                Assert.Equal("Name", view.Ps[1].SN);
                Assert.Null(view.PK);
            }
        }
    }

    //Store_Insert is written "ON store": it still belongs to the table Store
    [Fact]
    public void TablesWithATriggerHaveIt()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "entities.db", _script);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var model = CreateModel();
                var schemas = CreateSchemas(new[] { "Item", "Order Line", "Plain", "Store" }, new string[0]);

                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, schemas, ModelObjectType.Entities, new List<string>());

                var schema = model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName(SqliteSchema.SchemaName);
                Assert.Equal(YesOrNo.Yes, schema.Entities.GetByName("Item").HTr);
                Assert.Equal(YesOrNo.Yes, schema.Entities.GetByName("Store").HTr);
                Assert.Equal(YesOrNo.No, schema.Entities.GetByName("Plain").HTr);
                Assert.Equal(YesOrNo.No, schema.Entities.GetByName("Order_Line").HTr);
            }
        }
    }

    [Fact]
    public void ANameWithASpaceBecomesAnEntityNameWithAnUnderscore()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "entities.db", _script);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var model = CreateModel();
                var schemas = CreateSchemas(new[] { "Order Line" }, new string[0]);

                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, schemas, ModelObjectType.Entities, new List<string>());

                var schema = model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName(SqliteSchema.SchemaName);
                var entity = schema.Entities[0];
                Assert.Equal("Order Line", entity.SN);
                Assert.Equal(SF.Models.Utils.GenerateEntityName("Order Line"), entity.N);
                Assert.Equal("Order_Line", entity.N);
                Assert.Equal("PK_Order Line".Replace(' ', '_'), entity.PK.N);
            }
        }
    }

    [Fact]
    public void UnsupportedNamesAreLeftOutWithTheMessage()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "unsupported.db", _unsupportedScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var model = CreateModel();
                var cafe = "Caf\u00e9";
                var schemas = CreateSchemas(new[] { cafe, "Good", "Odd.Column", "Underscore" }, new string[0]);
                var notSupported = new List<string>();

                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, schemas, ModelObjectType.Entities, notSupported);

                var schema = model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName(SqliteSchema.SchemaName);
                Assert.Single(schema.Entities);
                Assert.Equal("Good", schema.Entities[0].SN);

                Assert.Equal(3, notSupported.Count);
                Assert.Contains("Tables: main." + cafe + " (the name cannot become a C# name)", notSupported);
                Assert.Contains("Tables: main.Odd.Column (column 'a.b' has characters that are not supported)", notSupported);
                Assert.Contains("Tables: main.Underscore (column '_' cannot become a C# name)", notSupported);

                //no list given: the objects are still left out
                var model2 = CreateModel();
                SqliteEntities.PopulateEntitiesPropsAndKeys(model2, connection, schemas, ModelObjectType.Entities, null);
                var schema2 = model2.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName(SqliteSchema.SchemaName);
                Assert.Single(schema2.Entities);
            }
        }
    }

    [Fact]
    public void EntitiesAndViewsOnTheSameModelDoNotDuplicate()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "entities.db", _script);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var model = CreateModel();
                var schemas = CreateSchemas(new[] { "Item", "Order Line", "Plain", "Store" }, new[] { "ItemView" });
                var tables = new Dictionary<string, Dictionary<string, DbObject>>();
                var views = new Dictionary<string, Dictionary<string, DbObject>>();
                var tableObjects = new Dictionary<string, DbObject>();
                var viewObjects = new Dictionary<string, DbObject>();
                foreach(var pair in schemas[SqliteSchema.SchemaName])
                {
                    if(pair.Value.Type == DbObjectType.View)
                        viewObjects.Add(pair.Key, pair.Value);
                    else
                        tableObjects.Add(pair.Key, pair.Value);
                }

                tables.Add(SqliteSchema.SchemaName, tableObjects);
                views.Add(SqliteSchema.SchemaName, viewObjects);

                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, tables, ModelObjectType.Entities, new List<string>());
                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, views, ModelObjectType.Views, new List<string>());

                var entitiesCat = model.Categories.GetByName(CategoryNames.Entities);
                var viewsCat = model.Categories.GetByName(CategoryNames.Views);
                Assert.Single(entitiesCat.Schemas);
                Assert.Single(viewsCat.Schemas);
                Assert.Equal(4, entitiesCat.Schemas[0].Entities.Count);
                Assert.Single(viewsCat.Schemas[0].Views);
                Assert.False(entitiesCat.Schemas[0].Entities.Contains("ItemView"));
                Assert.True(viewsCat.Schemas[0].Views.Contains("ItemView"));
            }
        }
    }

    [Fact]
    public void AnObjectTypeThatIsNotTablesOrViewsIsRefused()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "entities.db", _script);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var model = CreateModel();
                var schemas = CreateSchemas(new[] { "Item" }, new string[0]);

                var refused = false;
                try
                {
                    SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, schemas, ModelObjectType.StoredProcs, null);
                }
                catch(ArgumentException)
                {
                    refused = true;
                }

                Assert.True(refused);
            }
        }
    }

    private static Model CreateModel()
    {
        return new Model
        {
            Name = "M",
            ConInfo = new ConnectionInfo(),
            Categories = Defaults.Categories(),
        };
    }

    private static Dictionary<string, Dictionary<string, DbObject>> CreateSchemas(string[] tables, string[] views)
    {
        var objects = new SortedDictionary<string, DbObject>(StringComparer.InvariantCulture);
        foreach(var name in tables)
        {
            objects.Add(name, new DbObject { Name = name, SchemaName = SqliteSchema.SchemaName, Type = DbObjectType.Table, IsSelected = true });
        }

        foreach(var name in views)
        {
            objects.Add(name, new DbObject { Name = name, SchemaName = SqliteSchema.SchemaName, Type = DbObjectType.View, IsSelected = true });
        }

        var dbObjects = new Dictionary<string, DbObject>(objects.Count);
        foreach(var pair in objects)
        {
            dbObjects.Add(pair.Key, pair.Value);
        }

        var schemas = new Dictionary<string, Dictionary<string, DbObject>>(1);
        schemas.Add(SqliteSchema.SchemaName, dbObjects);
        return schemas;
    }
}
