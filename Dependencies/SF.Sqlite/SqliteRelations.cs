#region Usings
using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using SF.Models;
#endregion

namespace SF.Sqlite;

/// <summary>
/// Adds the foreign keys, navigation properties and identity/computed flags to the model's entities, the same way
/// ModelUtils.PopulateForeignKeysAndNavProps and ModelUtils.ApplyIdentityComputedValues do from SQL Server.
/// </summary>
internal static class SqliteRelations
{
    /// <summary>
    /// Calls IdGenerator.Reset(), numbers the foreign keys in the order SqliteSchema.GetForeignKeys gives them, and adds
    /// the ones whose tables are in the model, with their navigation properties.
    /// </summary>
    //copied from ModelUtils.PopulateForeignKeysAndNavProps (SF.Utils/ModelUtils.cs): keep the two in step
    public static void PopulateForeignKeysAndNavProps(Model model, SqliteConnection connection, Dictionary<string, Dictionary<string, DbObject>> schemas)
    {
        var schemaNames = new string[schemas.Count];
        schemas.Keys.CopyTo(schemaNames, 0);
        var schemaCount = schemaNames.Length;
        var cat = model.Categories.GetByName(CategoryNames.Entities);
        var repeatedProps = new Dictionary<string, Dictionary<string, Dictionary<string, int>>>(schemaCount);
        IdGenerator.Reset();
        for(var s = 0; s < schemaCount; s++)
        {
            var schemaName = schemaNames[s];
            var tables = schemas[schemaName];

            var tableNames = new string[tables.Count];
            tables.Keys.CopyTo(tableNames, 0);

            //the list is sorted by foreign key name. every one is numbered before any is skipped, like StoreUtils.GetFKeys does
            var foreignKeys = SqliteSchema.GetForeignKeys(connection, tableNames);
            foreach(var foreignKey in foreignKeys)
                foreignKey.Id = IdGenerator.NextNumericID();

            var fkCount = foreignKeys.Count;
            if(fkCount < 1)
                continue;

            //check that the schema is present. otherwise skip
            if(!cat.Schemas.Contains(schemaName))
                continue;

            var childSchema = cat.Schemas.GetByName(schemaName);
            for(var i = 0; i < fkCount; i++)
            {
                var fk = foreignKeys[i];

                if(model.FKeys.Contains(fk.Id))
                    continue;

                //make sure that the child table is present (a table left out as not supported has no name or is not there)
                if(fk.CEn == null || fk.PEn == null || !childSchema.Entities.Contains(fk.CEn))
                    continue;

                //make sure the parent schema is present
                if(!cat.Schemas.Contains(fk.PSc))
                    continue;

                //get parent schema
                var parentSchema = cat.Schemas.GetByName(fk.PSc);

                //make sure that the parent table is present
                if(!parentSchema.Entities.Contains(fk.PEn))
                    continue;

                //get tables for both ends
                var parent = parentSchema.Entities.GetByName(fk.PEn);
                var child = childSchema.Entities.GetByName(fk.CEn);

                DetermineChildMultiplicity(fk, child);

                //initialize the repeated nav props dictionaries
                InitializeRepeatedNavPropForEntity(repeatedProps, parentSchema.Name, parent.N);
                InitializeRepeatedNavPropForEntity(repeatedProps, childSchema.Name, child.N);

                if(!IsFKSelfReferencing(childSchema, parentSchema, child, parent))
                {
                    //create navproperties on both entities
                    CreateNavPropertyOnEntity(repeatedProps[childSchema.Name][child.N], child, fk.Id, fk.PMu, fk.PEn, NavPropertyEnd.Parent);
                    CreateNavPropertyOnEntity(repeatedProps[parentSchema.Name][parent.N], parent, fk.Id, fk.CMu, fk.CEn, NavPropertyEnd.Child);
                }
                else
                {
                    //self referencing nav property. create only one.
                    CreateNavPropertyOnEntity(repeatedProps[childSchema.Name][child.N], child, fk.Id, fk.PMu, fk.PEn, NavPropertyEnd.Parent);
                }

                model.FKeys.Add(fk);
            }
        }
    }

