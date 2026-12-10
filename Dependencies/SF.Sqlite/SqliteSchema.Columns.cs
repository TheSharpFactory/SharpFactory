#region Usings
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using SF.Models;
#endregion

namespace SF.Sqlite;

internal static partial class SqliteSchema
{
    /// <summary>
    /// The query of the columns of a table or view: name, declared type, notnull, default, pk (the position in the
    /// primary key, 0 when not part of it) and hidden (0 normal, 1 hidden column of a virtual table, 2 VIRTUAL
    /// generated, 3 STORED generated).
    /// </summary>
    private const string _readColumnsSql = "SELECT name, type, \"notnull\", dflt_value, pk, hidden FROM pragma_table_xinfo($table) ORDER BY cid";

    /// <summary>
    /// The columns of the given tables or views, in the shape of StoreUtils.GetProperties: the key is the table name
    /// and the value its columns in column order. Names that are not in the database are left out.
    /// </summary>
    public static Dictionary<string, List<Property>> GetProperties(SqliteConnection connection, string[] tableNames)
    {
        var tables = GetTablesByName(connection);
        var anyStrict = HasStrictTableColumns(tables);
        var result = new Dictionary<string, List<Property>>(tableNames.Length, StringComparer.Ordinal);
        foreach(var name in tableNames)
        {
            if(!tables.TryGetValue(name, out var table) || result.ContainsKey(name))
                continue;

            //SQLite never marks a view STRICT: its INT column reads as bigint like the STRICT column it comes from
            var strict = table.IsView ? anyStrict : table.IsStrict;
            result.Add(name, CreatePropertiesColumns(connection, name, strict));
        }

        return result;
    }

    /// <summary>
    /// The identity and computed columns of the given tables (views are skipped), in the shape of
    /// StoreUtils.GetIdentityComputedGeneratedColumns: the key is the table name. Tables with none are not in it.
    /// The identity column is the rowid alias: the only primary key column, declared exactly INTEGER, of a table that
    /// is not WITHOUT ROWID. A generated column (VIRTUAL or STORED) is computed. IsGenerated (the SQL Server temporal
    /// column) is never set.
    /// </summary>
    public static Dictionary<string, List<IdentityComputedGeneratedInfo>> GetIdentityComputedGeneratedColumns(SqliteConnection connection, string[] tableNames)
    {
        var tables = GetTablesByName(connection);
        var result = new Dictionary<string, List<IdentityComputedGeneratedInfo>>(StringComparer.Ordinal);
        foreach(var name in tableNames)
        {
            if(!tables.TryGetValue(name, out var table) || table.IsView || result.ContainsKey(name))
                continue;

            var infos = CreateIdentityInfosColumns(connection, table);
            if(infos.Count > 0)
                result.Add(name, infos);
        }

        return result;
    }

    /// <summary>
    /// Why the table or view cannot be in the model, or null when it can: "column 'X' has the type ANY, which is not
    /// supported" for an ANY column of a STRICT table, and "its columns cannot be read: ..." for a view SQLite cannot
    /// read (SQLite lets a table be dropped under a view; reading such a view fails, and it would stop the whole model).
    /// </summary>
    public static string FindUnsupportedColumn(SqliteConnection connection, SqliteTable table)
    {
        if(table.IsView)
            return FindUnreadableViewColumns(connection, table);

        if(!table.IsStrict)
            return null;

        var rows = ReadRows(connection, _readColumnsSql, table.Name);
        foreach(var row in rows)
        {
            if(IsHiddenColumn(row))
                continue;

            var declared = ((string)row[1] ?? string.Empty).Trim();
            if(string.Equals(declared, "ANY", StringComparison.OrdinalIgnoreCase))
                return "column '" + (string)row[0] + "' has the type ANY, which is not supported";
        }

        return null;
    }

    private static string FindUnreadableViewColumns(SqliteConnection connection, SqliteTable view)
    {
        try
        {
            ReadRows(connection, _readColumnsSql, view.Name);
            return null;
        }
        catch(SqliteException ex)
        {
            return "its columns cannot be read: " + ex.Message;
        }
    }

    private static bool HasStrictTableColumns(Dictionary<string, SqliteTable> tables)
    {
        foreach(var table in tables.Values)
        {
            if(table.IsStrict)
                return true;
        }

        return false;
    }

    private static List<Property> CreatePropertiesColumns(SqliteConnection connection, string tableName, bool strict)
    {
        var rows = ReadRows(connection, _readColumnsSql, tableName);
        var result = new List<Property>(rows.Count);
        foreach(var row in rows)
        {
            if(IsHiddenColumn(row))
                continue;

            var mapped = SqliteTypeMap.MapDeclaredType((string)row[1] ?? string.Empty, strict);
            var isNotNull = Convert.ToInt64(row[2], CultureInfo.InvariantCulture) == 1 || Convert.ToInt64(row[4], CultureInfo.InvariantCulture) > 0;
            var isComputed = false;
            if(mapped.TypeId != -1)
                isComputed = Lookup.AutoComputedTypes.Contains(Lookup.TypeInfo[mapped.TypeId].StoreType);

            result.Add(new Property
            {
                SN = (string)row[0],
                TId = mapped.TypeId,
                S = mapped.Size,
                Def = SqliteDefaults.ConvertDefault((string)row[3]),
                Nul = isNotNull ? YesOrNo.No : YesOrNo.Yes,
                IsComp = isComputed ? YesOrNo.Yes : YesOrNo.No,
            });
        }

        return result;
    }

    private static List<IdentityComputedGeneratedInfo> CreateIdentityInfosColumns(SqliteConnection connection, SqliteTable table)
    {
        var rows = ReadRows(connection, _readColumnsSql, table.Name);
        var result = new List<IdentityComputedGeneratedInfo>();
        var identityName = FindIdentityColumn(rows, table);
        foreach(var row in rows)
        {
            if(IsHiddenColumn(row))
                continue;

            var name = (string)row[0];
            var isIdentity = identityName != null && string.Equals(name, identityName, StringComparison.Ordinal);
            var hidden = Convert.ToInt64(row[5], CultureInfo.InvariantCulture);
            var isComputed = hidden == 2 || hidden == 3;
            if(!isIdentity && !isComputed)
                continue;

            result.Add(new IdentityComputedGeneratedInfo
            {
                Entity = table.Name,
                Property = name,
                IsIdentity = isIdentity,
                IsComputed = isComputed,
                IsGenerated = false,
            });
        }

        return result;
    }

    /// <summary>
    /// The name of the rowid alias column (the only primary key column, declared exactly INTEGER, in a table that is
    /// not WITHOUT ROWID), or null when the table has none.
    /// </summary>
    private static string FindIdentityColumn(List<object[]> rows, SqliteTable table)
    {
        if(table.IsWithoutRowId)
            return null;

        var count = 0;
        var found = (object[])null;
        foreach(var row in rows)
        {
            if(Convert.ToInt64(row[4], CultureInfo.InvariantCulture) > 0)
            {
                count++;
                found = row;
            }
        }

        if(count != 1)
            return null;

        var declared = ((string)found[1] ?? string.Empty).Trim();
        if(!string.Equals(declared, "INTEGER", StringComparison.OrdinalIgnoreCase))
            return null;

        return (string)found[0];
    }

    private static bool IsHiddenColumn(object[] row)
    {
        return Convert.ToInt64(row[5], CultureInfo.InvariantCulture) == 1;
    }
}
