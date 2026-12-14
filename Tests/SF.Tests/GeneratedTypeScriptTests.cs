#region Usings
using SF.Engine;
using SF.Engine.Sync;
using SF.Models;
using SF.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;
#endregion

namespace SF.Tests;

/// <summary>
/// Generate TypeScript: a folder beside the projects with a TypeScript interface for each table and view, a mirror of
/// the Entities project, with converters from and to Optimize JSON's short names when that is on.
/// </summary>
public sealed class GeneratedTypeScriptTests
{
    private const string _marker = "/*SFF*/";

    [Fact]
    public void OffByDefaultThereIsNoTypeScript()
    {
        var container = Fixtures.LoadCoverage();
        Assert.Equal(YesOrNo.No, container.CommonSettings.GenerateTypeScript);

        using(var folder = new TestFolder())
        {
            var output = folder.Combine("gen");
            var result = GenerationRunner.Run(container, new FolderProjectHost(output), NullProgressLog.Instance);

            Assert.Empty(Directory.GetFiles(output, "*.ts", SearchOption.AllDirectories));
            Assert.False(Directory.Exists(Path.Combine(output, "SFTest.TypeScript")));
            Assert.False(result.Projects.ContainsKey("SFTEST.TYPESCRIPT"));
        }

        //and the model file does not get the setting
        Assert.DoesNotContain("TypeScript", ModelUtils.ToJson(container.Models[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void EachTableAndViewGetsAFileAndStoredProceduresDoNot()
    {
        var container = Fixtures.LoadCoverage();
        container.CommonSettings.GenerateTypeScript = YesOrNo.Yes;

        using(var folder = new TestFolder())
        {
            var output = folder.Combine("gen");
            GenerationRunner.Run(container, new FolderProjectHost(output), NullProgressLog.Instance);

            var expected = new List<string>();
            var model = container.Models[0];
            AddNames(expected, model.Categories.GetByName(CategoryNames.Entities), false);
            AddNames(expected, model.Categories.GetByName(CategoryNames.Views), true);
            expected.Sort(StringComparer.Ordinal);

            var schemaFolder = Path.Combine(output, "SFTest.TypeScript", model.Name, "Coverage");
            var files = new List<string>();
            foreach(var file in Directory.GetFiles(output, "*.ts", SearchOption.AllDirectories))
            {
                Assert.Equal(schemaFolder, Path.GetDirectoryName(file));
                Assert.StartsWith(_marker + "\r\n", File.ReadAllText(file), StringComparison.Ordinal);
                files.Add(Path.GetFileName(file));
            }

            files.Sort(StringComparer.Ordinal);
            Assert.Equal(expected, files);
        }
    }

    //the interface has the C# property names in the C# order, and each column the type its JSON value has
    [Fact]
    public void TheInterfaceMirrorsTheEntity()
    {
        var container = Fixtures.LoadCoverage();
        container.CommonSettings.GenerateTypeScript = YesOrNo.Yes;

        using(var folder = new TestFolder())
        {
            var output = folder.Combine("gen");
            GenerationRunner.Run(container, new FolderProjectHost(output), NullProgressLog.Instance);
            var allTypes = ReadTypeScript(output, container, "AllType.ts");

            var at = 0;
            foreach(var name in new[] { "Id", "BigIntCol", "BigIntNull", "BinaryCol", "BitCol", "DateTimeOffsetCol", "DecimalCol", "GuidCol", "XmlCol", "RowVersionCol" })
            {
                var next = allTypes.IndexOf("    " + name + ": ", at, StringComparison.Ordinal);
                Assert.True(next > at, name);
                at = next;
            }

            Assert.Contains("    Id: number;", allTypes, StringComparison.Ordinal);
            Assert.Contains("    BigIntNull: number | null;", allTypes, StringComparison.Ordinal);
            Assert.Contains("    BitCol: boolean;", allTypes, StringComparison.Ordinal);
            Assert.Contains("    DecimalCol: number;", allTypes, StringComparison.Ordinal);
            Assert.Contains("    DateTimeCol: string;", allTypes, StringComparison.Ordinal);
            Assert.Contains("    GuidCol: string;", allTypes, StringComparison.Ordinal);
            Assert.Contains("    RowVersionCol: string;", allTypes, StringComparison.Ordinal);
            Assert.Contains("    XmlCol: string | null;", allTypes, StringComparison.Ordinal);
            Assert.Contains("    GeographyCol: unknown;", allTypes, StringComparison.Ordinal);
            Assert.DoesNotContain("Json", allTypes, StringComparison.Ordinal);

            //a navigation property to its own table needs no import; navigation properties are optional
            var employee = ReadTypeScript(output, container, "Employee.ts");
            Assert.DoesNotContain("import", employee, StringComparison.Ordinal);
            Assert.Contains("    Employee1?: Employee | null;", employee, StringComparison.Ordinal);
        }
    }

    //Optimize JSON: the readable interface stays, the JSON's own interface has the short names, converters go between them
    [Fact]
    public void OptimizeJsonAddsTheJsonInterfaceAndConverters()
    {
        var container = Fixtures.LoadCoverage();
        container.CommonSettings.GenerateTypeScript = YesOrNo.Yes;
        container.CommonSettings.OptimizeJson = YesOrNo.Yes;

        using(var folder = new TestFolder())
        {
            var output = folder.Combine("gen");
            GenerationRunner.Run(container, new FolderProjectHost(output), NullProgressLog.Instance);
            var region = ReadTypeScript(output, container, "Region.ts");
            var entity = FindEntity(container, "Region");

            Assert.Contains("export interface Region {", region, StringComparison.Ordinal);
            Assert.Contains("export interface RegionJson {", region, StringComparison.Ordinal);
            Assert.Contains("export function regionFromJson(json: RegionJson): Region {", region, StringComparison.Ordinal);
            Assert.Contains("export function regionToJson(value: Region): RegionJson {", region, StringComparison.Ordinal);
            foreach(var p in entity.Ps)
            {
                Assert.Contains("    " + p.N + ": ", region, StringComparison.Ordinal);
                Assert.Contains("    " + p.JN + ": ", region, StringComparison.Ordinal);
                Assert.Contains("        " + p.N + ": json." + p.JN + ",", region, StringComparison.Ordinal);
                Assert.Contains("        " + p.JN + ": value." + p.N + ",", region, StringComparison.Ordinal);
            }

            //a related entity's converters are imported and used for its navigation property
            foreach(var np in entity.NPs)
            {
                Assert.Contains("        " + np.N + ": json." + np.JN + " == null ? null : ", region, StringComparison.Ordinal);
                Assert.Contains("    " + np.JN + "?: ", region, StringComparison.Ordinal);
            }

            Assert.Contains("FromJson, ", region, StringComparison.Ordinal);
            Assert.Contains("ToJson } from './", region, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WithoutTheRootNamespaceInProjectNamesTheFolderIsTypeScript()
    {
        var container = Fixtures.LoadCoverage();
        container.CommonSettings.GenerateTypeScript = YesOrNo.Yes;
        container.CommonSettings.UseRootNSInProjectName = YesOrNo.No;

        using(var folder = new TestFolder())
        {
            var output = folder.Combine("gen");
            GenerationRunner.Run(container, new FolderProjectHost(output), NullProgressLog.Instance);

            Assert.True(File.Exists(Path.Combine(output, "TypeScript", container.Models[0].Name, "Coverage", "Region.ts")));
        }
    }

    //a SQLite model gets the same files: the TypeScript comes from the model, not the database
    [Fact]
    public void ASqliteModelGetsTheSameTypeScript()
    {
        var sqlServer = Fixtures.LoadCoverage();
        sqlServer.CommonSettings.GenerateTypeScript = YesOrNo.Yes;
        var sqlite = Fixtures.LoadCoverage();
        sqlite.CommonSettings.GenerateTypeScript = YesOrNo.Yes;
        foreach(var model in sqlite.Models)
            model.ConInfo.Kind = DatabaseKind.Sqlite;

        using(var folder = new TestFolder())
        {
            var first = folder.Combine("sqlserver");
            var second = folder.Combine("sqlite");
            GenerationRunner.Run(sqlServer, new FolderProjectHost(first), NullProgressLog.Instance);
            GenerationRunner.Run(sqlite, new FolderProjectHost(second), NullProgressLog.Instance);

            var files = Directory.GetFiles(first, "*.ts", SearchOption.AllDirectories);
            Assert.NotEmpty(files);
            foreach(var file in files)
                Assert.Equal(File.ReadAllText(file), File.ReadAllText(Path.Combine(second, Path.GetRelativePath(first, file))));
        }
    }

    //Sync: the folder is not a project (no project file, not in the solution); stale TypeScript files are deleted, the user's are kept
    [Fact]
    public void SyncWritesTheFolderAndDeletesOnlyStaleGeneratedFiles()
    {
        using(var folder = new TestFolder())
        {
            var solution = folder.Combine("App.slnx");
            var container = Fixtures.LoadCoverage();
            container.CommonSettings.GenerateTypeScript = YesOrNo.Yes;

            //a preview lists the files and creates no folder
            var preview = Sync(container, solution, true);
            Assert.True(preview.Success, preview.ErrorMessage);
            Assert.Contains(preview.FileChanges, IsRegionTypeScript);
            Assert.Empty(Directory.GetDirectories(folder.Path));

            var report = Sync(container, solution, false);
            Assert.True(report.Success, report.ErrorMessage);

            var tsFolder = Path.GetDirectoryName(Directory.GetFiles(folder.Path, "Region.ts", SearchOption.AllDirectories)[0]);
            var tsRoot = Path.GetDirectoryName(Path.GetDirectoryName(tsFolder));
            Assert.Equal("SFTest.TypeScript", Path.GetFileName(tsRoot));
            Assert.Empty(Directory.GetFiles(tsRoot, "*.*proj", SearchOption.AllDirectories));
            Assert.DoesNotContain("TypeScript", File.ReadAllText(solution), StringComparison.Ordinal);

            var stale = Path.Combine(tsFolder, "Gone.ts");
            File.WriteAllText(stale, _marker + "\r\nexport interface Gone {}\r\n");
            var mine = Path.Combine(tsFolder, "Mine.ts");
            File.WriteAllText(mine, "export interface Mine {}\r\n");

            report = Sync(container, solution, false);
            Assert.True(report.Success, report.ErrorMessage);
            Assert.False(File.Exists(stale));
            Assert.True(File.Exists(mine));

            //turned off, the generated files go and the user's file stays
            container.CommonSettings.GenerateTypeScript = YesOrNo.No;
            report = Sync(container, solution, false);
            Assert.True(report.Success, report.ErrorMessage);
            Assert.True(File.Exists(mine));
            Assert.False(File.Exists(Path.Combine(tsFolder, "Region.ts")));
        }
    }

    //the TypeScript folder setting: from the solution's folder, like the dependencies folder; Sync cleans only this
    //model file's models there (another model file can share the folder), and the user's files stay
    [Fact]
    public void SyncWritesTheTypeScriptInTheFolderSetFromTheSolutionsFolder()
    {
        using(var folder = new TestFolder())
        {
            var solution = folder.Combine("App.slnx");
            var container = Fixtures.LoadCoverage();
            container.CommonSettings.GenerateTypeScript = YesOrNo.Yes;
            container.CommonSettings.TypeScriptFolder = "web/src/models";

            var models = folder.Combine("web", "src", "models");
            var otherModelFile = Path.Combine(models, "OtherDb", "dbo", "Order.ts");
            Directory.CreateDirectory(Path.GetDirectoryName(otherModelFile));
            File.WriteAllText(otherModelFile, _marker + "\r\nexport interface Order {}\r\n");
            var mine = Path.Combine(models, "api.ts");
            File.WriteAllText(mine, "export const api = 1;\r\n");

            var report = Sync(container, solution, false);
            Assert.True(report.Success, report.ErrorMessage);

            var schemaFolder = Path.Combine(models, container.Models[0].Name, "Coverage");
            Assert.True(File.Exists(Path.Combine(schemaFolder, "Region.ts")));
            Assert.Empty(Directory.GetDirectories(folder.Path, "*TypeScript*", SearchOption.AllDirectories));
            Assert.True(File.Exists(otherModelFile));
            Assert.True(File.Exists(mine));

            var stale = Path.Combine(schemaFolder, "Gone.ts");
            File.WriteAllText(stale, _marker + "\r\nexport interface Gone {}\r\n");
            report = Sync(container, solution, false);
            Assert.True(report.Success, report.ErrorMessage);
            Assert.False(File.Exists(stale));
            Assert.True(File.Exists(otherModelFile));

            //turned off: this model's files go, the other model file's and the user's stay
            container.CommonSettings.GenerateTypeScript = YesOrNo.No;
            report = Sync(container, solution, false);
            Assert.True(report.Success, report.ErrorMessage);
            Assert.False(File.Exists(Path.Combine(schemaFolder, "Region.ts")));
            Assert.True(File.Exists(otherModelFile));
            Assert.True(File.Exists(mine));
        }
    }

    //generate: the folder starts at the output folder
    [Fact]
    public void GenerateWritesTheTypeScriptInTheFolderSetFromTheOutputFolder()
    {
        using(var folder = new TestFolder())
        {
            var container = Fixtures.LoadCoverage();
            container.CommonSettings.GenerateTypeScript = YesOrNo.Yes;
            container.CommonSettings.TypeScriptFolder = "web\\models";

            var output = folder.Combine("gen");
            GenerationRunner.Run(container, new FolderProjectHost(output), NullProgressLog.Instance);

            Assert.True(File.Exists(Path.Combine(output, "web", "models", container.Models[0].Name, "Coverage", "Region.ts")));
            Assert.False(Directory.Exists(Path.Combine(output, "SFTest.TypeScript")));
        }
    }

    private static bool IsRegionTypeScript(SyncFileChange change)
    {
        return change.RelativePath.EndsWith("Region.ts", StringComparison.Ordinal);
    }

    private static void AddNames(List<string> names, Category category, bool isView)
    {
        foreach(var schema in category.Schemas)
        {
            var entities = isView ? schema.Views : schema.Entities;
            foreach(var entity in entities)
                names.Add(SF.CodeGeneration.Common.GenerateTypeName(entity) + ".ts");
        }
    }

    private static string ReadTypeScript(string output, ModelContainer container, string fileName)
    {
        return File.ReadAllText(Path.Combine(output, "SFTest.TypeScript", container.Models[0].Name, "Coverage", fileName));
    }

    private static Entity FindEntity(ModelContainer container, string tableName)
    {
        foreach(var schema in container.Models[0].Categories.GetByName(CategoryNames.Entities).Schemas)
        {
            foreach(var entity in schema.Entities)
            {
                if(entity.SN == tableName)
                    return entity;
            }
        }

        throw new InvalidOperationException(tableName + " is not in the model");
    }

    private static SyncReport Sync(ModelContainer container, string solution, bool preview)
    {
        return SolutionSync.Run(new SyncRequest { ModelContainer = container, SolutionPath = solution, Preview = preview }, NullProgressLog.Instance);
    }
}
