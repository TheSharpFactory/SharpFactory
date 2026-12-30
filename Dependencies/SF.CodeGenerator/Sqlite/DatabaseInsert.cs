/*SFF*/
/************************************************
This class has been generated dynamically.
Any changes you make here will be overwritten.
************************************************/

#region Usings
using SF.Query;
using Microsoft.Data.Sqlite;
using SqlConnection = Microsoft.Data.Sqlite.SqliteConnection;
using SqlCommand = Microsoft.Data.Sqlite.SqliteCommand;
using SqlDataReader = Microsoft.Data.Sqlite.SqliteDataReader;
using SqlParameter = Microsoft.Data.Sqlite.SqliteParameter;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading.Tasks;
#endregion

namespace SF.Repository.Common;

public static partial class Database
{
    internal static void Insert(EntityQuery entityQuery, Action<SqlDataReader> materializer)
    {
        if(entityQuery.Where != null && entityQuery.Where.Count > 0)
            InsertQuery.Execute(entityQuery.ModelId, entityQuery.EntityId, entityQuery.Changes, entityQuery.Where, materializer);
        else
            InsertQuery.Execute(entityQuery.ModelId, entityQuery.EntityId, entityQuery.Changes, materializer);
    }
    internal static Task<bool> InsertAsync(EntityQuery entityQuery, Action<SqlDataReader> materializer)
    {
        if(entityQuery.Where != null && entityQuery.Where.Count > 0)
            return InsertQuery.ExecuteAsync(entityQuery.ModelId, entityQuery.EntityId, entityQuery.Changes, entityQuery.Where, materializer);
        else
            return InsertQuery.ExecuteAsync(entityQuery.ModelId, entityQuery.EntityId, entityQuery.Changes, materializer);
    }

    internal static void Insert(List<EntityQuery> entityQueries, Action<SqlDataReader, int> materializer)
    {
        var entityInfo = RepoLookup.Entities[entityQueries[0].EntityId];
        var queries = new string[entityQueries.Count];
        var param = new SqlParameter[entityQueries.Count][];

        for(var i = 0; i < queries.Length; i++)
            queries[i] = InsertQuery.ComposeRow(entityQueries[i], param, i);

        SqlExecute.WriteReaders(entityQueries[0].ModelId, entityInfo.DbFQName, queries, param, materializer);
    }
    internal static Task<bool> InsertAsync(List<EntityQuery> entityQueries, Action<SqlDataReader, int> materializer)
    {
        var entityInfo = RepoLookup.Entities[entityQueries[0].EntityId];
        var queries = new string[entityQueries.Count];
        var param = new SqlParameter[entityQueries.Count][];

        for(var i = 0; i < queries.Length; i++)
            queries[i] = InsertQuery.ComposeRow(entityQueries[i], param, i);

        return SqlExecute.WriteReadersAsync(entityQueries[0].ModelId, entityInfo.DbFQName, queries, param, materializer);
    }

    private static class InsertQuery
    {
        //the same statement and parameters Execute builds for one row
        internal static string ComposeRow(EntityQuery entityQuery, SqlParameter[][] param, int index)
        {
            var entityInfo = RepoLookup.Entities[entityQuery.EntityId];
            var valuesToSet = entityQuery.Changes;
            var keys = entityQuery.Where;
            var valToSetParam = Parameters.ComposeForInsert(entityInfo, valuesToSet);

            if(keys != null && keys.Count > 0)
            {
                param[index] = valToSetParam;
                return Compose(entityInfo, valuesToSet, keys);
            }

            var paramNames = new HashSet<string>();
            var paramList = new List<SqlParameter>(valToSetParam.Length);

            for(var i = 0; i < valToSetParam.Length; i++)
            {
                if(paramNames.Contains(valToSetParam[i].ParameterName))
                    continue;

                paramNames.Add(valToSetParam[i].ParameterName);
                paramList.Add(valToSetParam[i]);
            }

            param[index] = paramList.ToArray();
            return Compose(entityInfo, valuesToSet);
        }
        internal static void Execute(int modelId, int entityId, List<IQueryFilter> valuesToSet, Action<SqlDataReader> materializer)
        {
            var entityInfo = RepoLookup.Entities[entityId];
            var query = Compose(entityInfo, valuesToSet);
            var valToSetParam = Parameters.ComposeForInsert(entityInfo, valuesToSet);
            var paramNames = new HashSet<string>();
            var paramList = new List<SqlParameter>(valToSetParam.Length);

            for(var i = 0; i < valToSetParam.Length; i++)
            {
                if(paramNames.Contains(valToSetParam[i].ParameterName))
                    continue;

                paramNames.Add(valToSetParam[i].ParameterName);
                paramList.Add(valToSetParam[i]);
            }

            SqlExecute.WriteReader(modelId, entityInfo.DbFQName, query, paramList.ToArray(), materializer, FinishBehavior.Cancel);
        }
        internal static void Execute(int modelId, int entityId, List<IQueryFilter> valuesToSet, List<IQueryFilter> keys, Action<SqlDataReader> materializer)
        {
            var entityInfo = RepoLookup.Entities[entityId];
            var query = Compose(entityInfo, valuesToSet, keys);
            var valToSetParam = Parameters.ComposeForInsert(entityInfo, valuesToSet);

            var paramList = new List<SqlParameter>(valToSetParam.Length);

            for(var i = 0; i < valToSetParam.Length; i++)
            {
                paramList.Add(valToSetParam[i]);
            }

            SqlExecute.WriteReader(modelId, entityInfo.DbFQName, query, paramList.ToArray(), materializer, FinishBehavior.Cancel);

        }

