#region Usings
using SF.Models;
using System;
using System.Collections.Generic;
#endregion

namespace SF.Engine;

/// <summary>
/// Chooses database objects by name, as the check boxes of the app's Choose objects step do. A name is
/// "Schema.Name" (Sales.Customer, Main.Orders), compared without regard to case.
/// </summary>
public static class ObjectSelection
{
    private const string _procedures = "Procedures: ";

    /// <summary>
    /// Selects every object of every category.
    /// </summary>
    public static void SelectAll(DBObjectCategoryCollection categories)
    {
        foreach(var category in categories)
        {
            if(category.Schemas == null)
                continue;

            foreach(var schema in category.Schemas)
            {
                foreach(var dbObject in schema.Objects)
                    dbObject.IsSelected = true;
            }
        }
    }

    /// <summary>
    /// Selects (or, with <paramref name="selected"/> false, unselects) the named objects. Returns the names that match
    /// no object, in the order given; empty when every name was found.
    /// </summary>
    public static List<string> Select(DBObjectCategoryCollection categories, IList<string> names, bool selected)
    {
        var notFound = new List<string>();
        foreach(var name in names)
        {
            var found = false;
            foreach(var category in categories)
            {
                if(category.Schemas == null)
                    continue;

                foreach(var schema in category.Schemas)
                {
                    foreach(var dbObject in schema.Objects)
                    {
                        if(!string.Equals($"{schema.Name}.{dbObject.Name}", name, StringComparison.OrdinalIgnoreCase))
                            continue;

                        dbObject.IsSelected = selected;
                        found = true;
                    }
                }
            }

            if(!found)
                notFound.Add(name);
        }

        return notFound;
    }

    /// <summary>
    /// "Tables: Sales.Customer" for every selected object, named as <see cref="ModelUpdater.ObjectNames"/> names a
    /// model's objects.
    /// </summary>
    public static List<string> SelectedNames(DBObjectCategoryCollection categories)
    {
        var result = new List<string>();
        foreach(var category in categories)
        {
            if(category.Schemas == null)
                continue;

            var label = string.Equals(category.Name, DbCategoryNames.Procs, StringComparison.Ordinal) ? "Procedures" : category.Name;
            foreach(var schema in category.Schemas)
            {
                foreach(var dbObject in schema.Objects)
                {
                    if(dbObject.IsSelected.HasValue && dbObject.IsSelected.Value)
                        result.Add($"{label}: {schema.Name}.{dbObject.Name}");
                }
            }
        }

        return result;
    }

    /// <summary>
    /// The record of <paramref name="records"/> ("Tables: Main.Odd (column '_' cannot become a C# name)") about the
    /// object <paramref name="objectName"/> ("Tables: Main.Odd", same category, schema and name), or null.
    /// </summary>
    public static string FindRecord(List<string> records, string objectName)
    {
        //the object names say "Procedures", the records "Stored procedures"
        var recordName = objectName.StartsWith(_procedures, StringComparison.Ordinal) ? "Stored procedures: " + objectName.Substring(_procedures.Length) : objectName;
        foreach(var record in records)
        {
            if(record.StartsWith(recordName + " (", StringComparison.Ordinal))
                return record;
        }

        return null;
    }

    /// <summary>
    /// The record of <paramref name="records"/> about the object <paramref name="name"/> ("Main.Café", of any category,
    /// without regard to case), or null: an object the database has but that is not among the objects to choose,
    /// because its name is not supported.
    /// </summary>
    public static string FindRecordByName(List<string> records, string name)
    {
        foreach(var record in records)
        {
            var colon = record.IndexOf(": ", StringComparison.Ordinal);
            if(colon >= 0 && record.Substring(colon + 2).StartsWith(name + " (", StringComparison.OrdinalIgnoreCase))
                return record;
        }

        return null;
    }

    /// <summary>
    /// The number of selected objects.
    /// </summary>
    public static int CountSelected(DBObjectCategoryCollection categories)
    {
        var count = 0;
        foreach(var category in categories)
        {
            if(category.Schemas == null)
                continue;

            foreach(var schema in category.Schemas)
            {
                foreach(var dbObject in schema.Objects)
                {
                    if(dbObject.IsSelected.HasValue && dbObject.IsSelected.Value)
                        count++;
                }
            }
        }

        return count;
    }
}
