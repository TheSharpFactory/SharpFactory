#region Usings
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using SF.Engine;
using SF.Models;
using SF.Tests;
using SF.Utils;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The SQLite reader builds the same model the SQL Server reader builds, so the generator runs on it unchanged. The
/// SQL Server model is Coverage.edmj, the SQLite one is read from Coverage.sqlite.sql and from Coverage.strict.sql.
/// </summary>
public sealed partial class SqliteModelParityTests
{
    private const string _modelName = "TestDb";

    //the schema name, SQLite's Main or SQL Server's Coverage, also inside names such as TestDb_Main_Store; both sides read the
    //same, so a word "Main" of the generator's own stays equal too
    private static readonly Regex _schemaNameRegex = new Regex(@"(?<![A-Za-z0-9])(?:Main|Coverage)(?![A-Za-z0-9])", RegexOptions.CultureInvariant);

    //the generated files that differ between the two models, each because of an allowed difference: the identity Id
    //columns as long (also in the files of the entities that point to them: PersonDetail, Shipment, Store), the view
    //columns, the made-up unique key name of Region (UK_Region_CountryCode_Name) and the entity list of RepoLookup.
    //Every other generated file must be the same
    private static readonly List<string> _filesExpectedToDiffer = new List<string>
    {
        "SFTest.Entity.Utils/Utils/TestDb/Coverage/AllTypeUtils.cs",
        "SFTest.Entity/TestDb/Coverage/AllType.cs",
        "SFTest.Entity/TestDb/Coverage/Employee.cs",
        "SFTest.Entity/TestDb/Coverage/EmployeeDirectory.cs",
        "SFTest.Entity/TestDb/Coverage/Order_Line.cs",
        "SFTest.Entity/TestDb/Coverage/Passport.cs",
        "SFTest.Entity/TestDb/Coverage/Person.cs",
        "SFTest.Entity/TestDb/Coverage/PropertyEnums/AllTypeProp.cs",
        "SFTest.Entity/TestDb/Coverage/PropertyEnums/EmployeeDirectoryProp.cs",
        "SFTest.Entity/TestDb/Coverage/PropertyEnums/EmployeeProp.cs",
        "SFTest.Entity/TestDb/Coverage/PropertyEnums/Order_LineProp.cs",
        "SFTest.Entity/TestDb/Coverage/PropertyEnums/PassportProp.cs",
        "SFTest.Entity/TestDb/Coverage/PropertyEnums/PersonProp.cs",
        "SFTest.Entity/TestDb/Coverage/PropertyEnums/StoreProp.cs",
        "SFTest.Entity/TestDb/Coverage/PropertyEnums/StoreRegionProp.cs",
        "SFTest.Entity/TestDb/Coverage/PropertyEnums/WarehouseProp.cs",
        "SFTest.Entity/TestDb/Coverage/Store.cs",
        "SFTest.Entity/TestDb/Coverage/StoreRegion.cs",
        "SFTest.Entity/TestDb/Coverage/Warehouse.cs",
        "SFTest.Query/Props/TestDb/Coverage/AllTypeProperty.cs",
        "SFTest.Query/Props/TestDb/Coverage/EmployeeDirectoryProperty.cs",
        "SFTest.Query/Props/TestDb/Coverage/EmployeeProperty.cs",
        "SFTest.Query/Props/TestDb/Coverage/Order_LineProperty.cs",
        "SFTest.Query/Props/TestDb/Coverage/PassportProperty.cs",
        "SFTest.Query/Props/TestDb/Coverage/PersonProperty.cs",
        "SFTest.Query/Props/TestDb/Coverage/StoreProperty.cs",
        "SFTest.Query/Props/TestDb/Coverage/StoreRegionProperty.cs",
        "SFTest.Query/Props/TestDb/Coverage/WarehouseProperty.cs",
        "SFTest.Repository.Interfaces/TestDb/Coverage/IAllTypeRepository.cs",
        "SFTest.Repository.Interfaces/TestDb/Coverage/IEmployeeRepository.cs",
        "SFTest.Repository.Interfaces/TestDb/Coverage/IOrder_LineRepository.cs",
        "SFTest.Repository.Interfaces/TestDb/Coverage/IPassportRepository.cs",
        "SFTest.Repository.Interfaces/TestDb/Coverage/IPersonRepository.cs",
        "SFTest.Repository.Interfaces/TestDb/Coverage/IRegionRepository.cs",
        "SFTest.Repository.Interfaces/TestDb/Coverage/IStoreRepository.cs",
        "SFTest.Repository.Interfaces/TestDb/Coverage/IWarehouseRepository.cs",
        "SFTest.Repository/Lookups/RepoLookup.cs",
        "SFTest.Repository/TestDb/Coverage/AllTypeRepository.cs",
        "SFTest.Repository/TestDb/Coverage/EmployeeDirectoryRepository.cs",
        "SFTest.Repository/TestDb/Coverage/EmployeeRepository.cs",
        "SFTest.Repository/TestDb/Coverage/Order_LineRepository.cs",
        "SFTest.Repository/TestDb/Coverage/PassportRepository.cs",
        "SFTest.Repository/TestDb/Coverage/PersonDetailRepository.cs",
        "SFTest.Repository/TestDb/Coverage/PersonRepository.cs",
        "SFTest.Repository/TestDb/Coverage/RegionRepository.cs",
        "SFTest.Repository/TestDb/Coverage/ShipmentRepository.cs",
        "SFTest.Repository/TestDb/Coverage/StoreRegionRepository.cs",
        "SFTest.Repository/TestDb/Coverage/StoreRepository.cs",
        "SFTest.Repository/TestDb/Coverage/WarehouseRepository.cs",
    };

