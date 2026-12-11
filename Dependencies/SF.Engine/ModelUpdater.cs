#region Usings
using SF.Models;
using SF.Utils;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
#endregion

namespace SF.Engine;

/// <summary>
/// Reads a model's objects again from its database, as the app's Update does: the command line's update. Objects the
/// database no longer has drop out of the model; new objects come in only when named (the overload with the names to
/// add and remove).
/// </summary>
public static class ModelUpdater
{

    public static ModelUpdateResult Update(ModelContainer modelContainer, Model model, IProgressLog log)
    {
        return Update(modelContainer, model, log, null);
    }

    /// <summary>
    /// The update through <paramref name="source"/>; null reads the SQL Server database through <see cref="ModelBuilder"/>.
    /// </summary>
    public static ModelUpdateResult Update(ModelContainer modelContainer, Model model, IProgressLog log, IModelSource source)
    {
        return Update(modelContainer, model, log, source, new List<string>(), new List<string>());
    }

    /// <summary>
    /// The update with a change of objects, as the app's Choose objects step makes: the database objects named in
    /// <paramref name="add"/> come into the model and the ones in <paramref name="remove"/> leave it ("Schema.Name",
    /// see <see cref="ObjectSelection"/>). A name that matches no database object is in the result's NotFound; a named
    /// object that is not supported is left out, and its record is in the result's NotSupported.
    /// </summary>
    public static ModelUpdateResult Update(ModelContainer modelContainer, Model model, IProgressLog log, IModelSource source, IList<string> add, IList<string> remove)
    {
        //before the read: reading for the update adds the categories an older model file lacks to the model itself
        var before = ObjectNames(model);
        var beforeJson = ModelUtils.ToJson(model);

        var dbCategories = source == null ? ModelBuilder.ReadDatabaseObjectsForUpdate(model) : source.ReadForUpdate(model);
        var notFound = new List<string>();
        var namedNotSupported = new List<string>();
        SortNotFound(dbCategories, ObjectSelection.Select(dbCategories, add, true), notFound, namedNotSupported);
        SortNotFound(dbCategories, ObjectSelection.Select(dbCategories, remove, false), notFound, namedNotSupported);
        var chosen = ObjectSelection.SelectedNames(dbCategories);

        var notSupported = new List<string>();
        var updated = source == null ? ModelBuilder.Update(model, dbCategories, log, notSupported) : source.Update(model, dbCategories, log, notSupported);

        ModelBuilder.ReplaceModel(modelContainer, model, updated);

        var after = new HashSet<string>(ObjectNames(updated), StringComparer.OrdinalIgnoreCase);
        var result = new ModelUpdateResult { ModelName = updated.Name, Model = updated };
        result.NotFound.AddRange(notFound);
        result.NotSupported.AddRange(namedNotSupported);
        foreach(var name in before)
        {
            var record = ObjectSelection.FindRecord(notSupported, name);
            if(record != null)
            {
                //a model object that is named to add or remove is already listed
                if(!result.NotSupported.Contains(record))
                    result.NotSupported.Add(record);
            }
            else if(!after.Contains(name))
            {
                result.Removed.Add(name);
            }
        }

        //the objects named to add that the builder left out as not supported
        var beforeNames = new HashSet<string>(before, StringComparer.OrdinalIgnoreCase);
        foreach(var name in chosen)
        {
            if(beforeNames.Contains(name) || after.Contains(name))
                continue;

            var record = ObjectSelection.FindRecord(notSupported, name);
            if(record != null && !result.NotSupported.Contains(record))
                result.NotSupported.Add(record);
        }

        result.IsChanged = !string.Equals(Canonical(beforeJson, model), Canonical(ModelUtils.ToJson(updated), updated), StringComparison.Ordinal);
        return result;
    }

    /// <summary>
    /// The model's JSON with each foreign key's id replaced by its place in the model: the ids are numbered afresh on
    /// every read (they belong to the model, not the database), so they alone are not a change.
    /// </summary>
    private static string Canonical(string json, Model model)
    {
        var places = new Dictionary<int, int>();
        if(model.FKeys != null)
        {
            for(var i = 0; i < model.FKeys.Count; i++)
                places[model.FKeys[i].Id] = i;
        }

        var evaluator = new MatchEvaluator(new FKeyIdRenumberer(places).Replace);
        return Regex.Replace(json, "\"(FKId|Id)\"(\\s*):(\\s*)(-?\\d+)", evaluator);
    }

