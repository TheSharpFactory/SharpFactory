#region Usings
using System;
using System.Collections.Generic;
using System.IO;
using SF.Engine;
using SF.Models;
using SF.Utils;
#endregion

namespace SF.Sqlite;

/// <summary>
/// The database readers of the app and the command line: every call goes to the SQLite code when the connection's Kind
/// is Sqlite, and to <see cref="ModelBuilder"/> (SQL Server) otherwise. <see cref="Instance"/> is the
/// <see cref="IModelSource"/> both of them use.
/// </summary>
public sealed class ModelReaders : IModelSource
{
    public static readonly ModelReaders Instance = new ModelReaders();

    private ModelReaders()
    {
    }

    /// <summary>
    /// Checks that the database can be reached: SQL Server's connection test, or for SQLite that the file opens as a
    /// SQLite database. <paramref name="reason"/> says why it cannot, otherwise it is null.
    /// </summary>
    public bool ValidateConnection(ConnectionInfo conInfo, out string reason)
    {
        if(!IsSqlite(conInfo))
            return DbModelUtils.ValidateConnectionInfo(conInfo, out reason);

        if(string.IsNullOrWhiteSpace(conInfo.Server) || !File.Exists(conInfo.Server))
        {
            reason = "The SQLite file does not exist.";
            return false;
        }

        try
        {
            //a file that is not a SQLite database opens, and fails on its first query
            using(var connection = SqliteSchema.OpenConnection(conInfo.Server))
            {
                using(var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT count(*) FROM sqlite_schema";
                    command.ExecuteScalar();
                }
            }
        }
        catch(Exception ex)
        {
            reason = ex.Message;
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>
    /// Reads the database's objects, for the user to choose from.
    /// </summary>
    public DBObjectCategoryCollection Read(ConnectionInfo conInfo)
    {
        if(IsSqlite(conInfo))
            return SqliteModelBuilder.ReadDatabaseObjects(conInfo.Server);

        return ModelBuilder.ReadDatabaseObjects(conInfo);
    }

    /// <summary>
    /// Reads the database objects of an existing model and selects the ones the model already has.
    /// </summary>
    public DBObjectCategoryCollection ReadForUpdate(Model model)
    {
        if(IsSqlite(model.ConInfo))
            return SqliteModelUpdater.ReadDatabaseObjectsForUpdate(model);

        return ModelBuilder.ReadDatabaseObjectsForUpdate(model);
    }

    /// <summary>
    /// Builds a model from the selected database objects. The objects left out as not supported go to
    /// <paramref name="notSupported"/> when it is given, otherwise to the log.
    /// </summary>
    public Model Populate(string modelName, ConnectionInfo conInfo, ModelLayers layers, DBObjectCategoryCollection dbCategories, IProgressLog log, List<string> notSupported)
    {
        if(IsSqlite(conInfo))
            return SqliteModelBuilder.Populate(modelName, conInfo, layers, dbCategories, log, notSupported);

        return ModelBuilder.Populate(modelName, conInfo, layers, dbCategories, log, notSupported);
    }

    /// <summary>
    /// Rebuilds an existing model from the selected database objects, keeping its connection, its layers and its short
    /// JSON names.
    /// </summary>
    public Model Update(Model currentModel, DBObjectCategoryCollection dbCategories, IProgressLog log, List<string> notSupported)
    {
        if(IsSqlite(currentModel.ConInfo))
            return SqliteModelUpdater.Update(currentModel, dbCategories, log, notSupported);

        return ModelBuilder.Update(currentModel, dbCategories, log, notSupported);
    }

    private static bool IsSqlite(ConnectionInfo conInfo)
    {
        return conInfo != null && conInfo.Kind == DatabaseKind.Sqlite;
    }
}