    //the differences the header of Coverage.sqlite.sql lists: owner, field, SQL Server value, SQLite value
    private static readonly string[][] _allowedDifferences = new string[][]
    {
        //identity columns are INTEGER PRIMARY KEY: bigint (type 1) and not int (type 13). Shipment.Id is bigint in both
        new[] { "AllTypes.Id", "TId", "13", "1" },
        new[] { "Employee.Id", "TId", "13", "1" },
        new[] { "Order Line.Id", "TId", "13", "1" },
        new[] { "Passport.Id", "TId", "13", "1" },
        new[] { "Person.Id", "TId", "13", "1" },
        new[] { "Store.Id", "TId", "13", "1" },
        new[] { "Warehouse.Id", "TId", "13", "1" },
        //the types SQLite takes in its own meaning: real is 8 bytes (type 19 real -> 10 float) and text is nvarchar(max) (type 26 text -> 18 nvarchar, size -1)
        new[] { "AllTypes.RealCol", "TId", "19", "10" },
        new[] { "AllTypes.TextCol", "TId", "26", "18" },
        new[] { "AllTypes.TextCol", "S", "2147483647", "-1" },
        //the SQL Server-only columns: a SQLite database has none, so the SQLite fixture leaves them out (user, 2026-12-10)
        new[] { "AllTypes.HierarchyIdCol", "column", "present", "absent" },
        new[] { "AllTypes.SqlVariantCol", "column", "present", "absent" },
        new[] { "AllTypes.SysNameCol", "column", "present", "absent" },
        new[] { "AllTypes.XmlCol", "column", "present", "absent" },
        new[] { "AllTypes.GeographyCol", "column", "present", "absent" },
        new[] { "AllTypes.GeometryCol", "column", "present", "absent" },
        new[] { "AllTypes.RowVersionCol", "column", "present", "absent" },
        //the defaults written as SQLite literals (no N prefix), as CURRENT_TIMESTAMP (SQLite stores it as getdate()), and the dropped NEWID()
        new[] { "AllTypes.NVarCharCol", "Def", "(N'default text')", "('default text')" },
        new[] { "AuditLog.LoggedAt", "Def", "(sysutcdatetime())", "(getdate())" },
        new[] { "AllTypes.GuidCol", "Def", "(newid())", "<null>" },
        //the view Id columns come from INTEGER PRIMARY KEY columns: bigint and not int
        new[] { "view EmployeeDirectory.Id", "TId", "13", "1" },
        new[] { "view StoreRegions.Id", "TId", "13", "1" },
        //SQLite reports every view column nullable
        new[] { "view EmployeeDirectory.Id", "Nul", "No", "Yes" },
        new[] { "view EmployeeDirectory.Name", "Nul", "No", "Yes" },
        new[] { "view StoreRegions.Id", "Nul", "No", "Yes" },
        new[] { "view StoreRegions.Name", "Nul", "No", "Yes" },
        new[] { "view StoreRegions.RegionName", "Nul", "No", "Yes" },
        new[] { "view StoreRegions.CountryCode", "Nul", "No", "Yes" },
    };

