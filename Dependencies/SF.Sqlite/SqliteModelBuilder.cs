#region Usings
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SF.Engine;
using SF.Models;
using SF.Utils;
#endregion

namespace SF.Sqlite;

/// <summary>
/// Builds models from a SQLite database file, the way SF.Engine.ModelBuilder does from SQL Server: tables and views.
/// </summary>
public static class SqliteModelBuilder
{
    /// <summary>
    /// The connection information of a SQLite database file: Server is the file path and Database the file name
    /// without its extension, cleaned to letters, digits, '_' and space (the model file checks need both), and Kind is
    /// Sqlite.
    /// </summary>
    public static ConnectionInfo CreateConnectionInfo(string databasePath)
    {
        var fullPath = Path.GetFullPath(databasePath);
        var name = Path.GetFileNameWithoutExtension(fullPath);
        var builder = new StringBuilder(name.Length);
        foreach(var c in name)
        {
            var isSupported = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == ' ';
            builder.Append(isSupported ? c : '_');
        }

        var database = builder.ToString();
        if(!NameRules.IsSupportedObjectName(database))
            database = "Sqlite";

        return new ConnectionInfo { Server = fullPath, Database = database, Kind = DatabaseKind.Sqlite };
    }

    /// <summary>
    /// Reads the database's tables and views, for the user to choose from. The objects left out go to the result's
    /// NotSupported list.
    /// </summary>
    public static DBObjectCategoryCollection ReadDatabaseObjects(string databasePath)
    {
        var dbCategories = Defaults.DbCategories();
        using(var connection = SqliteSchema.OpenConnection(databasePath))
        {
            var tables = SqliteSchema.GetTables(connection);

            //tables first, then views, as DbModelUtils.PopulateDbObjectModel reads them: the not-supported list keeps that order
            ReadCategory(connection, tables, false, dbCategories);
            ReadCategory(connection, tables, true, dbCategories);
        }

        return dbCategories;
    }

    /// <summary>
    /// Adds the tables (<paramref name="views"/> false) or the views of <paramref name="tables"/> to their category, the
    /// way DbModelUtils.PopulateDbCategory does; the ones that cannot be used go to the NotSupported list.
    /// </summary>
    private static void ReadCategory(Microsoft.Data.Sqlite.SqliteConnection connection, List<SqliteTable> tables, bool views, DBObjectCategoryCollection dbCategories)
    {
        var type = views ? DbObjectType.View : DbObjectType.Table;
        var label = views ? "Views" : "Tables";
        var category = dbCategories.GetByName(views ? DbCategoryNames.Views : DbCategoryNames.Entities);
        foreach(var table in tables)
        {
            if(table.IsView != views)
                continue;

            if(!NameRules.IsSupportedObjectName(table.Name))
            {
                dbCategories.NotSupported.Add($"{label}: {SqliteSchema.SchemaName}.{table.Name} (the name has characters that are not supported)");
                continue;
            }

            var reason = SqliteSchema.FindUnsupportedColumn(connection, table);
            if(reason != null)
            {
                dbCategories.NotSupported.Add($"{label}: {SqliteSchema.SchemaName}.{table.Name} ({reason})");
                continue;
            }

            var schema = (DbObjectSchema)null;
            if(!category.Schemas.Contains(SqliteSchema.SchemaName))
            {
                schema = new DbObjectSchema { Name = SqliteSchema.SchemaName, CategoryType = type, Objects = new DbObjectCollection() };
                category.Schemas.Add(schema);
            }
            else
            {
                schema = category.Schemas.GetByName(SqliteSchema.SchemaName);
            }

            schema.Objects.Add(new DbObject { Name = table.Name, SchemaName = SqliteSchema.SchemaName, Type = type });
        }
    }

    /// <summary>
    /// Builds a model from the selected tables and views. The database file is <paramref name="conInfo"/>'s Server.
    /// The objects left out as not supported go to <paramref name="notSupported"/> when it is given, otherwise to the
    /// log.
    /// </summary>
    public static Model Populate(string modelName, ConnectionInfo conInfo, ModelLayers layers, DBObjectCategoryCollection dbCategories, IProgressLog log, List<string> notSupported)
    {
        log.Info("Starting Model Generation Engine.....");

        //the reader's records (names with characters that are not supported) and the builder's (names that cannot
        //become C# names)
        var records = new List<string>(dbCategories.NotSupported);

        var model = new Model
        {
            Name = modelName,
            ConInfo = conInfo,
            Categories = Defaults.Categories(),
            Layers = layers,
        };

        var tableCategory = dbCategories.GetByName(DbCategoryNames.Entities);
        var viewCategory = dbCategories.GetByName(DbCategoryNames.Views);

        using(var connection = SqliteSchema.OpenConnection(conInfo.Server))
        {
            log.Info("Preprocess Tables From Database.....");
            var selectedTableSchemas = DbModelUtils.GetSelectedDbObjects(tableCategory);
            if(selectedTableSchemas?.Count > 0)
            {
                log.Info("Generating Entities.....");
                log.Info("Generating Properties.....");
                log.Info("Generating Primary Keys and Unique Keys.....");
                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, selectedTableSchemas, ModelObjectType.Entities, records);

                log.Info("Generating Navigation Properties.....");
                SqliteRelations.PopulateForeignKeysAndNavProps(model, connection, selectedTableSchemas);

                log.Info("Generating Identity Properties.....");
                log.Info("Generating Computed Properties.....");
                SqliteRelations.ApplyIdentityComputedValues(model, connection, selectedTableSchemas);
            }

            log.Info("Preprocess Views From Database.....");
            var selectedViewSchemas = DbModelUtils.GetSelectedDbObjects(viewCategory);
            if(selectedViewSchemas?.Count > 0)
            {
                log.Info("Generating Views.....");
                log.Info("Generating Properties.....");
                SqliteEntities.PopulateEntitiesPropsAndKeys(model, connection, selectedViewSchemas, ModelObjectType.Views, records);
            }
        }

        //SQLite has no stored procedures, functions or sequences
        log.Info("Preprocess Stored Procedures From Database.....");
        log.Info("Preprocess Functions From Database.....");
        log.Info("Preprocess Sequences From Database.....");

        if(notSupported != null)
        {
            notSupported.AddRange(records);
        }
        else
        {
            foreach(var record in records)
                log.Info("Not supported, left out: " + record);
        }

        return model;
    }
}
