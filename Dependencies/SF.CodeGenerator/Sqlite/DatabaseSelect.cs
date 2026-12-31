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
using System.Data;
using System.Globalization;
using System.Threading.Tasks;
#endregion

namespace SF.Repository.Common;

public static partial class Database
{
    internal static void Select(EntityQuery entityQuery, Action<SqlDataReader> materializer)
    {
        SelectQuery.Execute(entityQuery.ModelId, entityQuery.EntityId, entityQuery.Top, entityQuery.Where, entityQuery.Sort, entityQuery.Pagination, entityQuery.NavProps, materializer);
    }
    internal static Task<bool> SelectAsync(EntityQuery entityQuery, Action<SqlDataReader> materializer)
    {
        return SelectQuery.ExecuteAsync(entityQuery.ModelId, entityQuery.EntityId, entityQuery.Top, entityQuery.Where, entityQuery.Sort, entityQuery.Pagination, entityQuery.NavProps, materializer);
    }

    /// <summary>
    /// Writes SELECT statements. Each statement is measured, then written once into its final string
    /// (string.Create): the text is the same, character for character, as when it was built from pieces.
    /// </summary>
    private static partial class SelectQuery
    {
        private static readonly SpanAction<char, StatementText> _writeSelect = WriteSelectInto;
        private static readonly SpanAction<char, StatementText> _writeWhere = WriteWhereInto;
        private static readonly SpanAction<char, StatementText> _writeOrderBy = WriteOrderByInto;
        private static readonly SpanAction<char, NavPropText> _writeNavProp = WriteNavPropInto;
        private static readonly SpanAction<char, string[]> _writeStatements = WriteStatementsInto;

        private static readonly string _selectLimit = " LIMIT ";
        private static readonly string _selectOffset = " OFFSET ";
        private static readonly string _selectCountOver = ",COUNT(*) OVER() AS ";

        internal static void Execute(int modelId, int entityId, int topCount, List<IQueryFilter> queryFilters, List<ISortFilter> sortFilters, IPaginationSettings paginationSettings, List<NavPropertyInfo> navProps, Action<SqlDataReader> materializer)
        {
            var entityInfo = RepoLookup.Entities[entityId];

            var query = Compose(topCount, entityInfo, queryFilters, sortFilters, paginationSettings, navProps);

            var param = Parameters.Compose(entityInfo, queryFilters, paginationSettings);

            SqlExecute.Reader(modelId, entityInfo.DbFQName, query, param, materializer, FinishBehavior.Cancel);
        }
        internal static Task<bool> ExecuteAsync(int modelId, int entityId, int topCount, List<IQueryFilter> queryFilters, List<ISortFilter> sortFilters, IPaginationSettings paginationSettings, List<NavPropertyInfo> navProps, Action<SqlDataReader> materializer)
        {
            var entityInfo = RepoLookup.Entities[entityId];

            var query = Compose(topCount, entityInfo, queryFilters, sortFilters, paginationSettings, navProps);

            var param = Parameters.Compose(entityInfo, queryFilters, paginationSettings);

            return SqlExecute.ReaderAsync(modelId, entityInfo.DbFQName, query, param, materializer, FinishBehavior.Cancel);
        }

        internal static string Compose(int topCount, EntityInfo entityInfo, List<IQueryFilter> queryFilters, List<ISortFilter> sortFilters, IPaginationSettings paginationSettings, List<NavPropertyInfo> navProps, string paramSuffix = "")
        {
            if(!(navProps?.Count > 0))
            {
                var text = new StatementText(entityInfo, topCount, queryFilters, sortFilters, paginationSettings, paramSuffix, false, null, null);

                //measuring writes the WHERE and the ORDER BY first, so their errors come before the paging one, as always
                var measure = SqlText.Measuring();
                WriteSelect(ref measure, text);
                CheckPaging(sortFilters, paginationSettings);

                return string.Create(measure.Length, text, _writeSelect);
            }

            //each nav prop's statement repeats parts of the main one: those parts are built once, and the main statement from them
            var where = GenerateWhereClause(queryFilters, entityInfo, false, paramSuffix);
            var orderBy = GenerateOrderByClause(sortFilters, entityInfo);
            CheckPaging(sortFilters, paginationSettings);
            //LIMIT comes after the ORDER BY; paging replaces it
            var top = topCount > 0 && paginationSettings == null ? string.Concat(_selectLimit, topCount.ToString(CultureInfo.InvariantCulture)) : string.Empty;
            var pagination = paginationSettings != null ? string.Concat(_selectLimit, _fetchCountParam, _selectOffset, _offsetCountParam) : string.Empty;
            var totalCount = paginationSettings != null ? string.Concat(_selectCountOver, TotalRowCountParam) : string.Empty;
            var selectForNavProp = string.Concat(_select, entityInfo.Projection, _from, entityInfo.AsAlias);
            var predicateSuffix = string.Concat(orderBy, pagination, top);
            var predicateSuffixForParentNavProperty = pagination.Length > 0 ? predicateSuffix : top;
            var topOrPagingEnabled = top.Length > 0 || pagination.Length > 0;

            var statements = new string[1 + CountNavProps(navProps)];
            statements[0] = string.Concat(_select, entityInfo.Projection, totalCount, _from, entityInfo.AsAlias, where.Length > 0 ? _where : string.Empty, where, predicateSuffix);
            var index = 1;
            ComposeNavProps(statements, ref index, entityInfo, entityInfo.Alias, 1, paginationSettings, navProps, selectForNavProp, where, predicateSuffix, predicateSuffixForParentNavProperty, topOrPagingEnabled, false);

            return JoinStatements(statements);
        }