    //the differences between the model of Coverage.sqlite.sql and the model of Coverage.strict.sql: owner, field, ordinary value, STRICT value
    private static readonly string[][] _allowedStrictDifferences = new string[][]
    {
        //the five STRICT types: every column type is INT (bigint, type 1), REAL (float, type 10), TEXT (nvarchar, type 18) or BLOB (varbinary, type 31), the lengths are dropped (size -1)
        new[] { "AllTypes.BinaryCol", "TId", "2", "31" },
        new[] { "AllTypes.BinaryCol", "S", "16", "-1" },
        new[] { "AllTypes.BitCol", "TId", "3", "1" },
        new[] { "AllTypes.CharCol", "TId", "4", "18" },
        new[] { "AllTypes.CharCol", "S", "10", "-1" },
        new[] { "AllTypes.DateCol", "TId", "5", "18" },
        new[] { "AllTypes.DateCol", "S", "<null>", "-1" },
        new[] { "AllTypes.DateTimeCol", "TId", "6", "18" },
        new[] { "AllTypes.DateTimeCol", "S", "<null>", "-1" },
        new[] { "AllTypes.DateTime2Col", "TId", "7", "18" },
        new[] { "AllTypes.DateTime2Col", "S", "<null>", "-1" },
        new[] { "AllTypes.DateTimeOffsetCol", "TId", "8", "18" },
        new[] { "AllTypes.DateTimeOffsetCol", "S", "<null>", "-1" },
        new[] { "AllTypes.DecimalCol", "TId", "9", "10" },
        new[] { "AllTypes.ImageCol", "TId", "12", "31" },
        new[] { "AllTypes.ImageCol", "S", "2147483647", "-1" },
        new[] { "AllTypes.IntNull", "TId", "13", "1" },
        new[] { "AllTypes.MoneyCol", "TId", "14", "10" },
        new[] { "AllTypes.NCharCol", "TId", "15", "18" },
        new[] { "AllTypes.NCharCol", "S", "10", "-1" },
        new[] { "AllTypes.NTextCol", "TId", "16", "18" },
        new[] { "AllTypes.NTextCol", "S", "1073741823", "-1" },
        new[] { "AllTypes.NumericCol", "TId", "17", "10" },
        new[] { "AllTypes.NVarCharCol", "S", "50", "-1" },
        new[] { "AllTypes.SmallDateTimeCol", "TId", "21", "18" },
        new[] { "AllTypes.SmallDateTimeCol", "S", "<null>", "-1" },
        new[] { "AllTypes.SmallIntCol", "TId", "22", "1" },
        new[] { "AllTypes.SmallMoneyCol", "TId", "23", "10" },
        new[] { "AllTypes.TimeCol", "TId", "27", "18" },
        new[] { "AllTypes.TimeCol", "S", "<null>", "-1" },
        new[] { "AllTypes.TinyIntCol", "TId", "29", "1" },
        new[] { "AllTypes.GuidCol", "TId", "30", "18" },
        new[] { "AllTypes.GuidCol", "S", "<null>", "-1" },
        new[] { "AllTypes.VarBinaryCol", "S", "50", "-1" },
        new[] { "AllTypes.VarCharCol", "TId", "32", "18" },
        new[] { "AllTypes.VarCharCol", "S", "50", "-1" },
        new[] { "AllTypes.VarCharMaxCol", "TId", "32", "18" },
        new[] { "AllTypes.ComputedCol", "TId", "9", "10" },
        new[] { "AllTypes.PersistedComputedCol", "S", "20", "-1" },
        new[] { "AuditLog.LoggedAt", "TId", "7", "18" },
        new[] { "AuditLog.LoggedAt", "S", "<null>", "-1" },
        new[] { "AuditLog.Message", "S", "400", "-1" },
        new[] { "Categories.Id", "TId", "13", "1" },
        new[] { "Categories.Name", "S", "50", "-1" },
        new[] { "Employee.ManagerId", "TId", "13", "1" },
        new[] { "Employee.Name", "S", "100", "-1" },
        new[] { "LongDefault.Id", "TId", "13", "1" },
        new[] { "Order Line.2ndValue", "TId", "13", "1" },
        new[] { "Order Line.Unit_Price", "TId", "14", "10" },
        new[] { "Order Line.Item_No", "S", "20", "-1" },
        new[] { "Order Line.Size_cm", "TId", "9", "10" },
        new[] { "Order Line._Underscore", "TId", "13", "1" },
        new[] { "Order Line.Weight_Kg", "TId", "9", "10" },
        new[] { "Passport.PersonId", "TId", "13", "1" },
        new[] { "Passport.Number", "TId", "32", "18" },
        new[] { "Passport.Number", "S", "20", "-1" },
        new[] { "Person.Name", "S", "100", "-1" },
        new[] { "PersonDetail.PersonId", "TId", "13", "1" },
        new[] { "Region.CountryCode", "TId", "4", "18" },
        new[] { "Region.CountryCode", "S", "2", "-1" },
        new[] { "Region.RegionCode", "TId", "32", "18" },
        new[] { "Region.RegionCode", "S", "10", "-1" },
        new[] { "Region.Name", "S", "100", "-1" },
        new[] { "Shipment.FromWarehouseId", "TId", "13", "1" },
        new[] { "Shipment.ToWarehouseId", "TId", "13", "1" },
        new[] { "Shipment.ShippedOn", "TId", "7", "18" },
        new[] { "Shipment.ShippedOn", "S", "<null>", "-1" },
        new[] { "Status.Id", "TId", "13", "1" },
        new[] { "Status.Status", "S", "20", "-1" },
        new[] { "Store.CountryCode", "TId", "4", "18" },
        new[] { "Store.CountryCode", "S", "2", "-1" },
        new[] { "Store.RegionCode", "TId", "32", "18" },
        new[] { "Store.RegionCode", "S", "10", "-1" },
        new[] { "Store.Name", "S", "100", "-1" },
        new[] { "Warehouse.Name", "S", "100", "-1" },
        new[] { "view EmployeeDirectory.Name", "S", "100", "-1" },
        new[] { "view EmployeeDirectory.ManagerName", "S", "100", "-1" },
        new[] { "view StoreRegions.Name", "S", "100", "-1" },
        new[] { "view StoreRegions.RegionName", "S", "100", "-1" },
        new[] { "view StoreRegions.CountryCode", "TId", "4", "18" },
        new[] { "view StoreRegions.CountryCode", "S", "2", "-1" },
    };

