#region Usings
using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using SF.Models;
#endregion

namespace SF.Sqlite;

internal static partial class SqliteSchema
{
    /// <summary>
    /// The primary and unique keys of the given tables, in the shape of StoreUtils.GetKeys: the first key is the table
    /// name, the second KeyTypes.PK or KeyTypes.UK. Tables with no keys are not in it; a table that is in it always has
    /// both entries (an empty list when it has none of that kind), because the model builder reads both. The primary
    /// key is named by SqliteNames.CreatePrimaryKeyName and the unique keys by SqliteNames.CreateUniqueKeyName; the
    /// unique keys are sorted by name (invariant culture), as SQL Server's query sorts them, and the columns of every
    /// key are in key order.
    /// </summary>
    public static Dictionary<string, Dictionary<string, List<DbKey>>> GetKeys(SqliteConnection connection, string[] tableNames)
    {
        var tables = GetTablesByName(connection);
        var result = new Dictionary<string, Dictionary<string, List<DbKey>>>(StringComparer.Ordinal);
        foreach(var tableName in tableNames)
        {
            if(!tables.TryGetValue(tableName, out var table) || table.IsView)
                continue;

            var primaryKeys = new List<DbKey>();
            var primaryColumns = ReadPrimaryKeyColumnsKey(connection, tableName);
            if(primaryColumns.Count > 0)
                primaryKeys.Add(CreateDbKeyKey(SqliteNames.CreatePrimaryKeyName(tableName), primaryColumns));

            var uniqueKeys = ReadUniqueKeysKey(connection, tableName);
            if(primaryKeys.Count < 1 && uniqueKeys.Count < 1)
                continue;

            var keys = new Dictionary<string, List<DbKey>>(2, StringComparer.Ordinal)
            {
                { KeyTypes.PK, primaryKeys },
                { KeyTypes.UK, uniqueKeys },
            };
            result.Add(tableName, keys);
        }

        return result;
    }

    /// <summary>
    /// The foreign keys whose child table is one of the given tables, sorted by name (invariant culture), the order in
    /// which the SQL Server reader numbers them. Their Id is not set: SqliteRelations numbers them. Each one has:
    /// N, the name from SqliteNames.CreateForeignKeyName; CT and PT, the child and parent table names as the database
    /// has them (not as REFERENCES wrote them); CSc and PSc, SchemaName; PKey, the name of the parent's key the foreign
    /// key points to, exactly as GetKeys names it (the generator matches it to the parent's PK or UK by name); and
    /// FKParts, the child and parent column pairs in the order of the foreign key, with the parent columns' real names.
    /// </summary>
    public static List<FKey> GetForeignKeys(SqliteConnection connection, string[] tableNames)
    {
        var tables = GetTablesByName(connection);
        var parentTables = CreateParentTablesKey(tables);
        var tableKeys = new Dictionary<string, TableKeysKey>(StringComparer.Ordinal);
        var result = new List<FKey>();
        foreach(var childName in tableNames)
        {
            if(!tables.TryGetValue(childName, out var child) || child.IsView)
                continue;

            var childKeys = FindTableKeysKey(connection, tableKeys, childName);
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var foreignKeys = ReadForeignKeyRowsKey(connection, childName);

            //SQLite numbers the foreign keys in reverse declaration order, so they are read by descending id: declaration order
            for(var i = 0; i < foreignKeys.Count; i++)
            {
                var rows = foreignKeys[i];
                if(!parentTables.TryGetValue(rows[0].Table, out var parentName))
                    continue;

                var parentKeys = FindTableKeysKey(connection, tableKeys, parentName);
                var foreignKey = CreateForeignKeyKey(childName, childKeys, parentName, parentKeys, rows);
                if(foreignKey == null)
                    continue;

                counts.TryGetValue(parentName, out var count);
                count++;
                counts[parentName] = count;
                foreignKey.N = SqliteNames.CreateForeignKeyName(childName, parentName, count);
                result.Add(foreignKey);
            }
        }

        result.Sort(CompareForeignKeysByNameKey);
        return result;
    }

    private static List<string> ReadPrimaryKeyColumnsKey(SqliteConnection connection, string tableName)
    {
        var rows = ReadRows(connection, "SELECT name, pk FROM pragma_table_xinfo($table) WHERE pk > 0 ORDER BY pk", tableName);
        var result = new List<string>(rows.Count);
        foreach(var row in rows)
            result.Add((string)row[0]);

        return result;
    }

    private static List<DbKey> ReadUniqueKeysKey(SqliteConnection connection, string tableName)
    {
        var result = new List<DbKey>();
        var indexes = ReadRows(connection, "SELECT name FROM pragma_index_list($table) WHERE origin = 'u'", tableName);
        foreach(var index in indexes)
        {
            var columnRows = ReadRows(connection, "SELECT name FROM pragma_index_info($table) ORDER BY seqno", (string)index[0]);
            var columns = new List<string>(columnRows.Count);
            foreach(var columnRow in columnRows)
            {
                //an expression in a unique constraint has no column name
                if(columnRow[0] != null)
                    columns.Add((string)columnRow[0]);
            }

            if(columns.Count > 0)
                result.Add(CreateDbKeyKey(SqliteNames.CreateUniqueKeyName(tableName, columns), columns));
        }

        result.Sort(CompareDbKeysByNameKey);
        return result;
    }

    private static DbKey CreateDbKeyKey(string name, List<string> columns)
    {
        var properties = new List<DbKeyProperty>(columns.Count);
        foreach(var column in columns)
            properties.Add(new DbKeyProperty { SN = column });

        return new DbKey { SN = name, Ps = properties };
    }

