#region Usings
using System.IO;
using Microsoft.Data.Sqlite;
using SF.Tests;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The connection, the tables and views, and the triggers (SqliteSchema.cs).
/// </summary>
public sealed class SqliteSchemaCoreTests
{
    private const string _schemaScript = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id)) STRICT;
CREATE TABLE Code (K TEXT PRIMARY KEY, V INT) STRICT, WITHOUT ROWID;
CREATE VIEW StoreRegions AS SELECT s.Id, r.Name FROM Store s JOIN Region r ON r.Id = s.RegionId;
CREATE TRIGGER Store_Insert AFTER INSERT ON Store BEGIN SELECT 1; END;
CREATE TRIGGER Store_Delete AFTER DELETE ON store BEGIN SELECT 1; END;
INSERT INTO Region (Name) VALUES ('North');
";

    [Fact]
    public void TablesAndViewsAreListedByNameWithoutSqlitesOwnTables()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "core.db", _schemaScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var tables = SqliteSchema.GetTables(connection);

                //AUTOINCREMENT adds sqlite_sequence, which is not listed
                Assert.Equal(4, tables.Count);
                Assert.Equal("Code", tables[0].Name);
                Assert.Equal("Region", tables[1].Name);
                Assert.Equal("Store", tables[2].Name);
                Assert.Equal("StoreRegions", tables[3].Name);

                Assert.True(tables[0].IsStrict);
                Assert.True(tables[0].IsWithoutRowId);
                Assert.False(tables[1].IsStrict);
                Assert.False(tables[1].IsWithoutRowId);
                Assert.True(tables[2].IsStrict);
                Assert.False(tables[2].IsWithoutRowId);
                Assert.True(tables[3].IsView);
                Assert.False(tables[2].IsView);
            }
        }
    }

    //Store_Delete is written "ON store": it still belongs to the table Store
    [Fact]
    public void TriggersAreByMainSchemaThenTable()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "core.db", _schemaScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var triggers = SqliteSchema.GetTriggers(connection);

                Assert.Single(triggers);
                var tables = triggers[SqliteSchema.SchemaName];
                Assert.Single(tables);
                Assert.Equal(new[] { "Store_Delete", "Store_Insert" }, tables["Store"]);
            }
        }
    }

    [Fact]
    public void ReadRowsBindsTheTableName()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "core.db", _schemaScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                var rows = SqliteSchema.ReadRows(connection, "SELECT name, dflt_value FROM pragma_table_xinfo($table) ORDER BY cid", "Region");

                Assert.Equal(2, rows.Count);
                Assert.Equal("Id", rows[0][0]);
                Assert.Null(rows[0][1]);
                Assert.Equal("Name", rows[1][0]);
            }
        }
    }

    [Fact]
    public void AMissingFileIsNotCreated()
    {
        using(var folder = new TestFolder())
        {
            var path = folder.Combine("missing.db");

            Assert.Throws<SqliteException>(OpenMissing(path));
            Assert.False(File.Exists(path));
        }
    }

    [Fact]
    public void TheFileIsReadOnlyAndNotLockedAfterClose()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "core.db", _schemaScript);
            using(var connection = SqliteSchema.OpenConnection(path))
            {
                Assert.Throws<SqliteException>(InsertRegion(connection));
            }

            //only Windows refuses to delete a file that is still open, so the lock half is checked there
            File.Delete(path);
            Assert.False(File.Exists(path));
        }
    }

    private static System.Action OpenMissing(string path)
    {
        return new MissingFileOpener(path).Open;
    }

    private static System.Action InsertRegion(SqliteConnection connection)
    {
        return new RegionWriter(connection).Insert;
    }

    private sealed class MissingFileOpener
    {
        private readonly string _path;

        public MissingFileOpener(string path)
        {
            _path = path;
        }

        public void Open()
        {
            using(var connection = SqliteSchema.OpenConnection(_path))
            {
            }
        }
    }

    private sealed class RegionWriter
    {
        private readonly SqliteConnection _connection;

        public RegionWriter(SqliteConnection connection)
        {
            _connection = connection;
        }

        public void Insert()
        {
            using(var command = _connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO Region (Name) VALUES ('South')";
                command.ExecuteNonQuery();
            }
        }
    }
}