    private sealed class CollectingLog : IProgressLog
    {
        public List<string> Errors { get; } = new List<string>();

        public void Info(string message)
        {
        }

        public void Error(string message, string userMessage)
        {
            Errors.Add(message);
        }
    }

    [Fact]
    public void TheSqliteModelEqualsTheSqlServerModelExceptTheListedDifferences()
    {
        using(var folder = new TestFolder())
        {
            var sqlServer = ModelUtils.Load(GetCoverageFile()).Models[0];
            var sqlite = BuildModel(folder, "Coverage.sqlite.sql");

            var differences = CompareModels(sqlServer, sqlite);

            AssertOnlyAllowed(differences, _allowedDifferences);
        }
    }

    [Fact]
    public void TheStrictModelHasTheSameStructure()
    {
        using(var folder = new TestFolder())
        {
            var ordinary = BuildModel(folder, "Coverage.sqlite.sql");
            var strict = BuildModel(folder, "Coverage.strict.sql");

            var differences = CompareModels(ordinary, strict);

            AssertOnlyAllowed(differences, _allowedStrictDifferences);
        }
    }

    [Fact]
    public void TheGeneratorWritesTheSameFilesForBothModels()
    {
        using(var folder = new TestFolder())
        {
            var sqlite = BuildModel(folder, "Coverage.sqlite.sql");

            //one container for both runs, so the settings that decide the paths are the same: only the model is different
            var sqlServerContainer = ModelUtils.Load(GetCoverageFile());
            RemoveCategoriesTheReaderHasNot(sqlServerContainer.Models[0]);
            var sqliteContainer = ModelUtils.Load(GetCoverageFile());
            sqliteContainer.Models.Clear();
            sqlite.Name = _modelName;

            //generated as a SQL Server model, so this compares what the model gives the generator, not the SQL engine
            //(SqliteRuntimeTests runs the SQLite one)
            sqlite.ConInfo.Kind = DatabaseKind.SqlServer;
            sqliteContainer.Models.Add(sqlite);

            var sqlServerOutput = folder.Combine("sqlserver-output");
            var sqliteOutput = folder.Combine("sqlite-output");
            var sqlServerLog = new CollectingLog();
            var sqliteLog = new CollectingLog();
            var sqlServerResult = GenerationRunner.Run(sqlServerContainer, new FolderProjectHost(sqlServerOutput), sqlServerLog);
            var sqliteResult = GenerationRunner.Run(sqliteContainer, new FolderProjectHost(sqliteOutput), sqliteLog);

            Assert.Empty(sqlServerLog.Errors);
            Assert.Empty(sqliteLog.Errors);
            Assert.NotEmpty(sqlServerResult.Files);
            Assert.NotEmpty(sqliteResult.Files);

            var sqlServerFiles = GetRelativeFiles(sqlServerOutput, null, null);
            var sqliteFiles = GetRelativeFiles(sqliteOutput, "Main", "Coverage");
            Assert.NotEmpty(sqlServerFiles);
            Assert.Equal(sqlServerFiles, sqliteFiles);
            Assert.Equal(sqlServerResult.Files.Count, sqliteResult.Files.Count);

            //the contents too: only the files of the entities with an allowed difference may differ (the schema name aside)
            var differing = FindDifferingFiles(sqlServerOutput, sqliteOutput, sqlServerFiles, sqliteFiles);
            Assert.True(AreSameLists(_filesExpectedToDiffer, differing), "Generated files that differ: " + string.Join(", ", differing));
        }
    }