        internal static string GenerateWhereClause(List<IQueryFilter> queryFilters, EntityInfo entityInfo, bool useColumnName = false, string paramSuffix = "")
        {
            if(!(queryFilters?.Count > 0))
                return string.Empty;

            var text = new StatementText(entityInfo, 0, queryFilters, null, null, paramSuffix, useColumnName, null, null);
            var measure = SqlText.Measuring();
            WriteWhere(ref measure, text.Where, text.EntityInfo, text.UseColumnName, text.ParamSuffix);
            return string.Create(measure.Length, text, _writeWhere);
        }

        private static string GenerateOrderByClause(List<ISortFilter> sortFilters, EntityInfo entityInfo)
        {
            if(!(sortFilters?.Count > 0))
                return string.Empty;

            var text = new StatementText(entityInfo, 0, null, sortFilters, null, null, false, null, null);
            var measure = SqlText.Measuring();
            WriteOrderBy(ref measure, sortFilters, entityInfo);
            return string.Create(measure.Length, text, _writeOrderBy);
        }

        private static void CheckPaging(List<ISortFilter> sortFilters, IPaginationSettings paginationSettings)
        {
            //TODO: Get the TOTAL ROWS when using paging using something other than count over.
            //This link contains good way of doing it.Look for James Moberg's answer:http://stackoverflow.com/questions/12352471/getting-total-row-count-from-offset-fetch-next
            if(paginationSettings != null && !(sortFilters?.Count > 0))
                throw new InvalidOperationException("Pagination is not allowed when no sorting criteria is present.");
        }

        #region The main statement
        private static void WriteSelectInto(Span<char> buffer, StatementText text)
        {
            var w = SqlText.Writing(buffer);
            WriteSelect(ref w, text);
            w.CheckComplete();
        }

        /// <summary>
        /// SELECT projection[,total count] FROM table AS alias[ WHERE ...][ ORDER BY ...][ LIMIT n][ LIMIT ... OFFSET ...]
        /// </summary>
        internal static void WriteSelect(ref SqlText w, in StatementText text)
        {
            var entityInfo = text.EntityInfo;
            var paging = text.Pagination != null;

            w.Append(_select);
            w.Append(entityInfo.Projection);
            if(paging)
            {
                w.Append(_selectCountOver);
                w.Append(TotalRowCountParam);
            }

            w.Append(_from);
            w.Append(entityInfo.AsAlias);

            if(text.Where?.Count > 0)
            {
                w.Append(_where);
                WriteWhere(ref w, text.Where, entityInfo, false, text.ParamSuffix);
            }

            WriteOrderBy(ref w, text.Sort, entityInfo);
            if(paging)
            {
                w.Append(_selectLimit);
                w.Append(_fetchCountParam);
                w.Append(_selectOffset);
                w.Append(_offsetCountParam);
            }
            else if(text.TopCount > 0)
            {
                w.Append(_selectLimit);
                w.AppendNumber(text.TopCount);
            }
        }
        #endregion

        #region ORDER BY
        private static void WriteOrderByInto(Span<char> buffer, StatementText text)
        {
            var w = SqlText.Writing(buffer);
            WriteOrderBy(ref w, text.Sort, text.EntityInfo);
            w.CheckComplete();
        }

        private static void WriteOrderBy(ref SqlText w, List<ISortFilter> sortFilters, EntityInfo entityInfo)
        {
            if(!(sortFilters?.Count > 0))
                return;

            var count = sortFilters.Count;
            for(var i = 0; i < count; i++)
            {
                var filter = sortFilters[i];
                w.Append(i == 0 ? _orderBy : ", ");
                w.Append(entityInfo.Props[filter.PropertyId].Alias);
                w.Append(GenerateSortDirection(filter.SortDirection));
            }
        }

        private static string GenerateSortDirection(SortDirection dir)
        {
            switch(dir)
            {
                case SortDirection.Ascending:
                    return _asc;
                case SortDirection.Descending:
                    return _desc;
                default:
                    throw new NotSupportedException($"SortDirection {dir} is not supported.");
            }
        }
        #endregion

