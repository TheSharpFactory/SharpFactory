#region Usings
using System.IO;
using Microsoft.Data.Sqlite;
using SF.Tests;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// Test databases: a SQLite file created in a test folder from a SQL script, or from a fixture script.
/// </summary>
internal static class SqliteTestDatabase
{
    /// <summary>
    /// Creates <paramref name="fileName"/> in the folder, runs the script on it and returns the file path. The
    /// connection is closed and not pooled, so the reader can open the file and the folder can be deleted.
    /// </summary>
    public static string Create(TestFolder folder, string fileName, string sql)
    {
        var path = folder.Combine(fileName);
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        };

        using(var connection = new SqliteConnection(builder.ToString()))
        {
            connection.Open();
            using(var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
        }

        return path;
    }

    /// <summary>
    /// Creates a database from a script in the Fixtures folder, for example "Coverage.sqlite.sql".
    /// </summary>
    public static string CreateFromFixture(TestFolder folder, string fixtureFileName)
    {
        var script = File.ReadAllText(Path.Combine(System.AppContext.BaseDirectory, "Fixtures", fixtureFileName));
        return Create(folder, Path.ChangeExtension(fixtureFileName, ".db"), script);
    }
}
