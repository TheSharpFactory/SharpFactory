#region Usings
using Microsoft.Data.Sqlite;
using SF.Models;
using SF.Tests;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The columns, the identity and computed columns, and the unsupported columns (SqliteSchema.Columns.cs).
/// </summary>
public sealed class SqliteSchemaColumnsTests
{
    private const string _plainScript = @"
CREATE TABLE Item (
    Id INTEGER PRIMARY KEY,
    Name nvarchar(50) NOT NULL,
    Note TEXT,
    Qty int DEFAULT 0,
    Label TEXT DEFAULT 'x',
    Price decimal(9,2),
    Created TEXT DEFAULT CURRENT_TIMESTAMP
);
CREATE TABLE Version (Id INTEGER PRIMARY KEY, Stamp rowversion, Other timestamp, Plain int);
CREATE TABLE ""Order Line"" (Id INTEGER PRIMARY KEY, Qty int);
CREATE VIEW ItemView AS SELECT Id, Qty, Id * 2 AS Doubled FROM Item;
";

    private const string _strictScript = @"
CREATE TABLE Strict1 (Id INTEGER PRIMARY KEY, Qty INT, Note TEXT) STRICT;
CREATE TABLE Loose (Id INTEGER PRIMARY KEY, Qty INT);
CREATE VIEW StrictView AS SELECT Id, Qty, Id * 2 AS Doubled FROM Strict1;
";

    private const string _identityScript = @"
CREATE TABLE Auto1 (Id INTEGER PRIMARY KEY, Name TEXT);
CREATE TABLE Auto2 (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT);
CREATE TABLE Auto3 (Id INT PRIMARY KEY, Name TEXT);
CREATE TABLE Auto4 (A INTEGER, B INTEGER, PRIMARY KEY (A, B));
CREATE TABLE Auto5 (Id INTEGER PRIMARY KEY, Name TEXT) WITHOUT ROWID;
CREATE TABLE Auto6 (Name TEXT, Qty INT);
CREATE TABLE Gen (
    Id INTEGER PRIMARY KEY,
    A INT,
    V INT GENERATED ALWAYS AS (A * 2) VIRTUAL,
    S INT GENERATED ALWAYS AS (A * 3) STORED
);
CREATE VIEW Auto1View AS SELECT Id, Name FROM Auto1;
";

    private const string _anyScript = @"
CREATE TABLE WithAny (Id INTEGER PRIMARY KEY, Value ANY) STRICT;
CREATE TABLE NoAny (Id INTEGER PRIMARY KEY, Value TEXT) STRICT;
CREATE TABLE LooseAny (Id INTEGER PRIMARY KEY, Value ANY);
";

    [Fact]
    public void ColumnsAreInOrderWithTypeSizeDefaultAndNullability()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "columns.db", _plainScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var result = SqliteSchema.GetProperties(connection, new[] { "Item" });

                var columns = result["Item"];
                Assert.Equal(7, columns.Count);
                Assert.Equal(new[] { "Id", "Name", "Note", "Qty", "Label", "Price", "Created" }, new[] { columns[0].SN, columns[1].SN, columns[2].SN, columns[3].SN, columns[4].SN, columns[5].SN, columns[6].SN });

                Assert.Equal(Lookup.GetTypeId("bigint"), columns[0].TId);
                Assert.Null(columns[0].S);
                //a rowid primary key is reported notnull=0 but is not null
                Assert.Equal(YesOrNo.No, columns[0].Nul);

                Assert.Equal(Lookup.GetTypeId("nvarchar"), columns[1].TId);
                Assert.Equal(50, columns[1].S);
                Assert.Equal(YesOrNo.No, columns[1].Nul);

                Assert.Equal(Lookup.GetTypeId("nvarchar"), columns[2].TId);
                Assert.Equal(-1, columns[2].S);
                Assert.Equal(YesOrNo.Yes, columns[2].Nul);

