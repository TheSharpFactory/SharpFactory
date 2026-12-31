#region Usings
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using SF.Engine;
using SF.Engine.Sync;
using SF.Models;
using SF.Tests;
using SF.Utils;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The generated code for a SQLite model runs on SQLite. The Coverage model is read from a SQLite file, generated and
/// compiled with Microsoft.Data.Sqlite as the only package (no SQL Server package), and a runner program (Fixtures/SqliteRunner)
/// uses it against that file: inserts, reads, updates, deletes, filters, paging and navigation properties.
/// </summary>
public sealed class SqliteRuntimeTests
{
    private const string _modelName = "TestDb";
    private const string _fixtureFileName = "Coverage.sqlite.sql";
    private const string _sqliteVersion = "11.0.1";

    //every Pass the runner prints; the date checks run once per column
    private static readonly string[] _passNames = new string[]
    {
        "a query before the connection string is registered",
        "insert with a composite key, Region",
        "insert with identity, the Id comes back, Store",
        "insert with identity, the next Id is higher",
        "insert into a trigger table, Employee",
        "insert into a trigger table, the AuditLog row exists",
        "insert async, Region",
        "insert a list, Region and Store",
        "insert a list, every entity gets its own Id",
        "insert a list async, Region",
        "insert a list, a failing row leaves none of the list",
        "insert Warehouse and Shipment with identity",
        "select by primary key, Region",
        "select by unique key, Region",
        "select by primary key and unique key async, Region",
        "update, Region",
        "update with Set, async, Region",
        "update, Store",
        "update, Employee",
        "delete by primary key, Store",
        "delete by entity, Region",
        "delete by primary key async, Employee",
        "delete by query, Region",
        "AllTypes, every column round-trips",
        "AllTypes, Equals on every type",
        "AllTypes, computed columns",
        "AllTypes, read back async",
        "AllTypes, nullable columns come back null",
        "AllTypes, update with Set",
        "filter equal",
        "filter in",
        "filter null",
        "like starts with, mixed case",
        "like ends with, mixed case",
        "like contains, mixed case",
        "filter async",
        "date parts, date column",
        "date Equals, date column",
        "date comparisons, date column",
        "date ranges, date column",
        "date parts, datetime2 column",
        "date Equals, datetime2 column",
        "date comparisons, datetime2 column",
        "date ranges, datetime2 column",
        "order by",
        "order by a string, descending",
        "Top",
        "page with the total",
        "page with the total, the total",
        "page with the total, async",
        "page with the total, async, the total",
        "last page",
        "page without the total",
        "page with a to-many navigation property",
        "page with a to-many navigation property, its rows",
        "page with a to-many navigation property, the total",
        "page with a to-one navigation property",
        "page with a to-one navigation property, the total",
        "page with a to-one navigation property, async",
        "Top with two levels of navigation properties",
        "page with two levels of navigation properties",
        "page with two levels of navigation properties, every store's region",
        "navigation property Store to Region",
        "navigation property Region to Stores",
        "navigation properties Shipment to Warehouse and Warehouse1",
        "navigation properties Warehouse to Shipments and Shipments1",
        "four levels of navigation properties with Then",
        "four levels of navigation properties with Then and a filter",
        "Append after Then",
        "the same navigation property appended twice, two paths below it",
        "navigation property Employee manager (self reference)",
        "view StoreRegions",
        "view StoreRegions, Top async",
        "view EmployeeDirectory",
        "writers at the same time, sync and async",
    };

    /// <summary>
    /// The generated code compiles with only Microsoft.Data.Sqlite and with warnings as errors.
    /// </summary>
    [Fact]
    public void TheGeneratedSqliteCodeBuildsWithoutWarnings()
    {
        using(var folder = new TestFolder())
        {
            GenerateSqliteCoverage(folder);
            File.WriteAllText(folder.Combine("SqliteGenerated.csproj"), ComposeProject(false));

            var arguments = new List<string> { "build", "-c", "Release" };
            var output = RunDotnet(folder.Path, arguments, null, null, out var exitCode);

            Assert.True(exitCode == 0, output);
        }
    }

    /// <summary>
    /// Runs the generated code against the SQLite file with the runner program and checks every case it prints.
    /// </summary>
    [Fact]
    public void TheGeneratedCodeRunsOnSqlite()
    {
        using(var folder = new TestFolder())
        {
            var path = GenerateSqliteCoverage(folder);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "SqliteRunner", "Program.cs.txt"), folder.Combine("Program.cs"));
            File.WriteAllText(folder.Combine("SqliteRunner.csproj"), ComposeProject(true));

