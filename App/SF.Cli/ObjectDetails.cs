#region Usings
using SF.Models;
using System;
using System.Collections.Generic;
using System.IO;
#endregion

namespace SF.Cli;

/// <summary>
/// One object of a model as the Models page shows it: its C# name, keys, columns, navigation properties, parameters
/// and what it returns. The show command writes it as text or JSON.
/// </summary>
internal sealed class ObjectDetails
{
    private const string _indent = "   ";

    private ObjectDetails()
    {
    }

    /// <summary>
    /// "table", "view", "procedure", "function" or "sequence".
    /// </summary>
    public string Type { get; private set; }

    /// <summary>
    /// "Schema.Name", the name in the database.
    /// </summary>
    public string Name { get; private set; }
    public string ModelName { get; private set; }

    /// <summary>
    /// The name of the generated class or method.
    /// </summary>
    public string CSharpName { get; private set; }

    public bool HasKeys { get; private set; }
    public List<string> PrimaryKey { get; } = new List<string>();
    public List<Property> Columns { get; } = new List<Property>();
    public List<string> NavigationProperties { get; } = new List<string>();
    public List<string> UniqueKeys { get; } = new List<string>();
    public List<Property> Parameters { get; } = new List<Property>();

    /// <summary>
    /// What a procedure or function returns: the entity's name, a scalar's .NET type, or "no rows".
    /// </summary>
    public string Returns { get; private set; }
    public List<Property> ReturnColumns { get; } = new List<Property>();

    /// <summary>
    /// The objects of the model whose "Schema.Name" is <paramref name="name"/>, compared without regard to case.
    /// </summary>
    public static List<ObjectDetails> Find(Model model, string name)
    {
        var result = new List<ObjectDetails>();
        foreach(var category in model.Categories)
        {
            if(category.Schemas == null)
                continue;

            foreach(var schema in category.Schemas)
                AddMatches(result, model, category.Name, schema, name);
        }

        return result;
    }

    private static void AddMatches(List<ObjectDetails> result, Model model, string categoryName, Schema schema, string name)
    {
        switch(categoryName)
        {
            case CategoryNames.Entities:
                AddEntities(result, model, schema, schema.Entities, "table", name);
                break;
            case CategoryNames.Views:
                AddEntities(result, model, schema, schema.Views, "view", name);
                break;
            case CategoryNames.Procs:
                AddProcedures(result, model, schema, name);
                break;
            case CategoryNames.Funcs:
                AddFunctions(result, model, schema, name);
                break;
            default:
                AddSequences(result, model, schema, name);
                break;
        }
    }

    private static void AddEntities(List<ObjectDetails> result, Model model, Schema schema, EntityCollection entities, string type, string name)
    {
        if(entities == null)
            return;

        foreach(var entity in entities)
        {
            if(!IsNamed(schema, entity.SN, name))
                continue;

            var details = Create(model, schema, entity.SN, entity.N, type);
            details.HasKeys = true;
            if(entity.PK?.Ps != null)
            {
                foreach(var p in entity.PK.Ps)
                    details.PrimaryKey.Add(p.N);
            }

            if(entity.Ps != null)
                details.Columns.AddRange(entity.Ps);

            if(entity.NPs != null)
            {
                foreach(var np in entity.NPs)
                    details.NavigationProperties.Add(np.N);
            }

            if(entity.UKs != null)
            {
                foreach(var uk in entity.UKs)
                {
                    var columns = new List<string>();
                    if(uk.Ps != null)
                    {
                        foreach(var p in uk.Ps)
                            columns.Add(p.N);
                    }

                    details.UniqueKeys.Add($"{uk.N} ({string.Join(", ", columns)})");
                }
            }

            result.Add(details);
        }
    }

    private static void AddProcedures(List<ObjectDetails> result, Model model, Schema schema, string name)
    {
        if(schema.StoredProcs == null)
            return;

        foreach(var proc in schema.StoredProcs)
        {
            if(!IsNamed(schema, proc.SN, name))
                continue;

            var details = Create(model, schema, proc.SN, proc.N, "procedure");
            if(proc.Par != null)
                details.Parameters.AddRange(proc.Par);

            details.Returns = proc.REn && proc.En != null ? proc.En.N : "no rows";
            if(proc.REn && proc.En?.Ps != null)
                details.ReturnColumns.AddRange(proc.En.Ps);

            result.Add(details);
        }
    }

    private static void AddFunctions(List<ObjectDetails> result, Model model, Schema schema, string name)
    {
        if(schema.Functions == null)
            return;

        foreach(var func in schema.Functions)
        {
            if(!IsNamed(schema, func.SN, name))
                continue;

            var details = Create(model, schema, func.SN, func.N, "function");
            if(func.Par != null)
                details.Parameters.AddRange(func.Par);

            if(func.En == null)
            {
                details.Returns = func.Sc == null ? "" : $"{func.Sc.T} ({func.Sc.ST})";
            }
            else
            {
                details.Returns = func.En.N;
                if(func.En.Ps != null)
                    details.ReturnColumns.AddRange(func.En.Ps);
            }

            result.Add(details);
        }
    }

    private static void AddSequences(List<ObjectDetails> result, Model model, Schema schema, string name)
    {
        if(schema.Sequences == null)
            return;

        foreach(var seq in schema.Sequences)
        {
            if(!IsNamed(schema, seq.SN, name))
                continue;

            var details = Create(model, schema, seq.SN, seq.N, "sequence");
            details.Returns = $"{seq.Sc?.T} ({seq.Sc?.ST})";
            result.Add(details);
        }
    }

