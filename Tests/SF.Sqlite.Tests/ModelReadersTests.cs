#region Usings
using System.IO;
using SF.Engine;
using SF.Models;
using SF.Tests;
using SF.Utils;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// ModelReaders routing by the connection's type. Reading a SQL Server database needs a server, so the SQL Server side is
/// checked only where no database is read (building from no selected objects).
/// </summary>
public sealed class ModelReadersTests
{
    private const string _script = @"
CREATE TABLE Region (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT);
CREATE TABLE Store (Id INTEGER PRIMARY KEY, RegionId INT REFERENCES Region (Id));
";

    [Fact]
    public void AValidFileIsAccepted()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "valid.db", _script);

            var isValid = ModelReaders.Instance.ValidateConnection(SqliteModelBuilder.CreateConnectionInfo(path), out var reason);

            Assert.True(isValid);
            Assert.Null(reason);
        }
    }

    [Fact]
    public void AMissingFileIsRefusedAndNotCreated()
    {
        using(var folder = new TestFolder())
        {
            var path = folder.Combine("missing.db");

            var isValid = ModelReaders.Instance.ValidateConnection(SqliteModelBuilder.CreateConnectionInfo(path), out var reason);

            Assert.False(isValid);
            Assert.Equal("The SQLite file does not exist.", reason);
            Assert.False(File.Exists(path));
        }
    }

    [Fact]
    public void ABlankPathIsRefused()
    {
        var conInfo = new ConnectionInfo { Server = "  ", Database = "x", Kind = DatabaseKind.Sqlite };

        var isValid = ModelReaders.Instance.ValidateConnection(conInfo, out var reason);

        Assert.False(isValid);
        Assert.Equal("The SQLite file does not exist.", reason);
    }

    [Fact]
    public void ATextFileIsRefused()
    {
        using(var folder = new TestFolder())
        {
            var path = folder.Combine("text.db");
            File.WriteAllText(path, "This is not a database, just some text that is longer than a SQLite header would be, to be sure it is read as a file.");

            var isValid = ModelReaders.Instance.ValidateConnection(SqliteModelBuilder.CreateConnectionInfo(path), out var reason);

            Assert.False(isValid);
            Assert.False(string.IsNullOrWhiteSpace(reason));
        }
    }

    [Fact]
    public void ReadReturnsTheFilesTables()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "read.db", _script);

            var categories = ModelReaders.Instance.Read(SqliteModelBuilder.CreateConnectionInfo(path));

            var main = categories.GetByName(DbCategoryNames.Entities).Schemas.GetByName("Main");
            Assert.True(main.Objects.Contains("Region"));
            Assert.True(main.Objects.Contains("Store"));
        }
    }

    [Fact]
    public void PopulateBuildsASqliteModel()
    {
        using(var folder = new TestFolder())
        {
            var path = SqliteTestDatabase.Create(folder, "populate.db", _script);
            var conInfo = SqliteModelBuilder.CreateConnectionInfo(path);
            var categories = ModelReaders.Instance.Read(conInfo);
            foreach(var category in categories)
            {
                foreach(var schema in category.Schemas)
                {
                    foreach(var o in schema.Objects)
                        o.IsSelected = true;
                }
            }

            var model = ModelReaders.Instance.Populate("Shop", conInfo, Defaults.ModelLayers(), categories, NullProgressLog.Instance, null);

            Assert.Equal(DatabaseKind.Sqlite, model.ConInfo.Kind);
            var entities = model.Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Main").Entities;
            Assert.True(entities.Contains("Region"));
            Assert.True(entities.Contains("Store"));
        }
    }

    //the type decides: with nothing selected the SQL Server builder opens no database, while the SQLite one always opens
    //the file, so a SQL Server connection whose Server is a missing file builds and updates only on the SQL Server side
    [Fact]
    public void ASqlServerConnectionGoesToTheSqlServerCode()
    {
        using(var folder = new TestFolder())
        {
            var conInfo = new ConnectionInfo { Server = folder.Combine("missing.db"), Database = "missing", Kind = DatabaseKind.SqlServer };

            var model = ModelReaders.Instance.Populate("Shop", conInfo, Defaults.ModelLayers(), Defaults.DbCategories(), NullProgressLog.Instance, null);
            var updated = ModelReaders.Instance.Update(model, Defaults.DbCategories(), NullProgressLog.Instance, null);

            Assert.Equal(DatabaseKind.SqlServer, updated.ConInfo.Kind);
            Assert.False(File.Exists(conInfo.Server));
        }
    }

    //and the other way round: the same call with a SQLite connection opens the file, which is missing
    [Fact]
    public void ASqliteConnectionGoesToTheSqliteCode()
    {
        using(var folder = new TestFolder())
        {
            var conInfo = new ConnectionInfo { Server = folder.Combine("missing.db"), Database = "missing", Kind = DatabaseKind.Sqlite };

            var thrown = (Microsoft.Data.Sqlite.SqliteException)null;
            try
            {
                ModelReaders.Instance.Populate("Shop", conInfo, Defaults.ModelLayers(), Defaults.DbCategories(), NullProgressLog.Instance, null);
            }
            catch(Microsoft.Data.Sqlite.SqliteException ex)
            {
                thrown = ex;
            }

            Assert.NotNull(thrown);
            Assert.False(File.Exists(conInfo.Server));
        }
    }
}