        internal static async Task<bool> ExecuteAsync(int modelId, int entityId, List<IQueryFilter> valuesToSet, Action<SqlDataReader> materializer)
        {
            var entityInfo = RepoLookup.Entities[entityId];
            var query = Compose(entityInfo, valuesToSet);
            var valToSetParam = Parameters.ComposeForInsert(entityInfo, valuesToSet);
            var paramNames = new HashSet<string>();
            var paramList = new List<SqlParameter>(valToSetParam.Length);

            for(var i = 0; i < valToSetParam.Length; i++)
            {
                if(paramNames.Contains(valToSetParam[i].ParameterName))
                    continue;

                paramNames.Add(valToSetParam[i].ParameterName);
                paramList.Add(valToSetParam[i]);
            }

            return await SqlExecute.WriteReaderAsync(modelId, entityInfo.DbFQName, query, paramList.ToArray(), materializer, FinishBehavior.Cancel);
        }
        internal static async Task<bool> ExecuteAsync(int modelId, int entityId, List<IQueryFilter> valuesToSet, List<IQueryFilter> keys, Action<SqlDataReader> materializer)
        {
            var entityInfo = RepoLookup.Entities[entityId];
            var query = Compose(entityInfo, valuesToSet, keys);
            var valToSetParam = Parameters.ComposeForInsert(entityInfo, valuesToSet);

            var paramList = new List<SqlParameter>(valToSetParam.Length);

            for(var i = 0; i < valToSetParam.Length; i++)
            {
                paramList.Add(valToSetParam[i]);
            }

            return await SqlExecute.WriteReaderAsync(modelId, entityInfo.DbFQName, query, paramList.ToArray(), materializer, FinishBehavior.Cancel);
        }

        private const string _insertReturning = " RETURNING ";
        private static readonly SpanAction<char, StatementText> _writeInsertReturning = WriteInsertReturningInto;

        /// <summary>
        /// INSERT INTO table(columns) VALUES(params) RETURNING all columns; DEFAULT VALUES when no column is set.
        /// </summary>
        private static string Compose(EntityInfo entityInfo, List<IQueryFilter> valuesToSet)
        {//query filters serve the purpose of defining which fields will be assigned a value.
            var text = new StatementText(entityInfo, 0, null, null, null, null, false, valuesToSet, null);
            var measure = SqlText.Measuring();
            WriteInsertReturning(ref measure, text);
            return string.Create(measure.Length, text, _writeInsertReturning);
        }

        /// <summary>
        /// The same statement as without keys: RETURNING also sees the row of a table with triggers.
        /// </summary>
        private static string Compose(EntityInfo entityInfo, List<IQueryFilter> valuesToSet, List<IQueryFilter> keys)
        {
            return Compose(entityInfo, valuesToSet);
        }

        private static void WriteInsertReturningInto(Span<char> buffer, StatementText text)
        {
            var w = SqlText.Writing(buffer);
            WriteInsertReturning(ref w, text);
            w.CheckComplete();
        }

        private static void WriteInsertReturning(ref SqlText w, in StatementText text)
        {
            var entityInfo = text.EntityInfo;
            w.Append(_insert);
            w.Append(entityInfo.DbFQName);
            if(string.IsNullOrWhiteSpace(entityInfo.InsertProjection) || !(text.Values?.Count > 0))
            {
                w.Append(" DEFAULT VALUES");
            }
            else
            {
                w.Append('(');
                w.Append(entityInfo.InsertProjection);
                w.Append(')');
                WriteValues(ref w, text.Values, entityInfo);
            }

            w.Append(_insertReturning);
            WriteInsertReturningColumns(ref w, entityInfo);
        }

        /// <summary>
        /// The columns in the order of the select projection, which is the order the materializer reads.
        /// </summary>
        private static void WriteInsertReturningColumns(ref SqlText w, EntityInfo entityInfo)
        {
            //by key, 0 to Count - 1: the keys are the property enum's values, in column order (a FrozenDictionary
            //does not define the order it enumerates in)
            var props = entityInfo.Props;
            for(var i = 0; i < props.Count; i++)
            {
                var prop = props[i];
                if(i > 0)
                    w.Append(',');

                w.Append(prop.Column);
            }
        }

        /// <summary>
        /// " VALUES(@a,@b) " when there are values to set; nothing otherwise.
        /// </summary>
        private static void WriteValues(ref SqlText w, List<IQueryFilter> valuesToSet, EntityInfo entityInfo)
        {
            if(!(valuesToSet?.Count > 0))
                return;

            w.Append(" VALUES(");
            var count = valuesToSet.Count;
            for(var i = 0; i < count; i++)
            {
                if(i > 0)
                    w.Append(',');

                w.Append(entityInfo.Props[valuesToSet[i].PropertyId].ParamName);
            }

            w.Append(") ");
        }
    }
}