        #region Nav props
        /// <summary>
        /// What one nav prop's statement is written from.
        /// </summary>
        private readonly struct NavPropText
        {
            public NavPropText(EntityInfo entityInfo, string ownerAlias, NavPropertyInfo navProp, string alias, bool paging, string select, string where, string predicateSuffix, bool topOrPagingEnabled, bool ownerIsParent)
            {
                EntityInfo = entityInfo;
                OwnerAlias = ownerAlias;
                NavProp = navProp;
                Alias = alias;
                Paging = paging;
                Select = select;
                Where = where;
                PredicateSuffix = predicateSuffix;
                TopOrPagingEnabled = topOrPagingEnabled;
                OwnerIsParent = ownerIsParent;
            }

            public EntityInfo EntityInfo { get; }
            /// <summary>
            /// The owner's alias in the statement this one is built on: its own alias, unless that table was already in the statement.
            /// </summary>
            public string OwnerAlias { get; }
            public NavPropertyInfo NavProp { get; }
            /// <summary>
            /// The nav prop table's alias: its own, unless that table is already in the statement this one is built on.
            /// </summary>
            public string Alias { get; }
            public bool Paging { get; }
            public string Select { get; }
            public string Where { get; }
            public string PredicateSuffix { get; }
            public bool TopOrPagingEnabled { get; }
            public bool OwnerIsParent { get; }
        }

        private static int CountNavProps(List<NavPropertyInfo> navProps)
        {
            if(!(navProps?.Count > 0))
                return 0;

            var count = 0;
            foreach(var navProp in navProps)
                count += 1 + CountNavProps(navProp.NavProps);

            return count;
        }

        private static void ComposeNavProps(string[] statements, ref int index, EntityInfo entityInfo, string ownerAlias, int depth, IPaginationSettings paginationSettings, List<NavPropertyInfo> navProps, string selectForNavProp, string where, string predicateSuffix, string predicateSuffixForParentNavProperty, bool topOrPagingEnabled, bool ownerIsParent)
        {
            if(!(navProps?.Count > 0))
                return;

            foreach(var navProp in navProps)
            {
                var suffix = navProp.IsParent ? predicateSuffixForParentNavProperty : predicateSuffix;
                var subEntity = RepoLookup.Entities[navProp.EntityId];
                var alias = subEntity.Alias;
                //a table already in the statement (a self-referencing foreign key, or a chain back to a table) gets an alias of its own: [D] becomes [D_1], [D_2] one level down
                if(selectForNavProp.Contains(subEntity.AsAlias, StringComparison.Ordinal))
                    alias = string.Concat(alias.Substring(0, alias.Length - 1), "_", depth.ToString(CultureInfo.InvariantCulture), "]");

                var text = new NavPropText(entityInfo, ownerAlias, navProp, alias, paginationSettings != null, selectForNavProp, where, suffix, topOrPagingEnabled, ownerIsParent);
                var measure = SqlText.Measuring();
                WriteNavProp(ref measure, text);
                var navPropSelect = string.Create(measure.Length, text, _writeNavProp);

                statements[index++] = navPropSelect;

                //the levels below wrap this statement, which already holds the main select with its ORDER BY, LIMIT and paging:
                //repeating the ORDER BY there is wasted work, and a second OFFSET returns the wrong rows.
                //the WHERE names the main table's alias, which only the next level down can see: deeper, it is inside a subquery
                ComposeNavProps(statements, ref index, subEntity, alias, depth + 1, paginationSettings, navProp.NavProps, navPropSelect, depth == 1 ? where : string.Empty, string.Empty, string.Empty, false, navProp.IsParent);
            }
        }

        private static void WriteNavPropInto(Span<char> buffer, NavPropText text)
        {
            var w = SqlText.Writing(buffer);
            WriteNavProp(ref w, text);
            w.CheckComplete();
        }

