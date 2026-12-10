#region Usings
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
#endregion

namespace SF.Sqlite;

/// <summary>
/// Names for primary keys, unique keys and foreign keys. SQLite does not keep them, so they are made the same way every
/// time from the table and column names.
/// </summary>
internal static class SqliteNames
{
    /// <summary>
    /// PK_&lt;table&gt;.
    /// </summary>
    public static string CreatePrimaryKeyName(string tableName)
    {
        if(tableName == null)
            throw new ArgumentNullException(nameof(tableName));

        return string.Concat("PK_", CleanName(tableName));
    }

    /// <summary>
    /// UK_&lt;table&gt;_&lt;column&gt;_&lt;column&gt;..., the columns in the order of the key.
    /// </summary>
    public static string CreateUniqueKeyName(string tableName, List<string> columnNames)
    {
        if(tableName == null)
            throw new ArgumentNullException(nameof(tableName));

        if(columnNames == null)
            throw new ArgumentNullException(nameof(columnNames));

        if(columnNames.Count < 1)
            throw new ArgumentException("A unique key needs at least one column.", nameof(columnNames));

        var builder = new StringBuilder();
        builder.Append("UK_");
        builder.Append(CleanName(tableName));
        AppendColumnNames(builder, columnNames);
        return builder.ToString();
    }

    /// <summary>
    /// FK_&lt;child&gt;_&lt;parent&gt; for the first foreign key from a child table to a parent table, then
    /// FK_&lt;child&gt;_&lt;parent&gt;_2, _3... (<paramref name="number"/> is 1 for the first).
    /// </summary>
    public static string CreateForeignKeyName(string childTableName, string parentTableName, int number)
    {
        if(childTableName == null)
            throw new ArgumentNullException(nameof(childTableName));

        if(parentTableName == null)
            throw new ArgumentNullException(nameof(parentTableName));

        if(number < 1)
            throw new ArgumentOutOfRangeException(nameof(number), number, "The number of a foreign key is 1 or more.");

        var builder = new StringBuilder();
        builder.Append("FK_");
        builder.Append(CleanName(childTableName));
        builder.Append('_');
        builder.Append(CleanName(parentTableName));
        if(number > 1)
        {
            builder.Append('_');
            builder.Append(number.ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static string CleanName(string name)
    {
        var chars = new char[name.Length];
        for(var i = 0; i < name.Length; i++)
        {
            if(IsNameCharacter(name[i]))
                chars[i] = name[i];
            else
                chars[i] = '_';
        }

        return new string(chars);
    }

    private static bool IsNameCharacter(char character)
    {
        if(character >= 'a' && character <= 'z')
            return true;

        if(character >= 'A' && character <= 'Z')
            return true;

        if(character >= '0' && character <= '9')
            return true;

        return character == '_';
    }

    private static void AppendColumnNames(StringBuilder builder, List<string> columnNames)
    {
        for(var i = 0; i < columnNames.Count; i++)
        {
            if(columnNames[i] == null)
                throw new ArgumentNullException(nameof(columnNames), "A column name is null.");

            builder.Append('_');
            builder.Append(CleanName(columnNames[i]));
        }
    }
}
