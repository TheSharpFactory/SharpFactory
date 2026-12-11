namespace SF.Models;

/// <summary>
/// The database a model reads its schema from and its generated code runs against. SqlServer is 0, so it is never
/// written to the model file and the files of earlier versions stay the same.
/// </summary>
public enum DatabaseKind : int
{
    SqlServer = 0,
    Sqlite = 1
}
