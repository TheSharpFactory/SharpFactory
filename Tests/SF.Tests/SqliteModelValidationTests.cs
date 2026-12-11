#region Usings
using SF.Engine;
using SF.Models;
using System.Globalization;
using Xunit;
#endregion

namespace SF.Tests;

public sealed class SqliteModelValidationTests
{
    private static ConnectionInfo CreateSqlite(string file, string database)
    {
        return new ConnectionInfo { Kind = DatabaseKind.Sqlite, Server = file, Database = database };
    }

    private static ModelContainer CreateSqliteContainer(string file)
    {
        var container = Fixtures.LoadCoverage();
        container.Models[0].ConInfo = CreateSqlite(file, "Shop");
        return container;
    }

    [Fact]
    public void ABlankSqliteFileIsRequiredWithoutAServerMessage()
    {
        var errors = ModelValidation.ValidateDbInfo(null, "Shop", CreateSqlite("", "Shop"), true);

        Assert.Contains(ModelValidation.SqliteFileRequired, errors);
        Assert.DoesNotContain(ModelValidation.ServerRequired, errors);
    }

    [Fact]
    public void AMissingSqliteFileIsReported()
    {
        using(var folder = new TestFolder())
        {
            var errors = ModelValidation.ValidateDbInfo(null, "Shop", CreateSqlite(folder.Combine("missing.db"), "missing"), true);

            Assert.Contains(ModelValidation.SqliteFileNotFound, errors);
            Assert.DoesNotContain(ModelValidation.SqliteFileRequired, errors);
        }
    }

    [Fact]
    public void AnExistingSqliteFileIsValidWithoutSignInMessages()
    {
        using(var folder = new TestFolder())
        {
            var file = folder.Combine("shop.db");
            System.IO.File.WriteAllText(file, "x");
            var conInfo = CreateSqlite(file, "shop");
            conInfo.DisableIntegratedSecurity = true;
            conInfo.User = "";

            var errors = ModelValidation.ValidateDbInfo(null, "Shop", conInfo, true);

            Assert.Empty(errors);
        }
    }

    [Fact]
    public void ASqliteDatabaseNamedMasterIsRefused()
    {
        using(var folder = new TestFolder())
        {
            var file = folder.Combine("master.db");
            System.IO.File.WriteAllText(file, "x");

            var errors = ModelValidation.ValidateDbInfo(null, "Shop", CreateSqlite(file, "master"), true);

            Assert.Contains(ModelValidation.DatabaseIsMaster, errors);
        }
    }

    [Fact]
    public void ASqliteModelCannotJoinASqlServerFile()
    {
        using(var folder = new TestFolder())
        {
            var file = folder.Combine("shop.db");
            System.IO.File.WriteAllText(file, "x");
            var container = Fixtures.LoadCoverage();

            var errors = ModelValidation.ValidateDbInfo(container, "Other", CreateSqlite(file, "shop"), true);

            Assert.Contains(string.Format(CultureInfo.InvariantCulture, ModelValidation.KindDiffersFromFile, "SQL Server"), errors);
        }
    }

    [Fact]
    public void ASqlServerModelCannotJoinASqliteFile()
    {
        using(var folder = new TestFolder())
        {
            var file = folder.Combine("shop.db");
            System.IO.File.WriteAllText(file, "x");
            var container = CreateSqliteContainer(file);
            var conInfo = new ConnectionInfo { Server = "localhost", Database = "Sales", DisableIntegratedSecurity = false };

            var errors = ModelValidation.ValidateDbInfo(container, "Other", conInfo, true);

            Assert.Contains(string.Format(CultureInfo.InvariantCulture, ModelValidation.KindDiffersFromFile, "SQLite"), errors);
        }
    }

    //the model itself is not "another model of the file": only the others decide the file's type
    [Fact]
    public void TheKindCheckLeavesOutTheModelItself()
    {
        using(var folder = new TestFolder())
        {
            var file = folder.Combine("shop.db");
            System.IO.File.WriteAllText(file, "x");
            var container = Fixtures.LoadCoverage();
            var name = container.Models[0].Name;
            var kindMessage = string.Format(CultureInfo.InvariantCulture, ModelValidation.KindDiffersFromFile, "SQL Server");

            var alone = ModelValidation.ValidateDbInfo(container, name, CreateSqlite(file, "shop"), false);

            var other = container.Models[0].Clone();
            other.Name = "Other";
            container.Models.Add(other);
            var withOther = ModelValidation.ValidateDbInfo(container, name, CreateSqlite(file, "shop"), false);

            Assert.DoesNotContain(kindMessage, alone);
            Assert.Contains(kindMessage, withOther);
        }
    }

    [Fact]
    public void SqlServerMessagesAreUnchanged()
    {
        var errors = ModelValidation.ValidateDbInfo(null, "Shop", new ConnectionInfo(), true);

        Assert.Contains(ModelValidation.ServerRequired, errors);
        Assert.Contains(ModelValidation.DatabaseRequired, errors);
    }

    [Fact]
    public void AFileCheckRefusesAMixOfDatabaseTypes()
    {
        using(var folder = new TestFolder())
        {
            var container = Fixtures.LoadCoverage();
            var second = container.Models[0].Clone();
            second.Name = "SqliteShop";
            second.ConInfo = CreateSqlite(folder.Combine("shop.db"), "shop");
            container.Models.Add(second);

            var problem = ModelFileCheck.Check(container);

            Assert.Equal("It mixes SQL Server and SQLite models: a model file has one database type.", problem);
        }
    }

    [Fact]
    public void AFileCheckAcceptsAllSqliteModels()
    {
        using(var folder = new TestFolder())
        {
            var container = CreateSqliteContainer(folder.Combine("shop.db"));

            Assert.Null(ModelFileCheck.Check(container));
        }
    }
}
