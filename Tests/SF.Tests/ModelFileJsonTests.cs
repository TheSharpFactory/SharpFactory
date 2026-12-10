#region Usings
using SF.Engine;
using SF.Engine.Settings;
using SF.Models;
using SF.Utils;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using Xunit;
#endregion

namespace SF.Tests;

/// <summary>
/// The model file (.edmj) and the settings file on System.Text.Json with source generation: every model class is in
/// the context, the old model files load and save as before, the saved file is one line, the broken files are
/// reported as before and the settings of the previous version load.
/// </summary>
public sealed class ModelFileJsonTests
{
    private static readonly string[] _fixtureNames = { "Coverage", "CoverageIndented", "Docs", "CoverageJsonNames", "RootNamespaceOff" };

    //the schema readers and the unused types: they never go into a model file
    private static readonly string[] _skippedTypes = { "DbObject", "DbObjectCategory", "DbObjectSchema", "DbObjectCollection", "DBObjectCategoryCollection", "DbSchemaCollection", "View", "ViewCollection" };

    [Fact]
    public void EveryModelClassIsInTheContext()
    {
        var found = 0;
        var missing = new List<string>();
        var types = typeof(ModelContainer).Assembly.GetTypes();
        for(var i = 0; i < types.Length; i++)
        {
            var type = types[i];
            if(!type.IsPublic || !type.IsClass || type.IsAbstract || Array.IndexOf(_skippedTypes, type.Name) >= 0)
                continue;
            if(!IsModelType(type))
                continue;

            found++;
            if(ModelJsonContext.Default.GetTypeInfo(type) == null)
                missing.Add(type.FullName);
        }

        Assert.True(found >= 30, "The scan found only " + found + " model types.");
        Assert.True(missing.Count == 0, "Not in ModelJsonContext: " + string.Join(", ", missing));
    }

    [Fact]
    public void OldModelFilesLoadExactlyAsBefore()
    {
        using(var folder = new TestFolder())
        {
            for(var i = 0; i < _fixtureNames.Length; i++)
            {
                var name = _fixtureNames[i];
                var source = CopyFixture(folder, name + ".edmj");
                var container = ModelUtils.Load(source);
                Assert.True(container != null, name + " did not load.");

                var saved = SaveAgain(folder, container, name + ".saved.edmj");
                var expected = File.ReadAllText(FixturePath(name + ".expected.json")).TrimEnd();
                Assert.True(string.Equals(expected, saved, StringComparison.Ordinal), name + " does not save the expected text.");
            }
        }
    }

    [Fact]
    public void ASavedModelFileIsOneLineAndSavesTheSameAgain()
    {
        using(var folder = new TestFolder())
        {
            var source = CopyFixture(folder, "Coverage.edmj");
            var first = SaveAgain(folder, ModelUtils.Load(source), "first.edmj");
            var second = SaveAgain(folder, ModelUtils.Load(folder.Combine("first.edmj")), "second.edmj");

            Assert.Equal(first, second);
            Assert.DoesNotContain('\r', first);
            Assert.DoesNotContain('\n', first);
        }
    }

    [Fact]
    public void UseRootNamespaceOffIsKept()
    {
        using(var folder = new TestFolder())
        {
            var source = CopyFixture(folder, "RootNamespaceOff.edmj");
            var container = ModelUtils.Load(source);
            Assert.Equal(YesOrNo.No, container.CommonSettings.UseRootNSInProjectName);

            var saved = SaveAgain(folder, container, "saved.edmj");
            Assert.Contains("\"UseRootNSInProjectName\":0", saved, StringComparison.Ordinal);

            var reloaded = ModelUtils.Load(folder.Combine("saved.edmj"));
            Assert.Equal(YesOrNo.No, reloaded.CommonSettings.UseRootNSInProjectName);
        }
    }

