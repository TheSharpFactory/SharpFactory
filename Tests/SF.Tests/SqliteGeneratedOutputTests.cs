#region Usings
using SF.Engine;
using SF.Models;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;
#endregion

namespace SF.Tests;

/// <summary>
/// A SQLite model file generates the SQLite engine and the Microsoft.Data.Sqlite usings, never SqlClient.
/// </summary>
public sealed class SqliteGeneratedOutputTests
{
    private static readonly string[] _engineFiles = new[]
    {
        "Database.cs",
        "DatabaseDelete.cs",
        "DatabaseFunction.cs",
        "DatabaseInsert.cs",
        "DatabaseSelect.cs",
        "DatabaseSelectWhere.cs",
        "DatabaseSequence.cs",
        "DatabaseStoredProc.cs",
        "DatabaseUpdate.cs"
    };

    [Fact]
    public void SqliteModelFileGeneratesTheSqliteEngineAndNoSqlClient()
    {
        using(var folder = new TestFolder())
        {
            var container = LoadSqliteCoverage();
            var output = folder.Combine("gen");
            GenerationRunner.Run(container, new FolderProjectHost(output), NullProgressLog.Instance);

            var engine = new List<string>();
            foreach(var file in Directory.GetFiles(Path.Combine(output, "SFTest.Repository", "SQLEngine")))
                engine.Add(Path.GetFileName(file));
            engine.Sort(StringComparer.Ordinal);
            Assert.Equal(_engineFiles, engine.ToArray());

            foreach(var file in Directory.GetFiles(output, "*.cs", SearchOption.AllDirectories))
            {
                var text = File.ReadAllText(file);
                Assert.DoesNotContain("using System.Data.SqlClient;", text);
                Assert.DoesNotContain("using Microsoft.Data.SqlClient;", text);
            }

            var repositoryBase = File.ReadAllText(Path.Combine(output, "SFTest.Repository", "BaseClasses", "RepositoryBase.cs"));
            Assert.Contains("using Microsoft.Data.Sqlite;", repositoryBase);
            Assert.Contains("using SqlConnection = Microsoft.Data.Sqlite.SqliteConnection;", repositoryBase);
            Assert.Contains("using SqlParameter = Microsoft.Data.Sqlite.SqliteParameter;", repositoryBase);
            Assert.DoesNotContain("MaterializeXmlProperty", repositoryBase);
            Assert.DoesNotContain("GetSqlXml", repositoryBase);
        }
    }

    [Fact]
    public void SqlServerModelFileGeneratesNoSqliteText()
    {
        using(var folder = new TestFolder())
        {
            var output = folder.Combine("gen");
            GenerationRunner.Run(Fixtures.LoadCoverage(), new FolderProjectHost(output), NullProgressLog.Instance);

            Assert.False(File.Exists(Path.Combine(output, "SFTest.Repository", "SQLEngine", "DatabaseSelectWhere.cs")));
            foreach(var file in Directory.GetFiles(output, "*.cs", SearchOption.AllDirectories))
                Assert.DoesNotContain("Sqlite", File.ReadAllText(file));
        }
    }

    //the test model as a SQLite file gives it: SQLite has no stored procedures, functions or sequences
    private static ModelContainer LoadSqliteCoverage()
    {
        var container = Fixtures.LoadCoverage();
        foreach(var model in container.Models)
        {
            model.ConInfo.Kind = DatabaseKind.Sqlite;
            model.Categories.GetByName(CategoryNames.Procs).Schemas.Clear();
            model.Categories.GetByName(CategoryNames.Funcs).Schemas.Clear();
            model.Categories.GetByName(CategoryNames.Seqs).Schemas.Clear();
        }

        return container;
    }
}