    private static TableKeysKey FindTableKeysKey(SqliteConnection connection, Dictionary<string, TableKeysKey> cache, string tableName)
    {
        if(cache.TryGetValue(tableName, out var keys))
            return keys;

        keys = new TableKeysKey
        {
            PrimaryColumns = ReadPrimaryKeyColumnsKey(connection, tableName),
            UniqueKeys = ReadUniqueKeysKey(connection, tableName),
        };
        var rows = ReadRows(connection, "SELECT name FROM pragma_table_xinfo($table) ORDER BY cid", tableName);
        keys.Columns = new List<string>(rows.Count);
        foreach(var row in rows)
            keys.Columns.Add((string)row[0]);

        cache.Add(tableName, keys);
        return keys;
    }

    //the foreign keys of a table, each the rows of one id in the order of seq, by descending id, which is the declaration order
    private static List<List<ForeignKeyRowKey>> ReadForeignKeyRowsKey(SqliteConnection connection, string tableName)
    {
        var sql = "SELECT id, seq, \"table\", \"from\", \"to\" FROM pragma_foreign_key_list($table) ORDER BY id DESC, seq";
        var rows = ReadRows(connection, sql, tableName);
        var result = new List<List<ForeignKeyRowKey>>();
        var lastId = -1L;
        var current = (List<ForeignKeyRowKey>)null;
        foreach(var row in rows)
        {
            var id = Convert.ToInt64(row[0]);
            if(current == null || id != lastId)
            {
                current = new List<ForeignKeyRowKey>();
                result.Add(current);
                lastId = id;
            }

            current.Add(new ForeignKeyRowKey
            {
                Table = (string)row[2],
                From = (string)row[3],
                To = (string)row[4],
            });
        }

        return result;
    }

    //the real names of the tables (not views) by any case, built once: a REFERENCES clause names its parent in any case
    private static Dictionary<string, string> CreateParentTablesKey(Dictionary<string, SqliteTable> tables)
    {
        var result = new Dictionary<string, string>(tables.Count, StringComparer.OrdinalIgnoreCase);
        foreach(var table in tables.Values)
        {
            if(!table.IsView)
                result.TryAdd(table.Name, table.Name);
        }

        return result;
    }

    private static FKey CreateForeignKeyKey(string childName, TableKeysKey childKeys, string parentName, TableKeysKey parentKeys, List<ForeignKeyRowKey> rows)
    {
        var parentColumns = new List<string>(rows.Count);
        if(rows[0].To == null)
        {
            parentColumns.AddRange(parentKeys.PrimaryColumns);
            if(parentColumns.Count != rows.Count)
                return null;
        }
        else
        {
            foreach(var row in rows)
            {
                var parentColumn = FindRealNameKey(parentKeys.Columns, row.To);
                if(parentColumn == null)
                    return null;

                parentColumns.Add(parentColumn);
            }
        }

        var childColumns = new List<string>(rows.Count);
        foreach(var row in rows)
        {
            var childColumn = FindRealNameKey(childKeys.Columns, row.From);
            if(childColumn == null)
                return null;

            childColumns.Add(childColumn);
        }

        var parentKeyName = FindParentKeyNameKey(parentName, parentKeys, parentColumns);
        if(parentKeyName == null)
            return null;

        var parts = new FKeyPartCollection();
        for(var i = 0; i < rows.Count; i++)
            parts.Add(new FKeyPart { CCol = childColumns[i], PCol = parentColumns[i] });

        return new FKey
        {
            CT = childName,
            PT = parentName,
            CSc = SchemaName,
            PSc = SchemaName,
            PKey = parentKeyName,
            FKParts = parts,
        };
    }

    //the name of the parent's PK or UK that has exactly these columns, as GetKeys names it; null when there is none
    private static string FindParentKeyNameKey(string parentName, TableKeysKey parentKeys, List<string> parentColumns)
    {
        if(IsSameColumnSetKey(parentKeys.PrimaryColumns, parentColumns))
            return SqliteNames.CreatePrimaryKeyName(parentName);

        foreach(var uniqueKey in parentKeys.UniqueKeys)
        {
            var columns = new List<string>(uniqueKey.Ps.Count);
            foreach(var property in uniqueKey.Ps)
                columns.Add(property.SN);

            if(IsSameColumnSetKey(columns, parentColumns))
                return uniqueKey.SN;
        }

        return null;
    }

    private static bool IsSameColumnSetKey(List<string> first, List<string> second)
    {
        if(first.Count < 1 || first.Count != second.Count)
            return false;

        foreach(var name in first)
        {
            if(FindRealNameKey(second, name) == null)
                return false;
        }

        foreach(var name in second)
        {
            if(FindRealNameKey(first, name) == null)
                return false;
        }

        return true;
    }

    private static string FindRealNameKey(List<string> names, string writtenName)
    {
        foreach(var name in names)
        {
            if(string.Equals(name, writtenName, StringComparison.OrdinalIgnoreCase))
                return name;
        }

        return null;
    }

    private static int CompareDbKeysByNameKey(DbKey x, DbKey y)
    {
        return StringComparer.InvariantCulture.Compare(x.SN, y.SN);
    }

    private static int CompareForeignKeysByNameKey(FKey x, FKey y)
    {
        return StringComparer.InvariantCulture.Compare(x.N, y.N);
    }

    private sealed class TableKeysKey
    {
        public List<string> Columns { get; set; }

        public List<string> PrimaryColumns { get; set; }

        public List<DbKey> UniqueKeys { get; set; }
    }

    private sealed class ForeignKeyRowKey
    {
        public string Table { get; set; }

        public string From { get; set; }

        public string To { get; set; }
    }
}