    private sealed class FKeyIdRenumberer
    {
        private readonly Dictionary<int, int> _places;

        public FKeyIdRenumberer(Dictionary<int, int> places)
        {
            _places = places;
        }

        public string Replace(Match match)
        {
            var id = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
            if(!_places.TryGetValue(id, out var place))
                return match.Value;

            return $"\"{match.Groups[1].Value}\"{match.Groups[2].Value}:{match.Groups[3].Value}#{place}";
        }
    }

    /// <summary>
    /// Puts each name of <paramref name="names"/> (names that match no object to choose) in
    /// <paramref name="notSupported"/> as its record when the database has the object but its name is not supported,
    /// otherwise in <paramref name="notFound"/>.
    /// </summary>
    private static void SortNotFound(DBObjectCategoryCollection dbCategories, List<string> names, List<string> notFound, List<string> notSupported)
    {
        foreach(var name in names)
        {
            var record = ObjectSelection.FindRecordByName(dbCategories.NotSupported, name);
            if(record == null)
                notFound.Add(name);
            else if(!notSupported.Contains(record))
                notSupported.Add(record);
        }
    }

    /// <summary>
    /// "Tables: Sales.Customer" for every object of the model, in the model's order.
    /// </summary>
    public static List<string> ObjectNames(Model model)
    {
        var result = new List<string>();
        AddNames(result, model, CategoryNames.Entities, "Tables");
        AddNames(result, model, CategoryNames.Views, "Views");
        AddNames(result, model, CategoryNames.Procs, "Procedures");
        AddNames(result, model, CategoryNames.Funcs, "Functions");
        AddNames(result, model, CategoryNames.Seqs, "Sequences");
        return result;
    }

    private static void AddNames(List<string> result, Model model, string categoryName, string label)
    {
        var category = model.Categories?.GetByName(categoryName);
        if(category?.Schemas == null)
            return;

        foreach(var schema in category.Schemas)
        {
            foreach(var name in SchemaObjectNames(schema, categoryName))
                result.Add($"{label}: {schema.Name}.{name}");
        }
    }

    private static List<string> SchemaObjectNames(Schema schema, string categoryName)
    {
        var names = new List<string>();
        if(string.Equals(categoryName, CategoryNames.Entities, StringComparison.Ordinal))
        {
            foreach(var entity in schema.Entities)
                names.Add(entity.SN);
        }
        else if(string.Equals(categoryName, CategoryNames.Views, StringComparison.Ordinal))
        {
            foreach(var view in schema.Views)
                names.Add(view.SN);
        }
        else if(string.Equals(categoryName, CategoryNames.Procs, StringComparison.Ordinal))
        {
            foreach(var proc in schema.StoredProcs)
                names.Add(proc.SN);
        }
        else if(string.Equals(categoryName, CategoryNames.Funcs, StringComparison.Ordinal))
        {
            foreach(var func in schema.Functions)
                names.Add(func.SN);
        }
        else
        {
            foreach(var seq in schema.Sequences)
                names.Add(seq.SN);
        }

        return names;
    }
}

/// <summary>
/// What an update did to one model.
/// </summary>
public sealed class ModelUpdateResult
{
    public string ModelName { get; set; }
    public Model Model { get; set; }

    /// <summary>
    /// True when the model is different after the update (an object or a column changed, or an object dropped out).
    /// </summary>
    public bool IsChanged { get; set; }

    /// <summary>
    /// The objects that left the model, because the database no longer has them or they were named to remove:
    /// "Tables: Sales.OldOrders".
    /// </summary>
    public List<string> Removed { get; } = new List<string>();

    /// <summary>
    /// The names to add or remove that match no object of the database.
    /// </summary>
    public List<string> NotFound { get; } = new List<string>();

    /// <summary>
    /// The model's objects, and the objects named to add, left out because their names are not supported:
    /// "Tables: dbo.Odd (column '_' cannot become a C# name)".
    /// </summary>
    public List<string> NotSupported { get; } = new List<string>();
}
