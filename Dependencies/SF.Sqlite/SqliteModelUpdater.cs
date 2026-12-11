#region Usings
using System.Collections.Generic;
using SF.Engine;
using SF.Models;
using SF.Utils;
#endregion

namespace SF.Sqlite;

/// <summary>
/// Updates models from a SQLite database file, the way SF.Engine.ModelBuilder does from SQL Server.
/// </summary>
public static class SqliteModelUpdater
{
    /// <summary>
    /// Reads the database objects of an existing model and selects the ones the model already has. The database file
    /// is the model's connection Server.
    /// </summary>
    public static DBObjectCategoryCollection ReadDatabaseObjectsForUpdate(Model model)
    {
        var dbCategories = SqliteModelBuilder.ReadDatabaseObjects(model.ConInfo.Server);
        DbModelUtils.OverlayCurrentModel(model, dbCategories);
        return dbCategories;
    }

    /// <summary>
    /// Rebuilds an existing model from the selected database objects, keeping its connection, its layers and its short
    /// JSON names; the objects left out as not supported go to <paramref name="notSupported"/> when it is given,
    /// otherwise to the log.
    /// </summary>
    public static Model Update(Model currentModel, DBObjectCategoryCollection dbCategories, IProgressLog log, List<string> notSupported)
    {
        var updated = SqliteModelBuilder.Populate(currentModel.Name, currentModel.ConInfo.Clone(), currentModel.Layers.Clone(), dbCategories, log, notSupported);

        //the short JSON names stay with their columns
        JsonNames.CarryOver(currentModel, updated);
        return updated;
    }
}
