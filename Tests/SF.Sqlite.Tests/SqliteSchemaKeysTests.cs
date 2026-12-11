#region Usings
using System.Collections.Generic;
using SF.Models;
using SF.Tests;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The primary, unique and foreign keys (SqliteSchema.Keys.cs).
/// </summary>
public sealed class SqliteSchemaKeysTests
{
    private const string _keysScript = @"
CREATE TABLE Single (Id INTEGER PRIMARY KEY, Name TEXT);
CREATE TABLE Composite (a INT, b INT, c INT, PRIMARY KEY (b, a));
CREATE TABLE Code (K TEXT PRIMARY KEY, V INT) WITHOUT ROWID;
CREATE TABLE ""Order Line"" (Id INTEGER PRIMARY KEY);
CREATE TABLE Uniques (Id INTEGER PRIMARY KEY, Zed INT, Alpha INT, Beta INT, Email TEXT UNIQUE, UNIQUE (Zed), UNIQUE (Beta, Alpha));
CREATE UNIQUE INDEX IX_Uniques_Beta ON Uniques (Beta);
CREATE TABLE OnlyUnique (A INT UNIQUE, B INT);
CREATE TABLE NoKeys (A INT, B INT);
CREATE VIEW SingleView AS SELECT Id FROM Single;
";

    private const string _foreignKeysScript = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY, Name TEXT);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id), Region2Id INT REFERENCES Region, Region3Id INT REFERENCES region(ID));