        private static void WriteNavProp(ref SqlText w, in NavPropText text)
        {
            var entityInfo = text.EntityInfo;
            var otherEntityInfo = RepoLookup.Entities[text.NavProp.EntityId];

            w.Append(_select);
            if(text.Alias == otherEntityInfo.Alias)
            {
                w.Append(otherEntityInfo.Projection);
                w.Append(_from);
                w.Append(otherEntityInfo.AsAlias);
            }
            else
            {
                WriteProjection(ref w, otherEntityInfo, text.Alias);
                w.Append(_from);
                w.Append(otherEntityInfo.DbFQName);
                w.Append(_as);
                w.Append(text.Alias);
            }

            if(text.NavProp.IsParent && !text.Paging)
            {
                //SELECT ... WHERE EXISTS(select WHERE (predicate) AND (where) suffix)
                w.Append(_whereExists);
                w.Append('(');
                w.Append(text.Select);
                w.Append(text.OwnerIsParent ? _and : _where);
                w.Append('(');
                WriteNavPredicate(ref w, entityInfo, otherEntityInfo, text);
                w.Append(')');
                if(!string.IsNullOrWhiteSpace(text.Where) && !text.OwnerIsParent)
                {
                    w.Append(_and);
                    w.Append('(');
                    w.Append(text.Where);
                    w.Append(')');
                }

                w.Append(text.PredicateSuffix);
                w.Append(')');
                return;
            }

            if(text.NavProp.IsParent)
            {
                //this is a way to get nav props correct when using pagination
                //    INNER JOIN(
                //    SELECT DISTINCT [x].*
                //    FROM(
                //      //the main select goes here
                //    ) AS[x]
                //) AS[D3] ON nav prop predicate goes here
                w.Append(_innerJoin);
                w.Append('(');
                w.Append(_select);
                w.Append(_distinct);
                w.Append("[x].*");
                w.Append(_from);
                w.Append('(');
                w.Append(text.Select);
                if(!string.IsNullOrWhiteSpace(text.Where))
                {
                    w.Append(_where);
                    w.Append('(');
                    w.Append(text.Where);
                    w.Append(')');
                }

                w.Append(text.PredicateSuffix);
                w.Append(") AS [x]) AS ");
                w.Append(text.OwnerAlias);
                w.Append(" ON ");
                WriteNavPredicate(ref w, entityInfo, otherEntityInfo, text);
                return;
            }

            //a child: INNER JOIN (the main select) AS alias ON predicate
            w.Append(_innerJoin);
            w.Append('(');
            w.Append(text.Select);
            if(!text.OwnerIsParent && text.Where.Length > 0)
            {
                w.Append(_where);
                w.Append(text.Where);
            }

            if(text.TopOrPagingEnabled)
                w.Append(text.PredicateSuffix);

            w.Append(')');
            w.Append(_as);
            w.Append(text.OwnerAlias);
            w.Append(_on);
            WriteNavPredicate(ref w, entityInfo, otherEntityInfo, text);
        }

        /// <summary>
        /// alias.column = other alias.column[ AND ...] for each pair of the foreign key
        /// </summary>
        private static void WriteNavPredicate(ref SqlText w, EntityInfo entityInfo, EntityInfo otherEntityInfo, in NavPropText text)
        {
            var navProp = text.NavProp;
            var predicateCount = navProp.Predicate.Count;
            for(var i = 0; i < predicateCount; i++)
            {
                if(i > 0)
                    w.Append(_and);

                WriteColumn(ref w, entityInfo, entityInfo.Props[navProp.Predicate[i].PropId], text.OwnerAlias);
                w.Append(_equals);
                WriteColumn(ref w, otherEntityInfo, otherEntityInfo.Props[navProp.Predicate[i].OtherPropId], text.Alias);
            }
        }

        /// <summary>
        /// alias.column: the column's own alias text, unless the table has another alias in this statement
        /// </summary>
        private static void WriteColumn(ref SqlText w, EntityInfo entityInfo, PropertyInfo prop, string alias)
        {
            if(alias == entityInfo.Alias)
            {
                w.Append(prop.Alias);
                return;
            }

            w.Append(alias);
            w.Append('.');
            w.Append(prop.Column);
        }

        /// <summary>
        /// The table's projection with another alias: the columns are in the same order as its own projection.
        /// </summary>
        private static void WriteProjection(ref SqlText w, EntityInfo entityInfo, string alias)
        {
            //by key, 0 to Count - 1: the keys are the property enum's values, in column order (a FrozenDictionary
            //does not define the order it enumerates in)
            var props = entityInfo.Props;
            for(var i = 0; i < props.Count; i++)
            {
                var prop = props[i];
                if(i > 0)
                    w.Append(',');

                w.Append(alias);
                w.Append('.');
                w.Append(prop.Column);
            }
        }

        /// <summary>
        /// The main statement and the nav props' statements, each after a semicolon and a new line.
        /// </summary>
        private static string JoinStatements(string[] statements)
        {
            var separator = 1 + Environment.NewLine.Length;
            var length = 0;
            for(var i = 0; i < statements.Length; i++)
                length += statements[i].Length + (i > 0 ? separator : 0);

            return string.Create(length, statements, _writeStatements);
        }

        private static void WriteStatementsInto(Span<char> buffer, string[] statements)
        {
            var w = SqlText.Writing(buffer);
            for(var i = 0; i < statements.Length; i++)
            {
                if(i > 0)
                {
                    w.Append(';');
                    w.Append(Environment.NewLine);
                }

                w.Append(statements[i]);
            }

            w.CheckComplete();
        }
        #endregion
    }
}