    //the generated files whose contents differ, by their SQL Server path, with the schema name read the same on both sides
    private static List<string> FindDifferingFiles(string sqlServerOutput, string sqliteOutput, List<string> sqlServerFiles, List<string> sqliteFiles)
    {
        var sqliteByPath = CreateSqliteFilesByPath(sqliteOutput, sqliteFiles);
        var result = new List<string>();
        foreach(var relative in sqlServerFiles)
        {
            var expected = _schemaNameRegex.Replace(File.ReadAllText(Path.Combine(sqlServerOutput, relative)), "{schema}");
            var actual = _schemaNameRegex.Replace(File.ReadAllText(sqliteByPath[relative]), "{schema}");
            if(!string.Equals(expected, actual, StringComparison.Ordinal))
                result.Add(relative.Replace(Path.DirectorySeparatorChar, '/'));
        }

        result.Sort(StringComparer.Ordinal);
        return result;
    }

    //the SQLite files by their path with the schema folder named as the SQL Server one
    private static Dictionary<string, string> CreateSqliteFilesByPath(string sqliteOutput, List<string> sqliteFiles)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach(var file in Directory.GetFiles(sqliteOutput, "*", SearchOption.AllDirectories))
        {
            var parts = Path.GetRelativePath(sqliteOutput, file).Split(Path.DirectorySeparatorChar);
            for(var i = 0; i < parts.Length; i++)
            {
                if(string.Equals(parts[i], "Main", StringComparison.Ordinal))
                    parts[i] = "Coverage";
            }

            result.Add(string.Join(Path.DirectorySeparatorChar, parts), file);
        }