    /// <summary>
    /// Marks the identity and computed columns of the model's entities.
    /// </summary>
    //copied from ModelUtils.ApplyIdentityComputedValues (SF.Utils/ModelUtils.cs): keep the two in step
    public static void ApplyIdentityComputedValues(Model model, SqliteConnection connection, Dictionary<string, Dictionary<string, DbObject>> schemas)
    {
        var schemaNames = new string[schemas.Count];
        schemas.Keys.CopyTo(schemaNames, 0);
        var schemaCount = schemaNames.Length;
        var cat = model.Categories.GetByName(CategoryNames.Entities);
        for(var s = 0; s < schemaCount; s++)
        {
            var schemaName = schemaNames[s];
            var schemaTables = schemas[schemaName];
            var schemaTableNames = new string[schemaTables.Count];
            schemaTables.Keys.CopyTo(schemaTableNames, 0);

            //the key is the table name. this has the list of columns that are computed or identity.
            var idenCompDic = SqliteSchema.GetIdentityComputedGeneratedColumns(connection, schemaTableNames);

            if(idenCompDic.Count < 1)
                continue;

            var tableNames = new string[idenCompDic.Count];
            idenCompDic.Keys.CopyTo(tableNames, 0);
            var tableCount = tableNames.Length;

            if(!cat.Schemas.Contains(schemaName))
                continue;

            var schema = cat.Schemas.GetByName(schemaName);
            for(var i = 0; i < tableCount; i++)
            {
                var tableName = tableNames[i];
                //entities are named from the cleaned table name (spaces, symbols...); look them up the same way
                var entityName = SF.Models.Utils.GenerateEntityName(tableName);

                //a table that was left out as not supported is not in the model
                if(entityName == null || !schema.Entities.Contains(entityName))
                    continue;

                var entity = schema.Entities.GetByName(entityName);
                var infoList = idenCompDic[tableName];

                foreach(var info in infoList)
                {
                    var hasIdentity = info.IsIdentity ? YesOrNo.Yes : YesOrNo.No;
                    var col = entity.Ps.GetByStoreName(info.Property);//info.Property is the column name in the database
                    col.Ide = hasIdentity;
                    col.IsComp = info.IsComputed ? YesOrNo.Yes : YesOrNo.No;
                    col.IsGen = info.IsGenerated ? YesOrNo.Yes : YesOrNo.No;

                    if(hasIdentity == YesOrNo.Yes)
                        entity.HId = YesOrNo.Yes;
                }
            }
        }
    }

    //copied from ModelUtils.DetermineChildMultiplicity (SF.Utils/ModelUtils.cs): keep the two in step
    private static void DetermineChildMultiplicity(FKey fk, Entity child)
    {
        //determine the multiplicity of the child.
        var multiplicitySingle = true;
        //first check if the primary key is involved in the FK
        //first check that he number of columns involved is the same in PK and the FK
        if(child.PK == null || child.PK.Ps == null || child.PK.Ps.Count != fk.FKParts.Count)
        {
            multiplicitySingle = false;
        }
        else
        {
            //now determine if all the columns in the FK child are present in the PK
            foreach(var part in fk.FKParts)
            {
                if(!child.PK.Ps.Contains(part.CCol))
                {
                    multiplicitySingle = false;
                    break;
                }
            }
        }
        //if the FK does NOT match the PK then check the Unique Keys
        if(!multiplicitySingle && child.UKs != null && child.UKs.Count > 0)
        {
            foreach(var key in child.UKs)
            {
                if(key.Ps == null || key.Ps.Count != fk.FKParts.Count)
                    continue;

                var matches = true;
                foreach(var part in fk.FKParts)
                {
                    if(!key.Ps.Contains(part.CCol))
                    {
                        matches = false;
                        break;
                    }
                }

                if(matches)
                {
                    multiplicitySingle = true;
                    break;
                }
            }
        }

        if(multiplicitySingle)
            fk.CMu = "1";//by default this is set to multiple. so it is only set to single if it is determined.
    }

    //copied from ModelUtils.IsFKSelfReferencing (SF.Utils/ModelUtils.cs): keep the two in step
    private static bool IsFKSelfReferencing(Schema childSchema, Schema parentSchema, Entity child, Entity parent)
    {
        return string.CompareOrdinal(childSchema.Name, parentSchema.Name) == 0 && string.CompareOrdinal(child.N, parent.N) == 0;
    }

    //copied from ModelUtils.CreateNavPropertyOnEntity (SF.Utils/ModelUtils.cs): keep the two in step
    private static void CreateNavPropertyOnEntity(Dictionary<string, int> repeatedProps, Entity ent, int fkId, string multi, string otherEnt, NavPropertyEnd end)
    {
        if(ent.NPs == null)
            ent.NPs = new NavPropertyCollection();

        var np = new NavProperty
        {
            FKId = fkId,
            Mul = multi,
            N = multi[0] == '1' ? otherEnt : Inflector.Pluralize(otherEnt),
            End = end,
        };

        //make the prop name unique.
        //because there can be multiple foreign keys pointing to the same table.
        //also if the property is named the same as the entity
        //also the nav property could end up with the same name of a simple property
        if(ent.NPs.Contains(np.N) || string.CompareOrdinal(np.N, ent.N) == 0 || (ent.Ps?.Count > 0 && ent.Ps.Contains(np.N)))
        {
            if(!repeatedProps.ContainsKey(np.N))
                repeatedProps.Add(np.N, 1);
            else
                repeatedProps[np.N]++;

            np.N += repeatedProps[np.N].ToString();
        }

        ent.NPs.Add(np);
    }

    //copied from ModelUtils.InitializeRepeatedNavPropForEntity (SF.Utils/ModelUtils.cs): keep the two in step
    private static void InitializeRepeatedNavPropForEntity(Dictionary<string, Dictionary<string, Dictionary<string, int>>> repeatedProps, string schemaName, string entName)
    {
        if(!repeatedProps.ContainsKey(schemaName))
        {
            repeatedProps.Add(schemaName, new Dictionary<string, Dictionary<string, int>>
            {
               { entName, new Dictionary<string, int>() },
            });
        }
        else if(!repeatedProps[schemaName].ContainsKey(entName))
        {
            repeatedProps[schemaName].Add(entName, new Dictionary<string, int>());
        }
    }
}
