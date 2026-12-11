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
