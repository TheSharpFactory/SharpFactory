namespace SF.Sqlite;

/// <summary>
/// A table or view of a SQLite database, from pragma_table_list.
/// </summary>
internal sealed class SqliteTable
{
    /// <summary>
    /// The name as the database has it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// True for a view, false for a table.
    /// </summary>
    public bool IsView { get; set; }

    /// <summary>
    /// A STRICT table: its columns can only be INT, INTEGER, REAL, TEXT, BLOB or ANY.
    /// </summary>
    public bool IsStrict { get; set; }

    /// <summary>
    /// A WITHOUT ROWID table: an INTEGER PRIMARY KEY column is not a rowid, so it is not an identity column.
    /// </summary>
    public bool IsWithoutRowId { get; set; }
}
