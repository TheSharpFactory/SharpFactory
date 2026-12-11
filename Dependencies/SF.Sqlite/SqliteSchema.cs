#region Usings
using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
#endregion

namespace SF.Sqlite;

/// <summary>
/// Reads the schema of a SQLite database file. The results have the shapes the SQL Server reader's StoreUtils gives,
/// so the model is built the same way. This file has the connection, the query helper, the tables and views, and the
/// triggers; SqliteSchema.Columns.cs has the columns and SqliteSchema.Keys.cs the keys.
/// </summary>
internal static partial class SqliteSchema
{
    /// <summary>
    /// The schema name of every object: SQLite's main database, written in PascalCase like every name of the generated
    /// C# (AppDb.Main.Table). The SQL text carries it too, as [Main].[Table].
    /// </summary>
    public const string SchemaName = "Main";

    /// <summary>
    /// Opens the database file read-only (a wrong path fails instead of creating an empty database) and without
    /// pooling (the file is not left locked after the connection is closed).
    /// </summary>
    public static SqliteConnection OpenConnection(string databasePath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        };

        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        return connection;
    }

    /// <summary>
    /// Runs a query and returns its rows, each as the values of its columns in the order of the SELECT; a NULL value
    /// is null. When <paramref name="tableName"/> is not null it is bound to the parameter $table, for example
    /// "SELECT name FROM pragma_table_xinfo($table)".
    /// </summary>
    public static List<object[]> ReadRows(SqliteConnection connection, string sql, string tableName)
    {
        using(var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            if(tableName != null)
                command.Parameters.AddWithValue("$table", tableName);

            var rows = new List<object[]>();
            using(var reader = command.ExecuteReader())
            {
                while(reader.Read())
                {
                    var values = new object[reader.FieldCount];
                    for(var i = 0; i < values.Length; i++)
                        values[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);

                    rows.Add(values);
                }
            }

            return rows;
        }
    }

    /// <summary>
    /// The tables and views of the main database, by name in the order the SQL Server reader uses (invariant
    /// culture). SQLite's own tables (sqlite_sequence, sqlite_schema...) and the virtual tables and their shadow tables
    /// (full-text search) are left out.
    /// </summary>
    public static List<SqliteTable> GetTables(SqliteConnection connection)
    {
        var sql = "SELECT name, type, wr, strict FROM pragma_table_list WHERE schema = 'main' AND type IN ('table', 'view') AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\'";
        var rows = ReadRows(connection, sql, null);
        var result = new List<SqliteTable>(rows.Count);
        foreach(var row in rows)
        {
            result.Add(new SqliteTable
            {
                Name = (string)row[0],
                IsView = string.Equals((string)row[1], "view", StringComparison.Ordinal),
                IsWithoutRowId = Convert.ToInt64(row[2]) == 1,
                IsStrict = Convert.ToInt64(row[3]) == 1,
            });
        }

        result.Sort(CompareTablesByName);
        return result;
    }

    /// <summary>
    /// The tables and views of <see cref="GetTables"/> by name (exact case).
    /// </summary>
    public static Dictionary<string, SqliteTable> GetTablesByName(SqliteConnection connection)
    {
        var tables = GetTables(connection);
        var result = new Dictionary<string, SqliteTable>(tables.Count, StringComparer.Ordinal);
        foreach(var table in tables)
            result.Add(table.Name, table);

        return result;
    }

    /// <summary>
    /// The triggers, in the shape of StoreUtils.GetTriggers: the first key is the schema (always "Main"), the second
    /// the table or view name as the database has it, and the value the trigger names. A trigger keeps the table name
    /// as its CREATE TRIGGER wrote it ("ON store" for the table Store), so it is matched to the table the way SQLite
    /// matches names (case-insensitive).
    /// </summary>
    public static Dictionary<string, Dictionary<string, List<string>>> GetTriggers(SqliteConnection connection)
    {
        var sql = "SELECT t.name, tr.name FROM sqlite_schema AS tr JOIN sqlite_schema AS t ON t.name = tr.tbl_name COLLATE NOCASE AND t.type IN ('table', 'view') WHERE tr.type = 'trigger' ORDER BY t.name, tr.name";
        var rows = ReadRows(connection, sql, null);
        var result = new Dictionary<string, Dictionary<string, List<string>>>(1);
        if(rows.Count < 1)
            return result;

        var tables = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach(var row in rows)
        {
            var tableName = (string)row[0];
            if(!tables.TryGetValue(tableName, out var triggers))
            {
                triggers = new List<string>();
                tables.Add(tableName, triggers);
            }

            triggers.Add((string)row[1]);
        }

        result.Add(SchemaName, tables);
        return result;
    }

    private static int CompareTablesByName(SqliteTable x, SqliteTable y)
    {
        return StringComparer.InvariantCulture.Compare(x.Name, y.Name);
    }
}