    private static ObjectDetails Create(Model model, Schema schema, string storeName, string csharpName, string type)
    {
        return new ObjectDetails { Type = type, Name = $"{schema.Name}.{storeName}", ModelName = model.Name, CSharpName = csharpName };
    }

    public void WriteText(TextWriter text)
    {
        text.WriteLine($"{char.ToUpperInvariant(Type[0])}{Type.Substring(1)} {Name} in model {ModelName}");
        text.WriteLine($"{_indent}C# name: {CSharpName}");
        if(HasKeys)
        {
            text.WriteLine($"{_indent}primary key: {JoinOrNone(PrimaryKey)}");
            text.WriteLine($"{_indent}columns:");
            foreach(var p in Columns)
                text.WriteLine(_indent + _indent + DescribeColumn(p, true));

            text.WriteLine($"{_indent}navigation properties: {JoinOrNone(NavigationProperties)}");
            text.WriteLine($"{_indent}unique keys: {JoinOrNone(UniqueKeys)}");
            return;
        }

        if(!string.Equals(Type, "sequence", StringComparison.Ordinal))
        {
            text.WriteLine($"{_indent}parameters:{(Parameters.Count == 0 ? " none" : "")}");
            foreach(var p in Parameters)
                text.WriteLine(_indent + _indent + DescribeColumn(p, false));
        }

        text.WriteLine($"{_indent}returns: {Returns}");
        if(ReturnColumns.Count == 0)
            return;

        text.WriteLine($"{_indent}return columns:");
        foreach(var p in ReturnColumns)
            text.WriteLine(_indent + _indent + DescribeColumn(p, false));
    }

    /// <summary>
    /// The object as an object of the "objects" array.
    /// </summary>
    public void WriteJson(JsonOutput json)
    {
        var writer = json.Writer;
        writer.WriteStartObject();
        writer.WriteString("type", Type);
        writer.WriteString("name", Name);
        writer.WriteString("model", ModelName);
        writer.WriteString("csharpName", CSharpName);
        if(HasKeys)
        {
            json.WriteStrings("primaryKey", PrimaryKey);
            WriteColumns(json, "columns", Columns, true);
            json.WriteStrings("navigationProperties", NavigationProperties);
            json.WriteStrings("uniqueKeys", UniqueKeys);
        }
        else
        {
            WriteColumns(json, "parameters", Parameters, false);
            writer.WriteString("returns", Returns);
            WriteColumns(json, "returnColumns", ReturnColumns, false);
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// A table's or view's columns show the size in the store type, "nvarchar(50)", as the Models page's column grid
    /// does; parameters and return columns show the store type alone and the size as maxLength, as its details do.
    /// </summary>
    private void WriteColumns(JsonOutput json, string name, List<Property> columns, bool entityColumns)
    {
        var writer = json.Writer;
        writer.WriteStartArray(name);
        foreach(var p in columns)
        {
            writer.WriteStartObject();
            writer.WriteString("name", p.N);
            writer.WriteString("storeType", entityColumns ? StoreType(p) : p.ST);
            if(!entityColumns && p.S.HasValue)
                writer.WriteNumber("maxLength", p.S.Value);

            writer.WriteString("dotnetType", p.T);
            writer.WriteBoolean("nullable", p.Nul == YesOrNo.Yes);
            if(HasKeys)
            {
                writer.WriteBoolean("key", PrimaryKey.Contains(p.N));
                writer.WriteBoolean("identity", p.Ide == YesOrNo.Yes);
                writer.WriteBoolean("computed", p.IsComp == YesOrNo.Yes);
                writer.WriteString("default", p.Def);
            }

            if(p.M.HasValue)
                writer.WriteString("mode", p.M.Value.ToString().ToLowerInvariant());

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>
    /// "Name: nvarchar(50) string, null, key, identity, computed, default (getdate())": the store and .NET types and
    /// the notes the Models page shows. A parameter or return column shows its store type alone and the size as
    /// "max length 100", as the Models page's details do.
    /// </summary>
    private string DescribeColumn(Property p, bool entityColumn)
    {
        var storeType = entityColumn ? StoreType(p) : p.ST;
        var parts = new List<string> { $"{p.N}: {storeType} {p.T}", p.Nul == YesOrNo.Yes ? "null" : "not null" };
        if(!entityColumn && p.S.HasValue)
            parts.Add($"max length {p.S.Value}");

        if(HasKeys && PrimaryKey.Contains(p.N))
            parts.Add("key");

        if(p.Ide == YesOrNo.Yes)
            parts.Add("identity");

        if(p.IsComp == YesOrNo.Yes)
            parts.Add("computed");

        if(!string.IsNullOrEmpty(p.Def))
            parts.Add($"default {p.Def}");

        if(p.M.HasValue)
            parts.Add(p.M.Value.ToString().ToLowerInvariant());

        return string.Join(", ", parts);
    }

    private static string StoreType(Property p)
    {
        return p.S.HasValue && p.S.Value > 0 ? $"{p.ST}({p.S.Value})" : p.ST;
    }

    private static bool IsNamed(Schema schema, string storeName, string name)
    {
        return string.Equals($"{schema.Name}.{storeName}", name, StringComparison.OrdinalIgnoreCase);
    }

    private static string JoinOrNone(List<string> items)
    {
        return items.Count == 0 ? "none" : string.Join(", ", items);
    }
}
