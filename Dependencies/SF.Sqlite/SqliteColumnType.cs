namespace SF.Sqlite;

/// <summary>
/// A SQLite declared type translated to the type the SQL Server reader gives: a type id of Lookup and a size.
/// </summary>
internal sealed class SqliteColumnType
{
    /// <summary>
    /// The Lookup type id (Lookup.TypeIds), or -1 when the type is not supported (ANY in a STRICT table).
    /// </summary>
    public int TypeId { get; set; }

    /// <summary>
    /// The size, as SQL Server's CHARACTER_MAXIMUM_LENGTH gives it: the length of char, varchar, nchar, nvarchar,
    /// binary and varbinary, -1 for max, the fixed size SQL Server gives image, ntext, hierarchyid, xml, geography and
    /// geometry, and null for every other type.
    /// </summary>
    public int? Size { get; set; }
}
