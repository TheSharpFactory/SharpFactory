#region Usings
using SF.Models;
using System;
using System.Collections.Generic;
#endregion

namespace SF.Engine;

/// <summary>
/// A layer with the title and description the app shows for it, and the key the command line names it by.
/// </summary>
public sealed class LayerEntry
{
    /// <summary>
    /// The command line's name of the layer: "entities", "repository-common".
    /// </summary>
    public string Key { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public LayerInfo Layer { get; set; }
}

/// <summary>
/// Every layer of a model and of the file, in the order the app shows them.
/// </summary>
public static class LayerCatalog
{
    public static List<LayerEntry> GetModelLayers(ModelLayers layers)
    {
        return new List<LayerEntry>
        {
            new LayerEntry { Key = "entities", Title = "Entities", Description = "One class per table, view, procedure result and function result.", Layer = layers.Entity },
            new LayerEntry { Key = "nav-property-enumerations", Title = "Nav Property Enumerations", Description = "The navigation properties of each entity.", Layer = layers.NavPropEnum },
            new LayerEntry { Key = "property-enumerations", Title = "Property Enumerations", Description = "The properties of each entity.", Layer = layers.PropEnum },
            new LayerEntry { Key = "entity-utilities", Title = "Entity Utilities", Description = "Change tracking, merging and comparing entities.", Layer = layers.EntityUtil },
            new LayerEntry { Key = "repositories", Title = "Repositories", Description = "The data access for each table, view, procedure, function and sequence.", Layer = layers.Repository },
            new LayerEntry { Key = "repository-interfaces", Title = "Repository Interfaces", Description = "The interfaces of the repositories.", Layer = layers.IRepository },
        };
    }

    public static List<LayerEntry> GetCommonLayers(CommonLayers layers)
    {
        return new List<LayerEntry>
        {
            new LayerEntry { Key = "query", Title = "Sorting, Filtering and Pagination", Description = "The query composition classes (Query).", Layer = layers.Query },
            new LayerEntry { Key = "exceptions", Title = "Exceptions", Description = "The exceptions the generated code throws.", Layer = layers.Exceptions },
            new LayerEntry { Key = "repository-common", Title = "Repository Common", Description = "The base classes every repository uses.", Layer = layers.Repository },
            new LayerEntry { Key = "repository-container", Title = "Repository Container", Description = "One place to get every repository.", Layer = layers.RepoContainer },
            new LayerEntry { Key = "repository-container-interface", Title = "Repository Container Interface", Description = "The interface of the repository container.", Layer = layers.IRepoContainer },
        };
    }

    /// <summary>
    /// The entry of <paramref name="entries"/> with the key, compared without regard to case; null when none has it.
    /// </summary>
    public static LayerEntry Find(List<LayerEntry> entries, string key)
    {
        foreach(var entry in entries)
        {
            if(string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase))
                return entry;
        }

        return null;
    }
}
