#region Usings
using SF.Engine;
using System;
using System.Collections.Generic;
using System.IO;
#endregion

namespace SF.Cli;

/// <summary>
/// What update did to one model: the objects that came in, the ones taken out as named, the ones the database no
/// longer has, the ones left out because they could not be read, and the ones not supported.
/// </summary>
internal sealed class ModelChange
{
    private ModelChange()
    {
    }

    public ModelUpdateResult Result { get; private set; }
    public List<string> Added { get; } = new List<string>();
    public List<string> Removed { get; } = new List<string>();
    public List<string> NoLongerInDatabase { get; } = new List<string>();
    public List<string> LeftOut { get; } = new List<string>();

    /// <param name="namesBefore">The model's object names before the update.</param>
    /// <param name="remove">The names given to --remove ("Sales.Order").</param>
    /// <param name="readFailed">True when the database could not describe some objects: the model's objects that are
    /// missing then were left out, they are not gone from the database.</param>
    public static ModelChange Create(ModelUpdateResult result, List<string> namesBefore, List<string> remove, bool readFailed)
    {
        var change = new ModelChange { Result = result };
        foreach(var name in ModelUpdater.ObjectNames(result.Model))
        {
            if(!namesBefore.Contains(name))
                change.Added.Add(name);
        }

        foreach(var removed in result.Removed)
        {
            if(IsNamed(removed, remove))
                change.Removed.Add(removed);
            else if(readFailed)
                change.LeftOut.Add(removed);
            else
                change.NoLongerInDatabase.Add(removed);
        }

        return change;
    }

    public void WriteText(TextWriter text, string counts)
    {
        text.WriteLine($"   {Result.ModelName}: {counts}{(Result.IsChanged ? "" : " (no changes)")}");
        foreach(var name in Added)
            text.WriteLine($"   added: {name}");

        foreach(var name in Removed)
            text.WriteLine($"   removed: {name}");

        foreach(var name in LeftOut)
            text.WriteLine($"   left out: {name}");

        foreach(var name in NoLongerInDatabase)
            text.WriteLine($"   no longer in the database: {name}");

        foreach(var record in Result.NotSupported)
            text.WriteLine("   not supported: " + record);
    }

    /// <summary>
    /// The model as an object of the "models" array.
    /// </summary>
    public void WriteJson(JsonOutput json)
    {
        json.Writer.WriteStartObject();
        json.Writer.WriteString("name", Result.ModelName);
        json.Writer.WriteBoolean("changed", Result.IsChanged);
        json.WriteCounts(Result.Model);
        json.WriteObjectNames("added", Added);
        json.WriteObjectNames("removed", Removed);
        json.WriteObjectNames("noLongerInDatabase", NoLongerInDatabase);
        json.WriteObjectNames("leftOut", LeftOut);
        json.WriteStrings("notSupported", Result.NotSupported);
        json.Writer.WriteEndObject();
    }

    /// <summary>
    /// True when the object name "Tables: Sales.Order" is one of <paramref name="names"/> ("Sales.Order").
    /// </summary>
    private static bool IsNamed(string objectName, List<string> names)
    {
        foreach(var name in names)
        {
            if(objectName.EndsWith(": " + name, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