                Assert.Equal(Lookup.GetTypeId("int"), columns[3].TId);
                Assert.Equal("((0))", columns[3].Def);
                Assert.Equal("('x')", columns[4].Def);
                Assert.Equal(Lookup.GetTypeId("decimal"), columns[5].TId);
                Assert.Equal("(getdate())", columns[6].Def);
                Assert.Null(columns[5].Def);
            }
        }
    }

    [Fact]
    public void AStrictTableMapsIntToBigintAndTextToMax()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "strict.db", _strictScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var columns = SqliteSchema.GetProperties(connection, new[] { "Strict1", "Loose" });

                Assert.Equal(Lookup.GetTypeId("bigint"), columns["Strict1"][1].TId);
                Assert.Equal(Lookup.GetTypeId("nvarchar"), columns["Strict1"][2].TId);
                Assert.Equal(-1, columns["Strict1"][2].S);
                Assert.Equal(Lookup.GetTypeId("int"), columns["Loose"][1].TId);
            }
        }
    }

    [Fact]
    public void AViewOverAStrictTableReadsIntAsBigintAndAnExpressionAsMax()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "strict.db", _strictScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var columns = SqliteSchema.GetProperties(connection, new[] { "StrictView" })["StrictView"];

                Assert.Equal(Lookup.GetTypeId("bigint"), columns[1].TId);
                Assert.Equal(Lookup.GetTypeId("nvarchar"), columns[2].TId);
                Assert.Equal(-1, columns[2].S);
            }
        }
    }

    [Fact]
    public void AViewInADatabaseWithoutStrictTablesReadsIntAsInt()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "plain.db", _plainScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var columns = SqliteSchema.GetProperties(connection, new[] { "ItemView" })["ItemView"];

                Assert.Equal(Lookup.GetTypeId("int"), columns[1].TId);
                Assert.Equal(Lookup.GetTypeId("nvarchar"), columns[2].TId);
                Assert.Equal(-1, columns[2].S);
            }
        }
    }

    [Fact]
    public void RowversionAndTimestampColumnsAreComputed()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "plain.db", _plainScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var columns = SqliteSchema.GetProperties(connection, new[] { "Version" })["Version"];

                Assert.Equal(Lookup.GetTypeId("timestamp"), columns[1].TId);
                Assert.Equal(YesOrNo.Yes, columns[1].IsComp);
                //a declared timestamp is SQLite's datetime (SqliteTypeMap), not the SQL Server rowversion
                Assert.Equal(Lookup.GetTypeId("datetime"), columns[2].TId);
                Assert.Equal(YesOrNo.No, columns[2].IsComp);
                Assert.Equal(YesOrNo.No, columns[3].IsComp);
                Assert.Equal(YesOrNo.No, columns[0].IsComp);
            }
        }
    }

    [Fact]
    public void GeneratedColumnsArePropertiesButNotMarkedComputedThere()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "identity.db", _identityScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var columns = SqliteSchema.GetProperties(connection, new[] { "Gen" })["Gen"];

                Assert.Equal(4, columns.Count);
                Assert.Equal("V", columns[2].SN);
                Assert.Equal("S", columns[3].SN);
                Assert.Equal(YesOrNo.No, columns[2].IsComp);
                Assert.Equal(YesOrNo.No, columns[3].IsComp);
            }
        }
    }

    [Fact]
    public void GeneratedColumnsAndTheRowidAliasAreReported()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "identity.db", _identityScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var result = SqliteSchema.GetIdentityComputedGeneratedColumns(connection, new[] { "Gen" });

                var infos = result["Gen"];
                Assert.Equal(3, infos.Count);
                Assert.Equal("Id", infos[0].Property);
                Assert.True(infos[0].IsIdentity);
                Assert.False(infos[0].IsComputed);
                Assert.Equal("V", infos[1].Property);
                Assert.True(infos[1].IsComputed);
                Assert.False(infos[1].IsIdentity);
                Assert.Equal("S", infos[2].Property);
                Assert.True(infos[2].IsComputed);
                Assert.Equal("Gen", infos[2].Entity);
                Assert.False(infos[2].IsGenerated);
            }
        }
    }

    [Fact]
    public void OnlyAnIntegerPrimaryKeyOfARowidTableIsIdentity()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "identity.db", _identityScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var names = new[] { "Auto1", "Auto2", "Auto3", "Auto4", "Auto5", "Auto6", "Auto1View" };
                var result = SqliteSchema.GetIdentityComputedGeneratedColumns(connection, names);

                Assert.True(result["Auto1"][0].IsIdentity);
                Assert.Equal("Id", result["Auto1"][0].Property);
                Assert.True(result["Auto2"][0].IsIdentity);
                Assert.False(result.ContainsKey("Auto3"));
                Assert.False(result.ContainsKey("Auto4"));
                Assert.False(result.ContainsKey("Auto5"));
                Assert.False(result.ContainsKey("Auto6"));
                Assert.False(result.ContainsKey("Auto1View"));
                Assert.Equal(2, result.Count);
            }
        }
    }

    [Fact]
    public void OnlyAnAnyColumnOfAStrictTableIsNotSupported()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "any.db", _anyScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var tables = SqliteSchema.GetTablesByName(connection);

                Assert.Equal("column 'Value' has the type ANY, which is not supported", SqliteSchema.FindUnsupportedColumn(connection, tables["WithAny"]));
                Assert.Null(SqliteSchema.FindUnsupportedColumn(connection, tables["NoAny"]));
                Assert.Null(SqliteSchema.FindUnsupportedColumn(connection, tables["LooseAny"]));
            }
        }
    }

    [Fact]
    public void MissingTablesAreLeftOutAndNamesWithSpacesWork()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "plain.db", _plainScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var result = SqliteSchema.GetProperties(connection, new[] { "Order Line", "Missing" });

                Assert.Single(result);
                Assert.Equal(2, result["Order Line"].Count);
                Assert.Equal("Qty", result["Order Line"][1].SN);

                var identity = SqliteSchema.GetIdentityComputedGeneratedColumns(connection, new[] { "Order Line", "Missing" });
                Assert.Single(identity);
                Assert.Equal("Order Line", identity["Order Line"][0].Entity);
            }
        }
    }
}
