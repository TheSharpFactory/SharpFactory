#region Usings
using SF.Engine;
using SF.Engine.Sync;
using SF.Models;
using SF.Utils;
using System.IO;
using Xunit;
#endregion

namespace SF.Tests;

public sealed class SqliteProjectFileTests
{
    private const string _sqliteLine = "<PackageReference Include=\"Microsoft.Data.Sqlite\" Version=\"11.0.1\" />";
    private const string _sqlClientLine = "<PackageReference Include=\"Microsoft.Data.SqlClient\" Version=\"7.1.2\" />";

    [Theory]
    [InlineData(TargetFrameworks.NET10)]
    [InlineData(TargetFrameworks.NET11)]
    public void SqliteTemplateWritesTheSqlitePackageAndNotSqlClient(TargetFrameworks targetFramework)
    {
        var text = ProjectFileTemplate.Compose(targetFramework, true, DatabaseKind.Sqlite);

        Assert.Contains("  <ItemGroup>\r\n    " + _sqliteLine + "\r\n  </ItemGroup>\r\n", text);
        Assert.DoesNotContain("SqlClient", text);
        Assert.Contains("<TargetFramework>" + ProjectFileTemplate.GetMoniker(targetFramework) + "</TargetFramework>", text);
    }

    [Theory]
    [InlineData(TargetFrameworks.NET10)]
    [InlineData(TargetFrameworks.NET11)]
    public void SqliteTemplateWithoutTheDataClientHasNoPackage(TargetFrameworks targetFramework)
    {
        var text = ProjectFileTemplate.Compose(targetFramework, false, DatabaseKind.Sqlite);

        Assert.DoesNotContain("PackageReference", text);
        Assert.Equal(ProjectFileTemplate.Compose(targetFramework, false), text);
    }

    [Theory]
    [InlineData(TargetFrameworks.NET10, "net10.0")]
    [InlineData(TargetFrameworks.NET11, "net11.0")]
    public void SqlServerTemplateTextIsUnchanged(TargetFrameworks targetFramework, string moniker)
    {
        var expected = "<Project Sdk=\"Microsoft.NET.Sdk\">\r\n"
            + "\r\n"
            + "  <PropertyGroup>\r\n"
            + "    <TargetFramework>" + moniker + "</TargetFramework>\r\n"
            + "    <EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild>\r\n"
            + "  </PropertyGroup>\r\n"
            + "\r\n"
            + "  <ItemGroup>\r\n"
            + "    " + _sqlClientLine + "\r\n"
            + "  </ItemGroup>\r\n"
            + "\r\n"
            + "</Project>\r\n";

        Assert.Equal(expected, ProjectFileTemplate.Compose(targetFramework, true));
        Assert.Equal(expected, ProjectFileTemplate.Compose(targetFramework, true, DatabaseKind.SqlServer));
    }

    [Fact]
    public void SyncGivesOnlyTheRepositoryProjectTheSqlitePackage()
    {
        using(var folder = new TestFolder())
        {
            var container = Fixtures.LoadCoverage();
            foreach(var model in container.Models)
                model.ConInfo.Kind = DatabaseKind.Sqlite;

            //a SQLite database has no geography or geometry columns (the Coverage model's would add their package)
            var allTypes = container.Models[0].Categories.GetByName(CategoryNames.Entities).Schemas.GetByName("Coverage").Entities.GetByName("AllType");
            allTypes.Ps.Remove(allTypes.Ps.GetByName("GeographyCol"));
            allTypes.Ps.Remove(allTypes.Ps.GetByName("GeometryCol"));

            var report = SolutionSync.Run(new SyncRequest { ModelContainer = container, SolutionPath = folder.Combine("App.slnx"), Preview = false }, NullProgressLog.Instance);

            Assert.True(report.Success, report.ErrorMessage);
            Assert.Equal(5, report.ProjectsCreated.Count);
            foreach(var project in report.ProjectsCreated)
            {
                var text = File.ReadAllText(folder.Combine("DataAccess", project, project + ".csproj"));
                if(project == "SFTest.Repository")
                {
                    Assert.Contains(_sqliteLine, text);
                    Assert.DoesNotContain("SqlClient", text);
                }
                else
                {
                    Assert.DoesNotContain("PackageReference", text);
                }
            }
        }
    }
}
