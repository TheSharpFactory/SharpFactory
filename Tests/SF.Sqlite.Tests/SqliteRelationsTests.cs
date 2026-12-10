#region Usings
using System;
using System.Collections.Generic;
using SF.Models;
using SF.Tests;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The foreign keys, navigation properties and identity/computed flags (SqliteRelations).
/// </summary>
public sealed class SqliteRelationsTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY, Name TEXT);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id));
CREATE TABLE Person (Id INTEGER PRIMARY KEY, Name TEXT);
CREATE TABLE Passport (Id INTEGER PRIMARY KEY, PersonId INT UNIQUE REFERENCES Person (Id));
CREATE TABLE PersonDetail (PersonId INTEGER PRIMARY KEY REFERENCES Person (Id), Notes TEXT);
CREATE TABLE Warehouse (Id INTEGER PRIMARY KEY, Name TEXT);
CREATE TABLE Shipment (Id INTEGER PRIMARY KEY, FromWarehouseId INT REFERENCES Warehouse (Id), ToWarehouseId INT REFERENCES Warehouse (Id));
CREATE TABLE Employee (Id INTEGER PRIMARY KEY, ManagerId INT REFERENCES Employee (Id));
CREATE TABLE Unselected (Id INTEGER PRIMARY KEY);
CREATE TABLE Child (Id INTEGER PRIMARY KEY, UnselectedId INT REFERENCES Unselected (Id));
CREATE TABLE Calc (Id INTEGER PRIMARY KEY, A INT, Doubled INT GENERATED ALWAYS AS (A * 2) VIRTUAL, Plus INT AS (A + 1) STORED);
CREATE TABLE Plain (A INT, B TEXT);
";

    [Fact]
    public void ForeignKeyIdsStartAtOneAndFollowTheNameOrder()
    {
        var model = CreateModel();

        //FK_Child_Unselected takes the id 1 even though it is skipped, like the ids StoreUtils.GetFKeys gives: no foreign
        //key of the model has it
        Assert.False(HasForeignKeyId(model, 1));
        Assert.Equal(2, FindForeignKey(model, "FK_Employee_Employee"));
        Assert.Equal(3, FindForeignKey(model, "FK_Passport_Person"));
        Assert.Equal(4, FindForeignKey(model, "FK_PersonDetail_Person"));
        Assert.Equal(5, FindForeignKey(model, "FK_Shipment_Warehouse"));
        Assert.Equal(6, FindForeignKey(model, "FK_Shipment_Warehouse_2"));
        Assert.Equal(7, FindForeignKey(model, "FK_Store_Region"));
    }

    [Fact]
    public void TheModelHoldsTheForeignKeysOfTheSelectedTables()
    {
        var model = CreateModel();

        Assert.Equal(6, model.FKeys.Count);
        Assert.False(model.FKeys.Contains(1));
        for(var id = 2; id <= 7; id++)
            Assert.True(model.FKeys.Contains(id));
    }

    [Fact]
    public void AForeignKeyToATableThatIsNotSelectedIsNotAdded()
    {
        var model = CreateModel();

        var child = GetEntity(model, "Child");
        Assert.True(child.NPs == null || child.NPs.Count == 0);
        foreach(var foreignKey in model.FKeys)
            Assert.NotEqual("Child", foreignKey.CT);
    }

    [Fact]
    public void AOneToManyForeignKeyGivesBothEndsTheirMultiplicity()
    {
        var model = CreateModel();

        var store = GetEntity(model, "Store");
        var toRegion = store.NPs.GetByName("Region");
        Assert.Equal("1", toRegion.Mul);
        Assert.Equal(NavPropertyEnd.Parent, toRegion.End);
        Assert.Equal(7, toRegion.FKId);

        var region = GetEntity(model, "Region");
        var toStores = region.NPs.GetByName("Stores");
        Assert.Equal("*", toStores.Mul);
        Assert.Equal(NavPropertyEnd.Child, toStores.End);
        Assert.Equal(7, toStores.FKId);
        Assert.Equal("*", model.FKeys.GetById(7).CMu);
    }

    [Fact]
    public void AForeignKeyColumnThatIsUniqueIsOneToOne()
    {
        var model = CreateModel();

        Assert.Equal("1", model.FKeys.GetById(3).CMu);
        var toPerson = GetEntity(model, "Passport").NPs.GetByName("Person");
        Assert.Equal("1", toPerson.Mul);
        Assert.Equal(NavPropertyEnd.Parent, toPerson.End);

        var toPassport = GetEntity(model, "Person").NPs.GetByName("Passport");
        Assert.Equal("1", toPassport.Mul);
        Assert.Equal(NavPropertyEnd.Child, toPassport.End);
    }

    [Fact]
    public void AForeignKeyColumnThatIsThePrimaryKeyIsOneToOne()
    {
        var model = CreateModel();

        Assert.Equal("1", model.FKeys.GetById(4).CMu);
        var toPerson = GetEntity(model, "PersonDetail").NPs.GetByName("Person");
        Assert.Equal("1", toPerson.Mul);

        var toDetail = GetEntity(model, "Person").NPs.GetByName("PersonDetail");
        Assert.Equal("1", toDetail.Mul);
        Assert.Equal(NavPropertyEnd.Child, toDetail.End);
    }

    [Fact]
    public void TwoForeignKeysToOneParentGetNumberedNavigationPropertyNames()
    {
        var model = CreateModel();

        var shipment = GetEntity(model, "Shipment");
        Assert.Equal(2, shipment.NPs.Count);
        Assert.Equal(5, shipment.NPs.GetByName("Warehouse").FKId);
        Assert.Equal(6, shipment.NPs.GetByName("Warehouse1").FKId);
        Assert.Equal(NavPropertyEnd.Parent, shipment.NPs.GetByName("Warehouse").End);
        Assert.Equal("1", shipment.NPs.GetByName("Warehouse1").Mul);

        var warehouse = GetEntity(model, "Warehouse");
        Assert.Equal(2, warehouse.NPs.Count);
        Assert.Equal(5, warehouse.NPs.GetByName("Shipments").FKId);
        Assert.Equal(6, warehouse.NPs.GetByName("Shipments1").FKId);
        Assert.Equal(NavPropertyEnd.Child, warehouse.NPs.GetByName("Shipments").End);
        Assert.Equal("*", warehouse.NPs.GetByName("Shipments1").Mul);
    }

    [Fact]
    public void ASelfReferencingForeignKeyCreatesOneNavigationProperty()
    {
        var model = CreateModel();

        var employee = GetEntity(model, "Employee");
        Assert.Single(employee.NPs);
        var manager = employee.NPs[0];
        Assert.Equal("Employee1", manager.N);
        Assert.Equal("1", manager.Mul);
        Assert.Equal(NavPropertyEnd.Parent, manager.End);
        Assert.Equal(2, manager.FKId);
    }

    [Fact]
    public void ARowidPrimaryKeyIsAnIdentity()
    {
        var model = CreateModel();

        var region = GetEntity(model, "Region");
        Assert.Equal(YesOrNo.Yes, region.HId);
        Assert.Equal(YesOrNo.Yes, region.Ps.GetByStoreName("Id").Ide);
        Assert.Equal(YesOrNo.No, region.Ps.GetByStoreName("Id").IsComp);
        Assert.Equal(YesOrNo.No, region.Ps.GetByStoreName("Name").Ide);
    }

    [Fact]
    public void GeneratedColumnsAreComputed()
    {
        var model = CreateModel();

        var calc = GetEntity(model, "Calc");
        Assert.Equal(YesOrNo.Yes, calc.Ps.GetByStoreName("Doubled").IsComp);
        Assert.Equal(YesOrNo.Yes, calc.Ps.GetByStoreName("Plus").IsComp);
        Assert.Equal(YesOrNo.No, calc.Ps.GetByStoreName("Doubled").Ide);
        Assert.Equal(YesOrNo.No, calc.Ps.GetByStoreName("A").IsComp);
        Assert.Equal(YesOrNo.Yes, calc.Ps.GetByStoreName("Id").Ide);
    }

    [Fact]
    public void ATableWithoutIdentityOrComputedColumnsKeepsNo()
    {
        var model = CreateModel();

        var plain = GetEntity(model, "Plain");
        Assert.Equal(YesOrNo.No, plain.HId);
        foreach(var property in plain.Ps)
        {
            Assert.Equal(YesOrNo.No, property.Ide);
            Assert.Equal(YesOrNo.No, property.IsComp);
        }
    }

    private static Model CreateModel()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "relations.db", _script);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var model = new Model { Name = "M", ConInfo = new ConnectionInfo(), Categories = SF.Utils.Defaults.Categories() };
                var names = new List<string>();
                foreach(var table in SqliteSchema.GetTables(connection))
                {
                    //the table that is not selected: the foreign key to it must not be added
                    if(!string.Equals(table.Name, "Unselected", StringComparison.Ordinal))
                        names.Add(table.Name);
                }

                names.Sort(StringComparer.InvariantCulture);
                var tables = new Dictionary<string, DbObject>(StringComparer.Ordinal);
                foreach(var name in names)
                    tables.Add(name, new DbObject { Name = name, SchemaName = "main", Type = DbObjectType.Table, IsSelected = true });

                var schemas = new Dictionary<string, Dictionary<string, DbObject>>(StringComparer.Ordinal);
                schemas.Add(SqliteSchema.SchemaName, tables);

                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, schemas, ModelObjectType.Entities, null);
                SqliteRelations.PopulateForeignKeysAndNavProps(model, connection, schemas);
                SqliteRelations.ApplyIdentityComputedValues(model, connection, schemas);
                return model;
            }
        }
    }

    private static Entity GetEntity(Model model, string name)
    {
        var category = model.Categories.GetByName(CategoryNames.Entities);
        return category.Schemas.GetByName(SqliteSchema.SchemaName).Entities.GetByName(name);
    }

    /// <summary>
    /// The id of the foreign key with the name; fails when the model does not have it.
    /// </summary>
    private static int FindForeignKey(Model model, string name)
    {
        foreach(var foreignKey in model.FKeys)
        {
            if(string.Equals(foreignKey.N, name, StringComparison.Ordinal))
                return foreignKey.Id;
        }

        Assert.Fail("The foreign key " + name + " is not in the model.");
        return -1;
    }

    private static bool HasForeignKeyId(Model model, int id)
    {
        foreach(var foreignKey in model.FKeys)
        {
            if(foreignKey.Id == id)
                return true;
        }

        return false;
    }
}
