#region Usings
using SF.Models;
using SF.Utils;
using System.Collections.Generic;
#endregion

namespace SF.Engine;

/// <summary>
/// A database reader: checks the connection, reads the database's objects to choose from, builds a model from the
/// chosen ones, and reads and merges them again for an update. The app and the command line use the same one.
/// <see cref="ModelBuilder"/> is the SQL Server code.
/// </summary>
public interface IModelSource
{
    /// <summary>
    /// Checks that the database can be reached. <paramref name="reason"/> says why it cannot, otherwise it is null.
    /// </summary>
    bool ValidateConnection(ConnectionInfo conInfo, out string reason);

    /// <summary>
    /// Reads the database's objects, none of them selected, for the user to choose from.
    /// </summary>
    DBObjectCategoryCollection Read(ConnectionInfo conInfo);

    /// <summary>
    /// Reads the database objects of an existing model and selects the ones the model already has.
    /// </summary>
    DBObjectCategoryCollection ReadForUpdate(Model model);

    /// <summary>
    /// Builds a new model from the selected database objects. The objects left out because their names are not
    /// supported go to <paramref name="notSupported"/> when it is given (the caller reports them), otherwise to the log.
    /// </summary>
    Model Populate(string modelName, ConnectionInfo conInfo, ModelLayers layers, DBObjectCategoryCollection dbCategories, IProgressLog log, List<string> notSupported);

    /// <summary>
    /// Rebuilds an existing model from the selected database objects.
    /// </summary>
    Model Update(Model currentModel, DBObjectCategoryCollection dbCategories, IProgressLog log, List<string> notSupported);
}