    [Fact]
    public void AnEmptyOrBrokenModelFileIsReportedAsBefore()
    {
        using(var folder = new TestFolder())
        {
            var empty = folder.Combine("empty.edmj");
            File.WriteAllText(empty, "");
            var blank = folder.Combine("blank.edmj");
            File.WriteAllText(blank, "  \r\n \t ");
            var broken = folder.Combine("broken.edmj");
            File.WriteAllText(broken, "not json");

            Assert.Null(ModelUtils.Load(empty));
            Assert.Null(ModelUtils.Load(blank));

            Assert.Null(ModelFileCheck.Load(empty, out var emptyProblem));
            Assert.Equal("The file is empty or is not a model file.", emptyProblem);
            Assert.Null(ModelFileCheck.Load(blank, out var blankProblem));
            Assert.Equal("The file is empty or is not a model file.", blankProblem);

            Assert.Null(ModelFileCheck.Load(broken, out var brokenProblem));
            Assert.StartsWith("It is not a model file: ", brokenProblem, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheSettingsOfThePreviousVersionLoad()
    {
        using(var folder = new TestFolder())
        {
            var previous = Environment.GetEnvironmentVariable("SHARPFACTORY_HOME");
            Environment.SetEnvironmentVariable("SHARPFACTORY_HOME", folder.Path);
            try
            {
                Directory.CreateDirectory(folder.Combine("Config"));
                var settingsFile = folder.Combine("Config", "settings.json");
                var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Settings", "settings-1.2.3.json");
                File.Copy(fixture, settingsFile);

                AssertPreviousSettings(AppSettingsStore.Load());

                AppSettingsStore.Save(AppSettingsStore.Load());
                var saved = File.ReadAllText(settingsFile).TrimEnd();
                Assert.DoesNotContain('\n', saved);
                Assert.Contains("\"CheckForUpdates\":false", saved, StringComparison.Ordinal);

                AssertPreviousSettings(AppSettingsStore.Load());
            }
            finally
            {
                Environment.SetEnvironmentVariable("SHARPFACTORY_HOME", previous);
            }
        }
    }

    [Fact]
    public void NewSettingsWriteEveryValue()
    {
        using(var folder = new TestFolder())
        {
            var previous = Environment.GetEnvironmentVariable("SHARPFACTORY_HOME");
            Environment.SetEnvironmentVariable("SHARPFACTORY_HOME", folder.Path);
            try
            {
                AppSettingsStore.Save(new AppSettings());
                var text = File.ReadAllText(folder.Combine("Config", "settings.json"));
                Assert.Contains("\"CheckForUpdates\":true", text, StringComparison.Ordinal);
                Assert.Contains("\"LastUpdateCheck\":null", text, StringComparison.Ordinal);

                var settings = AppSettingsStore.Load();
                settings.CheckForUpdates = false;
                AppSettingsStore.Save(settings);
                Assert.False(AppSettingsStore.Load().CheckForUpdates);
            }
            finally
            {
                Environment.SetEnvironmentVariable("SHARPFACTORY_HOME", previous);
            }
        }
    }

    [Fact]
    public void ReflectionBasedJsonIsOffInTheTests()
    {
        //the project turns it off, so these tests exercise the source-generated path only
        Assert.False(System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault);
    }

    private static bool IsModelType(Type type)
    {
        var modelBase = typeof(ModelBase);
        if(modelBase.IsAssignableFrom(type))
            return true;

        var baseType = type.BaseType;
        while(baseType != null)
        {
            if(baseType.IsGenericType && baseType.GetGenericTypeDefinition() == typeof(ObservableCollection<>))
                return modelBase.IsAssignableFrom(baseType.GetGenericArguments()[0]);
            baseType = baseType.BaseType;
        }

        return false;
    }

    private static string FixturePath(string name)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fixtures", "ModelFiles", name);
    }

    private static string CopyFixture(TestFolder folder, string name)
    {
        var target = folder.Combine(name);
        File.Copy(FixturePath(name), target);
        return target;
    }

    private static string SaveAgain(TestFolder folder, ModelContainer container, string name)
    {
        var target = folder.Combine(name);
        ModelUtils.Save(container, target);
        return File.ReadAllText(target).TrimEnd();
    }

    private static void AssertPreviousSettings(AppSettings settings)
    {
        Assert.Equal(2, settings.RecentFiles.Count);
        Assert.Equal("D:\\Work\\Shop\\Shop.edmj", settings.RecentFiles[0]);
        Assert.Equal("D:\\Work\\Other\\Other.edmj", settings.RecentFiles[1]);

        Assert.Single(settings.SyncTargets);
        var target = settings.SyncTargets[0];
        Assert.Equal("D:\\Work\\Shop\\Shop.edmj", target.ModelFile);
        Assert.Equal("D:\\Work\\Shop\\Shop.slnx", target.SolutionPath);
        Assert.Equal(new DateTime(2026, 11, 20, 19, 30, 15, DateTimeKind.Utc), target.LastSynced.ToUniversalTime());

        Assert.Equal(420.5, settings.PaneWidths["ModelsTree"]);
        Assert.False(settings.CheckForUpdates);
        Assert.Equal(new DateTime(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc), settings.LastUpdateCheck.Value.ToUniversalTime());
    }
}
