#region Usings
using SF.Common.Logging;
using SF.Engine;
using SF.Models;
using SF.Utils;
using System;
using System.Collections.Generic;
using Xunit;
#endregion

namespace SF.Tests;

public sealed class ModelUpdaterSourceTests
{
    [Fact]
    public void UpdateReadsAndMergesThroughTheSource()
    {
        var container = Fixtures.LoadCoverage();
        var model = container.Models[0];
        var source = new FakeSource(DropFirstTable(model));

        var result = ModelUpdater.Update(container, model, new NullProgressLog(), source);

        Assert.Equal(1, source.ReadCalls);
        Assert.Equal(1, source.UpdateCalls);
        Assert.Same(model, source.ReadModel);
        Assert.Same(model, source.UpdatedModel);
        Assert.Same(source.Returned, result.Model);
        Assert.Same(source.Returned, container.Models[0]);
    }

    [Fact]
    public void UpdateReportsTheObjectTheSourceDropped()
    {
        var container = Fixtures.LoadCoverage();
        var model = container.Models[0];
        var tables = model.Categories.GetByName(CategoryNames.Entities);
        var dropped = $"Tables: {tables.Schemas[0].Name}.{tables.Schemas[0].Entities[0].SN}";
        var source = new FakeSource(DropFirstTable(model));

        var result = ModelUpdater.Update(container, model, new NullProgressLog(), source);

        Assert.True(result.IsChanged);
        Assert.Equal(new List<string> { dropped }, result.Removed);
        Assert.DoesNotContain(dropped, ModelUpdater.ObjectNames(result.Model));
    }

    //the source's record for a dropped table (the SQLite reader writes "Tables: Main.X (reason)") is reported as not
    //supported, not as removed
    [Fact]
    public void UpdateReportsTheSourcesNotSupportedRecords()
    {
        var container = Fixtures.LoadCoverage();
        var model = container.Models[0];
        var tables = model.Categories.GetByName(CategoryNames.Entities);
        var name = $"Tables: {tables.Schemas[0].Name}.{tables.Schemas[0].Entities[0].SN}";
        var record = name + " (column '_' cannot become a C# name)";
        var source = new FakeSource(DropFirstTable(model)) { NotSupportedRecord = record };

        var result = ModelUpdater.Update(container, model, new NullProgressLog(), source);

        Assert.Equal(new List<string> { record }, result.NotSupported);
        Assert.Empty(result.Removed);
    }

    //the names to add and remove choose among the objects read once; the ones the database does not have come back
    [Fact]
    public void UpdateWithNamesReadsOnceAndReportsTheNamesNotFound()
    {
        var container = Fixtures.LoadCoverage();
        var model = container.Models[0];
        var source = new FakeSource(DropFirstTable(model));

        var result = ModelUpdater.Update(container, model, new NullProgressLog(), source, new List<string> { "dbo.Nope" }, new List<string> { "dbo.Gone" });

        Assert.Equal(1, source.ReadCalls);
        Assert.Equal(1, source.UpdateCalls);
        Assert.Same(source.ReadCategories, source.UpdatedCategories);
        Assert.Equal(new List<string> { "dbo.Nope", "dbo.Gone" }, result.NotFound);
        Assert.Same(source.Returned, container.Models[0]);
    }

    private static Model DropFirstTable(Model model)
    {
        var clone = model.Clone();
        var schema = clone.Categories.GetByName(CategoryNames.Entities).Schemas[0];
        schema.Entities.RemoveAt(0);
        return clone;
    }

    private sealed class FakeSource : IModelSource
    {
        public FakeSource(Model returned)
        {
            Returned = returned;
        }

        public Model Returned { get; }
        public int ReadCalls { get; private set; }
        public int UpdateCalls { get; private set; }
        public Model ReadModel { get; private set; }
        public Model UpdatedModel { get; private set; }
        public DBObjectCategoryCollection ReadCategories { get; } = new DBObjectCategoryCollection();
        public DBObjectCategoryCollection UpdatedCategories { get; private set; }
        public string NotSupportedRecord { get; set; }

        public bool ValidateConnection(ConnectionInfo conInfo, out string reason)
        {
            reason = null;
            return true;
        }

        public DBObjectCategoryCollection Read(ConnectionInfo conInfo)
        {
            throw new NotSupportedException();
        }

        public Model Populate(string modelName, ConnectionInfo conInfo, ModelLayers layers, DBObjectCategoryCollection dbCategories, IProgressLog log, List<string> notSupported)
        {
            throw new NotSupportedException();
        }

        public DBObjectCategoryCollection ReadForUpdate(Model model)
        {
            ReadCalls++;
            ReadModel = model;
            return ReadCategories;
        }

        public Model Update(Model currentModel, DBObjectCategoryCollection dbCategories, IProgressLog log, List<string> notSupported)
        {
            UpdateCalls++;
            UpdatedModel = currentModel;
            UpdatedCategories = dbCategories;
            if(NotSupportedRecord != null)
                notSupported.Add(NotSupportedRecord);

            return Returned;
        }
    }
}