            var arguments = new List<string> { "run", "-c", "Release" };
            var output = RunDotnet(folder.Path, arguments, "SF_SQLITE_CONNECTION", "Data Source=" + path + ";Mode=ReadWrite", out var exitCode);

            Assert.True(exitCode == 0, output);
            Assert.Contains("ALL PASSED", output, StringComparison.Ordinal);
            Assert.DoesNotContain("FAIL", output, StringComparison.Ordinal);
            //the whole line: some names begin other names ("Top", "Top with two levels ...")
            foreach(var name in _passNames)
                Assert.Contains("PASS " + name + Environment.NewLine, output, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Builds the SQLite file and its model (the type stays SQLite, so the SQLite runtime is generated) and generates
    /// into the folder's gen folder. Returns the path of the SQLite file.
    /// </summary>
    private static string GenerateSqliteCoverage(TestFolder folder)
    {
        var path = SqliteTestDatabase.CreateFromFixture(folder, _fixtureFileName);
        var categories = SqliteModelBuilder.ReadDatabaseObjects(path);
        Assert.Empty(categories.NotSupported);

        SelectAll(categories);
        var conInfo = SqliteModelBuilder.CreateConnectionInfo(path);
        var model = SqliteModelBuilder.Populate(_modelName, conInfo, Defaults.ModelLayers(), categories, NullProgressLog.Instance, new List<string>());

        var container = ModelBuilder.CreateContainer("SFTest", "DataAccess", 4, true);
        container.Models.Add(model);
        var modelFile = folder.Combine("Coverage.sqlite.edmj");
        ModelUtils.Save(container, modelFile);

        GenerationRunner.Run(ModelUtils.Load(modelFile), new FolderProjectHost(folder.Combine("gen")), NullProgressLog.Instance);
        return path;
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

    /// <summary>
    /// A project with the generated code and Microsoft.Data.Sqlite only; the runner program is added for the run.
    /// </summary>
    private static string ComposeProject(bool withRunner)
    {
        var project = new StringBuilder();
        project.AppendLine("<Project Sdk=\"Microsoft.NET.Sdk\">");
        project.AppendLine("  <PropertyGroup>");
        project.AppendLine(withRunner ? "    <OutputType>Exe</OutputType>" : "    <OutputType>Library</OutputType>");
        project.AppendLine("    <TargetFramework>net10.0</TargetFramework>");
        project.AppendLine("    <ImplicitUsings>disable</ImplicitUsings>");
        project.AppendLine("    <Nullable>disable</Nullable>");
        project.AppendLine("    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>");
        if(withRunner)
            project.AppendLine("    <RunAnalyzers>false</RunAnalyzers>");
        else
            project.AppendLine("    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>");

        //the build is about the generated code's warnings: a package advisory published later must not fail it
        project.AppendLine("    <NuGetAudit>false</NuGetAudit>");

        project.AppendLine("  </PropertyGroup>");
        project.AppendLine("  <ItemGroup>");
        project.AppendLine("    <Compile Include=\"gen\\**\\*.cs\" />");
        if(withRunner)
            project.AppendLine("    <Compile Include=\"Program.cs\" />");

        project.AppendLine("  </ItemGroup>");
        project.AppendLine("  <ItemGroup>");
        project.AppendLine("    <PackageReference Include=\"Microsoft.Data.Sqlite\" Version=\"" + _sqliteVersion + "\" />");
        project.AppendLine("  </ItemGroup>");
        project.AppendLine("</Project>");
        return project.ToString();
    }

    /// <summary>
    /// dotnet with the arguments in the folder, with one extra environment variable when a name is given; returns
    /// everything it printed.
    /// </summary>
    private static string RunDotnet(string folder, List<string> arguments, string variableName, string variableValue, out int exitCode)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach(var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        //the test host's MSBuild settings would point the inner build at the test run's
        var inherited = new List<string>();
        foreach(var key in startInfo.Environment.Keys)
        {
            if(key.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase))
                inherited.Add(key);
        }

        foreach(var key in inherited)
            startInfo.Environment.Remove(key);

        if(variableName != null)
            startInfo.Environment[variableName] = variableValue;

        using(var process = Process.Start(startInfo))
        {
            //both streams are read in the background, so the time limit applies while the program runs
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if(!process.WaitForExit(TimeSpan.FromMinutes(5)))
            {
                process.Kill(true);
                process.WaitForExit();
                exitCode = -1;
                return output.Result + errors.Result + Environment.NewLine + "(stopped after 5 minutes)";
            }

            process.WaitForExit();
            exitCode = process.ExitCode;
            return output.Result + errors.Result;
        }
    }
}
