#region Usings
using SF.Models;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// A model read from a SQLite file is marked as SQLite.
/// </summary>
public sealed class SqliteConnectionKindTests
{
    [Fact]
    public void TheConnectionOfASqliteFileIsMarkedSqlite()
    {
        Assert.Equal(DatabaseKind.Sqlite, SqliteModelBuilder.CreateConnectionInfo("shop.db").Kind);
    }
}