CREATE TABLE Pair (X INT, Y INT, PRIMARY KEY (Y, X));
CREATE TABLE PairChild (Id INTEGER PRIMARY KEY, A INT, B INT, FOREIGN KEY (A, B) REFERENCES Pair (Y, X));
CREATE TABLE PairChildNoList (Id INTEGER PRIMARY KEY, A INT, B INT, FOREIGN KEY (A, B) REFERENCES Pair);
CREATE TABLE Person (Id INTEGER PRIMARY KEY, Email TEXT UNIQUE, Alpha INT, Beta INT, Code TEXT, UNIQUE (Beta, Alpha));
CREATE UNIQUE INDEX IX_Person_Code ON Person (Code);
CREATE TABLE ToEmail (Id INTEGER PRIMARY KEY, PersonEmail TEXT REFERENCES Person (Email));
CREATE TABLE ToBoth (Id INTEGER PRIMARY KEY, A INT, B INT, FOREIGN KEY (A, B) REFERENCES Person (Alpha, Beta));
CREATE TABLE ToCode (Id INTEGER PRIMARY KEY, PersonCode TEXT REFERENCES Person (Code));
CREATE TABLE ToMissing (Id INTEGER PRIMARY KEY, GhostId INT REFERENCES Ghost (Id));
CREATE TABLE Warehouse (Id INTEGER PRIMARY KEY);
CREATE TABLE Shipment (Id INTEGER PRIMARY KEY, FromWarehouseId INT REFERENCES Warehouse (Id), ToWarehouseId INT REFERENCES Warehouse (Id));
CREATE TABLE Employee (Id INTEGER PRIMARY KEY, ManagerId INT REFERENCES Employee (Id));
CREATE VIEW StoreView AS SELECT Id, RegionId FROM Store;
";

    private static readonly string[] _allKeyTables = { "Single", "Composite", "Code", "Order Line", "Uniques", "OnlyUnique", "NoKeys", "SingleView" };

    private static readonly string[] _allForeignKeyTables = { "Region", "Store", "Pair", "PairChild", "PairChildNoList", "Person", "ToEmail", "ToBoth", "ToCode", "ToMissing", "Warehouse", "Shipment", "Employee", "StoreView" };

    [Fact]
    public void ARowidPrimaryKeyHasItsColumn()
    {
        var keys = ReadKeys();

        var primary = keys["Single"][KeyTypes.PK];
        Assert.Single(primary);
        Assert.Equal("PK_Single", primary[0].SN);
        Assert.Equal(new[] { "Id" }, GetNames(primary[0]));
    }

    [Fact]
    public void ACompositePrimaryKeyIsInKeyOrder()
    {
        var keys = ReadKeys();

        var primary = keys["Composite"][KeyTypes.PK];
        Assert.Equal("PK_Composite", primary[0].SN);
        Assert.Equal(new[] { "b", "a" }, GetNames(primary[0]));
    }

    [Fact]
    public void AWithoutRowidPrimaryKeyIsRead()
    {
        var keys = ReadKeys();

        Assert.Equal(new[] { "K" }, GetNames(keys["Code"][KeyTypes.PK][0]));
    }

    [Fact]
    public void ASpaceInTheTableNameBecomesAnUnderscoreInTheKeyName()
    {
        var keys = ReadKeys();

        Assert.Equal("PK_Order_Line", keys["Order Line"][KeyTypes.PK][0].SN);
    }

    [Fact]
    public void UniqueConstraintsAreSortedByNameWithTheirColumnsInKeyOrder()
    {
        var keys = ReadKeys();

        var unique = keys["Uniques"][KeyTypes.UK];

        //the column-level UNIQUE (Email) and the table ones; the CREATE UNIQUE INDEX is not a key
        Assert.Equal(3, unique.Count);
        Assert.Equal("UK_Uniques_Beta_Alpha", unique[0].SN);
        Assert.Equal(new[] { "Beta", "Alpha" }, GetNames(unique[0]));
        Assert.Equal("UK_Uniques_Email", unique[1].SN);
        Assert.Equal(new[] { "Email" }, GetNames(unique[1]));
        Assert.Equal("UK_Uniques_Zed", unique[2].SN);
        Assert.Equal(new[] { "Zed" }, GetNames(unique[2]));
    }

    [Fact]
    public void ATableWithAPrimaryKeyAndNoUniqueKeyHasAnEmptyUniqueList()
    {
        var keys = ReadKeys();

        Assert.Single(keys["Single"][KeyTypes.PK]);
        Assert.Empty(keys["Single"][KeyTypes.UK]);
    }

    [Fact]
    public void ATableWithAUniqueKeyAndNoPrimaryKeyHasAnEmptyPrimaryList()
    {
        var keys = ReadKeys();

        Assert.Empty(keys["OnlyUnique"][KeyTypes.PK]);
        Assert.Single(keys["OnlyUnique"][KeyTypes.UK]);
        Assert.Equal("UK_OnlyUnique_A", keys["OnlyUnique"][KeyTypes.UK][0].SN);
    }

    [Fact]
    public void TablesWithoutKeysAndViewsAreLeftOut()
    {
        var keys = ReadKeys();

        Assert.False(keys.ContainsKey("NoKeys"));
        Assert.False(keys.ContainsKey("SingleView"));
        Assert.Equal(6, keys.Count);
    }

    [Fact]
    public void AForeignKeyToAParentColumnPointsToTheParentPrimaryKey()
    {
        var foreignKey = Find(ReadForeignKeys(), "FK_Store_Region");

        Assert.Equal("Store", foreignKey.CT);
        Assert.Equal("Region", foreignKey.PT);
        Assert.Equal("PK_Region", foreignKey.PKey);
        Assert.Single(foreignKey.FKParts);
        Assert.Equal("RegionId", foreignKey.FKParts[0].CCol);
        Assert.Equal("Id", foreignKey.FKParts[0].PCol);
    }

    [Fact]
    public void ReferencesWithoutAColumnListUsesThePrimaryKeyAndOthersAreNumberedInDeclarationOrder()
    {
        var foreignKeys = ReadForeignKeys();

        //Store has three foreign keys to Region: RegionId (Id), Region2Id (no list), Region3Id (written in another case)
        var second = Find(foreignKeys, "FK_Store_Region_2");
        Assert.Equal("Region2Id", second.FKParts[0].CCol);
        Assert.Equal("Id", second.FKParts[0].PCol);
        Assert.Equal("PK_Region", second.PKey);

        var third = Find(foreignKeys, "FK_Store_Region_3");
        Assert.Equal("Region3Id", third.FKParts[0].CCol);
        Assert.Equal("Id", third.FKParts[0].PCol);
        Assert.Equal("Region", third.PT);
    }

    [Fact]
    public void ACompositeForeignKeyHasItsPartsInOrder()
    {
        var foreignKey = Find(ReadForeignKeys(), "FK_PairChild_Pair");

        Assert.Equal("PK_Pair", foreignKey.PKey);
        Assert.Equal(2, foreignKey.FKParts.Count);
        Assert.Equal("A", foreignKey.FKParts[0].CCol);
        Assert.Equal("Y", foreignKey.FKParts[0].PCol);
        Assert.Equal("B", foreignKey.FKParts[1].CCol);
        Assert.Equal("X", foreignKey.FKParts[1].PCol);

        var noList = Find(ReadForeignKeys(), "FK_PairChildNoList_Pair");
        Assert.Equal("Y", noList.FKParts[0].PCol);
        Assert.Equal("X", noList.FKParts[1].PCol);
    }

    [Fact]
    public void AForeignKeyToAUniqueConstraintPointsToItsName()
    {
        var foreignKeys = ReadForeignKeys();

        var single = Find(foreignKeys, "FK_ToEmail_Person");
        Assert.Equal("UK_Person_Email", single.PKey);
        Assert.Equal("Email", single.FKParts[0].PCol);

        //the columns are the same set as the key (Beta, Alpha) in another order; the name follows the key's own order
        var both = Find(foreignKeys, "FK_ToBoth_Person");
        Assert.Equal("UK_Person_Beta_Alpha", both.PKey);
        Assert.Equal("Alpha", both.FKParts[0].PCol);
        Assert.Equal("Beta", both.FKParts[1].PCol);
    }

    [Fact]
    public void AForeignKeyToAColumnWithOnlyAUniqueIndexIsSkipped()
    {
        Assert.Null(FindOrNull(ReadForeignKeys(), "FK_ToCode_Person"));
    }

    [Fact]
    public void AForeignKeyToAMissingTableIsSkipped()
    {
        var foreignKeys = ReadForeignKeys();

        foreach(var foreignKey in foreignKeys)
            Assert.NotEqual("ToMissing", foreignKey.CT);
    }

    [Fact]
    public void TwoForeignKeysToOneParentAreNumberedInDeclarationOrder()
    {
        var foreignKeys = ReadForeignKeys();

        var first = Find(foreignKeys, "FK_Shipment_Warehouse");
        Assert.Equal("FromWarehouseId", first.FKParts[0].CCol);

        var second = Find(foreignKeys, "FK_Shipment_Warehouse_2");
        Assert.Equal("ToWarehouseId", second.FKParts[0].CCol);
    }

    [Fact]
    public void ASelfReferencingForeignKeyHasTheSameChildAndParent()
    {
        var foreignKey = Find(ReadForeignKeys(), "FK_Employee_Employee");

        Assert.Equal("Employee", foreignKey.CT);
        Assert.Equal("Employee", foreignKey.PT);
        Assert.Equal("ManagerId", foreignKey.FKParts[0].CCol);
        Assert.Equal("Id", foreignKey.FKParts[0].PCol);
        Assert.Equal("PK_Employee", foreignKey.PKey);
    }

    [Fact]
    public void ForeignKeysAreSortedByNameWithoutAnIdAndInTheMainSchema()
    {
        var foreignKeys = ReadForeignKeys();

        Assert.Equal(10, foreignKeys.Count);
        for(var i = 1; i < foreignKeys.Count; i++)
            Assert.True(System.StringComparer.InvariantCulture.Compare(foreignKeys[i - 1].N, foreignKeys[i].N) < 0);

        foreach(var foreignKey in foreignKeys)
        {
            //-1 is the model's "not numbered yet"; SqliteRelations numbers them
            Assert.Equal(-1, foreignKey.Id);
            Assert.Equal("Main", foreignKey.CSc);
            Assert.Equal("Main", foreignKey.PSc);
        }
    }

    private static Dictionary<string, Dictionary<string, List<DbKey>>> ReadKeys()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "keys.db", _keysScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                return SqliteSchema.GetKeys(connection, _allKeyTables);
            }
        }
    }

    private static List<FKey> ReadForeignKeys()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "foreign.db", _foreignKeysScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                return SqliteSchema.GetForeignKeys(connection, _allForeignKeyTables);
            }
        }
    }

    private static string[] GetNames(DbKey key)
    {
        var names = new string[key.Ps.Count];
        for(var i = 0; i < names.Length; i++)
            names[i] = key.Ps[i].SN;

        return names;
    }

    private static FKey FindOrNull(List<FKey> foreignKeys, string name)
    {
        foreach(var foreignKey in foreignKeys)
        {
            if(string.Equals(foreignKey.N, name, System.StringComparison.Ordinal))
                return foreignKey;
        }

        return null;
    }

    private static FKey Find(List<FKey> foreignKeys, string name)
    {
        var foreignKey = FindOrNull(foreignKeys, name);
        Assert.NotNull(foreignKey);
        return foreignKey;
    }
}
