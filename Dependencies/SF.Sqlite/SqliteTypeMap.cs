#region Usings
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SF.Models;
#endregion

namespace SF.Sqlite;

/// <summary>
/// Translates a SQLite declared type (as pragma_table_xinfo gives it, for example "NVARCHAR(100)", "DECIMAL(9,2)",
/// "INTEGER" or "") to the type the SQL Server reader gives: a Lookup type id and a size.
/// </summary>
internal static class SqliteTypeMap
{
    /// <summary>
    /// SQLite type names that mean something else than the Lookup type of the same name (or that Lookup does not have),
    /// and SQL Server type names that SQL Server's reader reports as another type (sysname is nvarchar(128), rowversion
    /// is timestamp), mapped to the store type name they give.
    /// </summary>
    private static readonly Dictionary<string, string> _sqliteNames = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "integer", "bigint" },
        { "real", "float" },
        { "double", "float" },
        { "double precision", "float" },
        { "text", "nvarchar" },
        { "clob", "nvarchar" },
        { "blob", "varbinary" },
        { "boolean", "bit" },
        { "bool", "bit" },
        { "timestamp", "datetime" },
        { "guid", "uniqueidentifier" },
        { "uuid", "uniqueidentifier" },
        { "sysname", "nvarchar" },
        { "rowversion", "timestamp" }
    };

    /// <summary>
    /// The sizes of the <see cref="_sqliteNames"/> results that have one (the others have none).
    /// </summary>
    private static readonly Dictionary<string, int> _sqliteNameSizes = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        { "text", -1 },
        { "clob", -1 },
        { "blob", -1 },
        { "sysname", 128 }
    };

    /// <summary>
    /// The sizes SQL Server's CHARACTER_MAXIMUM_LENGTH gives the Lookup types that take no length.
    /// </summary>
    private static readonly Dictionary<string, int> _fixedSizes = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        { "image", 2147483647 },
        { "ntext", 1073741823 },
        { "hierarchyid", 892 },
        { "xml", -1 },
        { "geography", -1 },
        { "geometry", -1 }
    };

    /// <summary>
    /// The store types that take a length.
    /// </summary>
    private static readonly HashSet<string> _sizedTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "char",
        "varchar",
        "nchar",
        "nvarchar",
        "binary",
        "varbinary"
    };

    /// <summary>
    /// The type of a column. <paramref name="isStrictTable"/> is true for a column of a STRICT table, and for a column
    /// of a view when the database has a STRICT table: SQLite never marks a view STRICT, and a view's INT column then
    /// reads as bigint like the STRICT table column it comes from.
    /// </summary>
    public static SqliteColumnType MapDeclaredType(string declaredType, bool isStrictTable)
    {
        var normalized = Normalize(declaredType);
        var baseName = GetBaseName(normalized);
        var arguments = GetArguments(normalized);

        if(baseName.Length == 0)
        {
            return CreateType("nvarchar", -1);
        }

        if(isStrictTable)
        {
            var strictType = MapStrictType(baseName);
            if(strictType != null)
            {
                return strictType;
            }
        }

        if(_sqliteNames.TryGetValue(baseName, out var sqliteName))
        {
            if(_sqliteNameSizes.TryGetValue(baseName, out var sqliteNameSize))
            {
                return CreateType(sqliteName, sqliteNameSize);
            }

            return CreateType(sqliteName, null);
        }

        if(Lookup.GetTypeId(baseName) != -1)
        {
            if(_sizedTypes.Contains(baseName))
            {
                return CreateType(baseName, ParseSize(arguments));
            }

            if(_fixedSizes.TryGetValue(baseName, out var fixedSize))
            {
                return CreateType(baseName, fixedSize);
            }

            return CreateType(baseName, null);
        }

        return MapByAffinity(baseName, arguments);
    }

    /// <summary>
    /// The type of a STRICT table column, or null when the base name is not one of the STRICT rules.
    /// </summary>
    private static SqliteColumnType MapStrictType(string baseName)
    {
        switch(baseName)
        {
            case "int":
            case "integer":
                return CreateType("bigint", null);
            case "real":
                return CreateType("float", null);
            case "text":
                return CreateType("nvarchar", -1);
            case "blob":
                return CreateType("varbinary", -1);
            case "any":
                return new SqliteColumnType { TypeId = -1, Size = null };
            default:
                return null;
        }
    }

    /// <summary>
    /// The type SQLite's affinity rules give a declared type name (sqlite.org/datatype3.html, section 3.1).
    /// </summary>
    private static SqliteColumnType MapByAffinity(string baseName, List<string> arguments)
    {
        if(baseName.Contains("int", StringComparison.Ordinal))
        {
            return CreateType("bigint", null);
        }

        if(baseName.Contains("char", StringComparison.Ordinal)
            || baseName.Contains("clob", StringComparison.Ordinal)
            || baseName.Contains("text", StringComparison.Ordinal))
        {
            return CreateType("nvarchar", ParseSize(arguments));
        }

        if(baseName.Contains("blob", StringComparison.Ordinal))
        {
            return CreateType("varbinary", -1);
        }

        if(baseName.Contains("real", StringComparison.Ordinal)
            || baseName.Contains("floa", StringComparison.Ordinal)
            || baseName.Contains("doub", StringComparison.Ordinal))
        {
            return CreateType("float", null);
        }

        return CreateType("decimal", null);
    }

    /// <summary>
    /// The size from the first argument: the integer it holds, or -1 when there is none or it is not an integer (max).
    /// </summary>
    private static int ParseSize(List<string> arguments)
    {
        if(arguments.Count == 0)
        {
            return -1;
        }

        if(int.TryParse(arguments[0], NumberStyles.None, CultureInfo.InvariantCulture, out var size))
        {
            return size;
        }

        return -1;
    }

    /// <summary>
    /// Trims, lowercases and collapses the inner whitespace to single spaces. null counts as "".
    /// </summary>
    private static string Normalize(string declaredType)
    {
        if(declaredType == null)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(declaredType.Length);
        var pendingSpace = false;
        foreach(var character in declaredType.ToLowerInvariant())
        {
            if(char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if(pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The text before the first opening parenthesis, trimmed.
    /// </summary>
    private static string GetBaseName(string normalized)
    {
        var open = normalized.IndexOf('(', StringComparison.Ordinal);
        if(open == -1)
        {
            return normalized;
        }

        return normalized.Substring(0, open).Trim();
    }

    /// <summary>
    /// The comma-separated values between the first opening parenthesis and the last closing one, trimmed.
    /// </summary>
    private static List<string> GetArguments(string normalized)
    {
        var arguments = new List<string>();
        var open = normalized.IndexOf('(', StringComparison.Ordinal);
        if(open == -1)
        {
            return arguments;
        }

        var close = normalized.LastIndexOf(')');
        if(close < open)
        {
            close = normalized.Length;
        }

        var inside = normalized.Substring(open + 1, close - open - 1);
        var parts = inside.Split(',');
        foreach(var part in parts)
        {
            arguments.Add(part.Trim());
        }

        return arguments;
    }

    /// <summary>
    /// The column type of a store type name and a size.
    /// </summary>
    private static SqliteColumnType CreateType(string storeType, int? size)
    {
        return new SqliteColumnType { TypeId = Lookup.GetTypeId(storeType), Size = size };
    }
}
