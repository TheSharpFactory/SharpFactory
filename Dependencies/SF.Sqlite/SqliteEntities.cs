#region Usings
using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using SF.Models;
#endregion

namespace SF.Sqlite;

/// <summary>
/// Builds the entities of the model (schema, entities, properties, primary and unique keys) from a SQLite database,
/// the same way ModelUtils.PopulateEntitiesPropsAndKeys does from SQL Server.
/// </summary>
internal static class SqliteEntities
{
    /// <summary>
    /// Adds the schema with the selected tables (<paramref name="objectType"/> Entities) or views (Views) to the model.
    /// The objects left out go to <paramref name="notSupported"/> when it is given.
    /// </summary>
    //copied from ModelUtils.PopulateEntitiesPropsAndKeys (SF.Utils/ModelUtils.cs): keep the two in step
    public static void PopulateEntitiesPropsAndKeys(Model model, SqliteConnection connection, Dictionary<string, Dictionary<string, DbObject>> schemas, ModelObjectType objectType, List<string> notSupported)
    {
        var catName = "";
        var label = "";
        switch(objectType)
        {
            case ModelObjectType.Entities:
                catName = CategoryNames.Entities;
                label = "Tables";
                break;
            case ModelObjectType.Views:
                catName = CategoryNames.Views;
                label = "Views";
                break;
            default:
                throw new ArgumentException($"PopulateEntitiesPropsAndKeys does not support Object Type {objectType}");
        }

        var schemaNames = new string[schemas.Count];
        schemas.Keys.CopyTo(schemaNames, 0);
        var schemaCount = schemaNames.Length;
        var cat = model.Categories.GetByName(catName);
        var triggersBySchema = SqliteSchema.GetTriggers(connection);

        for(var s = 0; s < schemaCount; s++)
        {
            var schema = schemaNames[s];
            var dbObjects = schemas[schema];
            var schemaTriggers = triggersBySchema.ContainsKey(schema) ? triggersBySchema[schema] : new Dictionary<string, List<string>>(0);

            var dbObjectNames = new string[dbObjects.Count];
            dbObjects.Keys.CopyTo(dbObjectNames, 0);
            var count = dbObjectNames.Length;

            var propsDic = SqliteSchema.GetProperties(connection, dbObjectNames);
            var keysDic = SqliteSchema.GetKeys(connection, dbObjectNames);

            var newSchema = new Schema
            {
                Name = schema,
                Type = objectType,
            };

            switch(objectType)
            {
                case ModelObjectType.Entities:
                    newSchema.Entities = new EntityCollection();
                    break;
                case ModelObjectType.Views:
                    newSchema.Views = new EntityCollection();
                    break;
                default:
                    throw new ArgumentException($"PopulateEntitiesPropsAndKeys does not support Object Type {objectType}");
            }

            for(var i = 0; i < count; i++)
            {
                var tableObject = dbObjects[dbObjectNames[i]];

                var entity = new Entity
                {
                    SN = tableObject.Name,
                    HTr = schemaTriggers.ContainsKey(tableObject.Name) && schemaTriggers[tableObject.Name].Count > 0 ? YesOrNo.Yes : YesOrNo.No
                };

                if(entity.N == null)
                {
                    AddNotSupported(notSupported, label, schema, tableObject.Name, "the name cannot become a C# name");
                    continue;
                }

                if(propsDic.ContainsKey(entity.SN))
                {
                    var unsupported = FirstUnsupportedColumnName(propsDic[entity.SN]);
                    if(unsupported != null)
                    {
                        AddNotSupported(notSupported, label, schema, tableObject.Name, $"column '{unsupported.SN}' has characters that are not supported");
                        continue;
                    }

                    var invalid = FirstInvalidName(propsDic[entity.SN]);
                    if(invalid != null)
                    {
                        AddNotSupported(notSupported, label, schema, tableObject.Name, $"column '{invalid.SN}' cannot become a C# name");
                        continue;
                    }

                    entity.Ps = new PropertyCollection(entity);
                    var props = propsDic[entity.SN];
                    foreach(var p in props)
                    {
                        entity.Ps.Add(p);
                    }
                }

                if(keysDic.ContainsKey(entity.SN))
                {
                    var keys = keysDic[entity.SN];
                    var pkeys = keys[KeyTypes.PK];
                    var ukeys = keys[KeyTypes.UK];

                    PopulateEntityPK(entity, pkeys);
                    PopulateEntityUKs(entity, ukeys);
                }

                switch(objectType)
                {
                    case ModelObjectType.Entities:
                        newSchema.Entities.Add(entity);
                        break;
                    case ModelObjectType.Views:
                        newSchema.Views.Add(entity);
                        break;
                    default:
                        throw new ArgumentException($"PopulateEntitiesPropsAndKeys does not support Object Type {objectType}");
                }
            }

            cat.Schemas.Add(newSchema);
        }
    }

    //copied from ModelUtils.FirstUnsupportedColumnName (SF.Utils/ModelUtils.cs): keep the two in step
    private static Property FirstUnsupportedColumnName(List<Property> props)
    {
        if(props == null)
            return null;

        foreach(var p in props)
        {
            if(!NameRules.IsSupportedColumnName(p.SN))
                return p;
        }

        return null;
    }

    //copied from ModelUtils.FirstInvalidName (SF.Utils/ModelUtils.cs): keep the two in step
    private static Property FirstInvalidName(List<Property> props)
    {
        if(props == null)
            return null;

        foreach(var p in props)
        {
            if(p.N == null)
                return p;
        }

        return null;
    }

    //copied from ModelUtils.AddNotSupported (SF.Utils/ModelUtils.cs): keep the two in step
    private static void AddNotSupported(List<string> notSupported, string label, string schema, string name, string reason)
    {
        if(notSupported == null)
            return;

        notSupported.Add($"{label}: {schema}.{name} ({reason})");
    }

    //copied from ModelUtils.PopulateEntityUKs (SF.Utils/ModelUtils.cs): keep the two in step
    private static void PopulateEntityUKs(Entity entity, List<DbKey> ukeys)
    {
        if(!(ukeys?.Count > 0))
            return;

        if(entity.UKs == null)
            entity.UKs = new KeyCollection();

        foreach(var k in ukeys)
        {
            var uk = new Key
            {
                N = k.SN.Replace('-', '_').Replace(' ', '_'),
                Ps = new KeyPropertyCollection()
            };
            foreach(var kP in k.Ps)
            {
                uk.Ps.Add(new KeyProperty
                {
                    N = entity.Ps.GetByStoreName(kP.SN).N
                });
            }

            entity.UKs.Add(uk);
        }
    }

    //copied from ModelUtils.PopulateEntityPK (SF.Utils/ModelUtils.cs): keep the two in step
    private static void PopulateEntityPK(Entity entity, List<DbKey> pkeys)
    {
        if(!(pkeys?.Count > 0))
            return;

        var k = pkeys[0];
        var pk = new Key
        {
            N = k.SN.Replace('-', '_').Replace(' ', '_'),
            Ps = new KeyPropertyCollection()
        };

        foreach(var kP in k.Ps)
        {
            pk.Ps.Add(new KeyProperty
            {
                N = entity.Ps.GetByStoreName(kP.SN).N
            });
        }

        entity.PK = pk;
    }
}