        return result;
    }

    private static string GetCoverageFile()
    {
        return Path.Combine(AppContext.BaseDirectory, "Fixtures", "Coverage.edmj");
    }

    /// <summary>
    /// Builds the model of a fixture database the way the app does, saves it and loads it back, so the model that is
    /// compared is the one a model file holds.
    /// </summary>
    private static Model BuildModel(TestFolder folder, string fixtureFileName)
    {
        var path = SqliteTestDatabase.CreateFromFixture(folder, fixtureFileName);
        var categories = SqliteModelBuilder.ReadDatabaseObjects(path);
        Assert.Empty(categories.NotSupported);

        SelectAll(categories);
        var conInfo = SqliteModelBuilder.CreateConnectionInfo(path);
        var model = SqliteModelBuilder.Populate(_modelName, conInfo, Defaults.ModelLayers(), categories, NullProgressLog.Instance, new List<string>());

        var container = ModelBuilder.CreateContainer("SFTest", "DataAccess", 4, true);
        container.Models.Add(model);
        var file = folder.Combine(Path.ChangeExtension(fixtureFileName, ".edmj"));
        ModelUtils.Save(container, file);
        return ModelUtils.Load(file).Models[0];
    }

    private static void SelectAll(DBObjectCategoryCollection categories)
    {
        foreach(var category in categories)
        {
            foreach(var schema in category.Schemas)
            {
                foreach(var o in schema.Objects)
                    o.IsSelected = true;
            }
        }
    }

    //SQLite has no procedures, functions or sequences, so the SQL Server model goes without them
    private static void RemoveCategoriesTheReaderHasNot(Model model)
    {
        model.Categories.GetByName(CategoryNames.Procs).Schemas.Clear();
        model.Categories.GetByName(CategoryNames.Funcs).Schemas.Clear();
        model.Categories.GetByName(CategoryNames.Seqs).Schemas.Clear();
    }

    //the schema is a folder in the output: the SQLite one is main and the SQL Server one is Coverage, and that is the only difference allowed in the paths
    private static List<string> GetRelativeFiles(string folder, string schemaFolder, string renamedTo)
    {
        var result = new List<string>();
        foreach(var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
        {
            var parts = Path.GetRelativePath(folder, file).Split(Path.DirectorySeparatorChar);
            for(var i = 0; i < parts.Length; i++)
            {
                if(string.Equals(parts[i], schemaFolder, StringComparison.Ordinal))
                    parts[i] = renamedTo;
            }

            result.Add(string.Join(Path.DirectorySeparatorChar, parts));
        }

        result.Sort(StringComparer.Ordinal);
        return result;
    }

    /// <summary>
    /// Every difference found must be in the table, and every entry of the table must have been found: a new
    /// difference fails, and so does an allowed one that no longer appears.
    /// </summary>
    private static void AssertOnlyAllowed(List<string> differences, string[][] allowed)
    {
        var expected = new List<string>();
        foreach(var entry in allowed)
            expected.Add(FormatDifference(entry[0], entry[1], entry[2], entry[3]));

        var unexpected = new List<string>();
        var remaining = new List<string>(expected);
        foreach(var difference in differences)
        {
            if(!remaining.Remove(difference))
                unexpected.Add(difference);
        }

        var message = "Not allowed (" + unexpected.Count + "):" + Environment.NewLine + string.Join(Environment.NewLine, unexpected)
            + Environment.NewLine + "Allowed but not found (" + remaining.Count + "):" + Environment.NewLine + string.Join(Environment.NewLine, remaining);
        Assert.True(unexpected.Count == 0 && remaining.Count == 0, message);
    }
}
