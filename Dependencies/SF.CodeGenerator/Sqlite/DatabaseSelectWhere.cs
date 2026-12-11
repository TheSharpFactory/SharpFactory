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
    //the WHERE part of SelectQuery (DatabaseSelect.cs), in a file of its own
    private static partial class SelectQuery
    {
        #region WHERE
        private static void WriteWhereInto(Span<char> buffer, StatementText text)
        {
            var w = SqlText.Writing(buffer);
            WriteWhere(ref w, text.Where, text.EntityInfo, text.UseColumnName, text.ParamSuffix);
            w.CheckComplete();
        }

        internal static void WriteWhere(ref SqlText w, List<IQueryFilter> queryFilters, EntityInfo entityInfo, bool useColumnName, string paramSuffix)
        {
            if(!(queryFilters?.Count > 0))
                return;

            var count = queryFilters.Count;
            for(var i = 0; i < count; i++)
            {
                var filter = queryFilters[i];
                if(i > 0)
                    w.Append(GenerateOperator(filter.Operator));

                WriteCondition(ref w, filter, entityInfo.Props[filter.PropertyId], i, useColumnName, paramSuffix);
            }
        }

        private static string GenerateOperator(FilterOperators op)
        {
            switch(op)
            {
                case FilterOperators.And:
                    return _and;
                case FilterOperators.Or:
                    return _or;
                default:
                    throw new NotSupportedException($"Operator {op} is not supported");
            }
        }

        private static void WriteCondition(ref SqlText w, IQueryFilter filter, PropertyInfo prop, int paramOrdinal, bool useColumnName, string paramSuffix)
        {//Comparisson operators: https://msdn.microsoft.com/en-us/library/ms188074.aspx
            var colAlias = useColumnName ? prop.Column : prop.Alias;

            w.Append('(', filter.StartExpressions);
            if(filter.HasValue)
            {
                if(!filter.IsArray || prop.SqlType == SqlDbType.Timestamp)
                    WriteConditionNormal(ref w, colAlias, filter, paramOrdinal, prop, paramSuffix);
                else
                    WriteConditionWhenIsArray(ref w, colAlias, filter, prop);
            }
            else
            {
                WriteConditionWhenNull(ref w, colAlias, filter);
            }

            w.Append(')', filter.EndExpressions);
        }

        /// <summary>
        /// The parameter's name: the property's, the suffix, then the filter's position.
        /// </summary>
        private static void WriteParam(ref SqlText w, PropertyInfo prop, string paramSuffix, int paramOrdinal)
        {
            w.Append(prop.ParamName);
            w.Append(paramSuffix);
            w.AppendNumber(paramOrdinal);
        }

        private const int _whereKindNone = 0;
        private const int _whereKindDate = 1;
        private const int _whereKindDateTime = 2;
        private static readonly string _whereDateOpen = "date(";
        private static readonly string _whereJulianOpen = "julianday(";
        private static readonly string _whereConcat = " || ";
        private static readonly string _wherePercent = "'%'";
        private static readonly string _whereSubstr = "substr(";
        private static readonly string _whereLength = "length(";
        private static readonly string _whereNoCase = " COLLATE NOCASE";
        private static readonly string _whereStrftime = "CAST(strftime('%";

        /// <summary>
        /// How a column is compared as a date: SQLite has no date type, so the text is read with date() or julianday().
        /// </summary>
        private static int GetWhereDateKind(PropertyInfo prop)
        {
            switch(prop.SqlType)
            {
                case SqlDbType.Date:
                    return _whereKindDate;
                case SqlDbType.DateTime:
                case SqlDbType.DateTime2:
                case SqlDbType.SmallDateTime:
                case SqlDbType.DateTimeOffset:
                    return _whereKindDateTime;
                default:
                    return _whereKindNone;
            }
        }

        /// <summary>
        /// date( or julianday( : the caller writes the value and the closing parenthesis.
        /// </summary>
        private static void WriteWhereDateFunction(ref SqlText w, int kind)
        {
            w.Append(kind == _whereKindDate ? _whereDateOpen : _whereJulianOpen);
        }

        /// <summary>
        /// ({column}{op}{param}); for date columns ({fn}({column}){op}{fn}({param})) with fn date or julianday
        /// </summary>
        private static void WriteCompare(ref SqlText w, string colAlias, string op, PropertyInfo prop, string paramSuffix, int paramOrdinal)
        {
            var kind = GetWhereDateKind(prop);
            w.Append('(');
            if(kind == _whereKindNone)
            {
                w.Append(colAlias);
                w.Append(op);
                WriteParam(ref w, prop, paramSuffix, paramOrdinal);
            }
            else
            {
                WriteWhereDateFunction(ref w, kind);
                w.Append(colAlias);
                w.Append(')');
                w.Append(op);
                WriteWhereDateFunction(ref w, kind);
                WriteParam(ref w, prop, paramSuffix, paramOrdinal);
                w.Append(')');
            }

            w.Append(')');
        }

        /// <summary>
        /// (CAST(strftime('%{part}', {column}) AS INTEGER){op}{param}) for YEAR (Y), MONTH (m) and DAY (d)
        /// </summary>
        private static void WriteDatePart(ref SqlText w, string part, string colAlias, string op, PropertyInfo prop, string paramSuffix, int paramOrdinal)
        {
            w.Append('(');
            w.Append(_whereStrftime);
            w.Append(part);
            w.Append("', ");
            w.Append(colAlias);
            w.Append(") AS INTEGER)");
            w.Append(op);
            WriteParam(ref w, prop, paramSuffix, paramOrdinal);
            w.Append(')');
        }

        /// <summary>
        /// date({param})
        /// </summary>
        private static void WriteCastToDate(ref SqlText w, PropertyInfo prop, string paramSuffix, int paramOrdinal)
        {
            w.Append(_whereDateOpen);
            WriteParam(ref w, prop, paramSuffix, paramOrdinal);
            w.Append(')');
        }

        /// <summary>
        /// (date({column}){op}date({param})): the day of the column against the parameter's day, whatever form the text is stored in
        /// </summary>
        private static void WriteWhereDateDay(ref SqlText w, string colAlias, string op, PropertyInfo prop, string paramSuffix, int paramOrdinal)
        {
            w.Append('(');
            w.Append(_whereDateOpen);
            w.Append(colAlias);
            w.Append(')');
            w.Append(op);
            WriteCastToDate(ref w, prop, paramSuffix, paramOrdinal);
            w.Append(')');
        }

        /// <summary>
        /// (substr({column}, 1, length({param})) = {param} COLLATE NOCASE) OR ({param} = '')
        /// and substr({column}, -length({param})) for ends-with. Case-insensitive like LIKE, and a % in the value is literal.
        /// </summary>
        private static void WriteStartsOrEnds(ref SqlText w, string colAlias, bool starts, string nPrefix, PropertyInfo prop, string paramSuffix, int paramOrdinal)
        {
            w.Append('(');
            w.Append(_whereSubstr);
            w.Append(colAlias);
            if(starts)
                w.Append(", 1, ");
            else
                w.Append(", -");

            w.Append(_whereLength);
            WriteParam(ref w, prop, paramSuffix, paramOrdinal);
            w.Append("))");
            w.Append(_equals);
            WriteParam(ref w, prop, paramSuffix, paramOrdinal);
            w.Append(_whereNoCase);
            w.Append(')');
            w.Append(_or);
            w.Append('(');
            WriteParam(ref w, prop, paramSuffix, paramOrdinal);
            w.Append(_equals);
            w.Append("'')");
        }

        /// <summary>
        /// {column} LIKE '%' || {param} || '%'
        /// </summary>
        private static void WriteLike(ref SqlText w, string colAlias, string nPrefix, PropertyInfo prop, string paramSuffix, int paramOrdinal)
        {
            w.Append(colAlias);
            w.Append(_like);
            w.Append(_wherePercent);
            w.Append(_whereConcat);
            WriteParam(ref w, prop, paramSuffix, paramOrdinal);
            w.Append(_whereConcat);
            w.Append(_wherePercent);
        }

        private static void WriteConditionNormal(ref SqlText w, string colAlias, IQueryFilter filter, int paramOrdinal, PropertyInfo prop, string paramSuffix)
        {
            //SQLite has no N'..' strings: the prefix stays empty
            var nPrefix = "";

            switch(filter.Condition)
            {
                case FilterConditions.Equals:
                    WriteCompare(ref w, colAlias, _equals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.NotEquals:
                    WriteCompare(ref w, colAlias, _notEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.Contains://TODO: Escape characters in LIKE clause??. http://stackoverflow.com/questions/20496098/sql-generated-by-entityframework-startswith-contains-plan-altering-escape
                    w.Append('(');
                    WriteLike(ref w, colAlias, nPrefix, prop, paramSuffix, paramOrdinal);
                    w.Append(')');
                    return;

                case FilterConditions.DoesNotContain:
                    w.Append("(NOT(");
                    WriteLike(ref w, colAlias, nPrefix, prop, paramSuffix, paramOrdinal);
                    w.Append("))");
                    return;

                case FilterConditions.StartsWith:
                    w.Append('(');
                    WriteStartsOrEnds(ref w, colAlias, true, nPrefix, prop, paramSuffix, paramOrdinal);
                    w.Append(')');
                    return;

                case FilterConditions.DoesNotStartWith:
                    w.Append("(NOT(");
                    WriteStartsOrEnds(ref w, colAlias, true, nPrefix, prop, paramSuffix, paramOrdinal);
                    w.Append("))");
                    return;

                case FilterConditions.EndsWith:
                    w.Append('(');
                    WriteStartsOrEnds(ref w, colAlias, false, nPrefix, prop, paramSuffix, paramOrdinal);
                    w.Append(')');
                    return;

                case FilterConditions.DoesNotEndWith:
                    w.Append("(NOT(");
                    WriteStartsOrEnds(ref w, colAlias, false, nPrefix, prop, paramSuffix, paramOrdinal);
                    w.Append(")) ");
                    return;

                case FilterConditions.GreaterThan:
                    WriteCompare(ref w, colAlias, _greater, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.LessThan:
                    WriteCompare(ref w, colAlias, _less, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.GreaterThanOrEquals:
                    WriteCompare(ref w, colAlias, _greaterEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.LessThanOrEquals:
                    WriteCompare(ref w, colAlias, _lessEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DateEquals://this is the comparisson for the DATE part only: date() on both sides reads any stored text form
                    WriteWhereDateDay(ref w, colAlias, _equals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DateNotEquals:
                    WriteWhereDateDay(ref w, colAlias, _notEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DateGreaterThan:
                    //after the parameter's day: a value at exactly the next midnight is on a later day too
                    WriteWhereDateDay(ref w, colAlias, _greater, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DateLessThan:
                    WriteWhereDateDay(ref w, colAlias, _less, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DateGreaterThanOrEquals:
                    WriteWhereDateDay(ref w, colAlias, _greaterEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DateLessThanOrEquals:
                    WriteWhereDateDay(ref w, colAlias, _lessEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DateContains://TODO: Implement DateContains and DateDoesNotContain or remove them from the filters.
                case FilterConditions.DateDoesNotContain:
                    throw new NotSupportedException("This is pending implementation");

                case FilterConditions.YearEquals://Performace issue with this. SqlServer 2016 still has not fixed the indexes for this. WORKAROUND: http://www.littlekendra.com/2016/03/01/sql-servers-year-function-and-index-performance/
                    WriteDatePart(ref w, "Y", colAlias, _equals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.YearNotEquals:
                    WriteDatePart(ref w, "Y", colAlias, _notEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.YearGreaterThan:
                    WriteDatePart(ref w, "Y", colAlias, _greater, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.YearLessThan:
                    WriteDatePart(ref w, "Y", colAlias, _less, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.YearGreaterThanOrEquals:
                    WriteDatePart(ref w, "Y", colAlias, _greaterEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.YearLessThanOrEquals:
                    WriteDatePart(ref w, "Y", colAlias, _lessEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.YearContains://TODO: Year contains. This probably cannot be parameterized
                case FilterConditions.YearDoesNotContain://TODO: Year does not contain. This probably cannot be parameterized
                    throw new NotSupportedException("This is pending implementation");

                case FilterConditions.MonthEquals:
                    WriteDatePart(ref w, "m", colAlias, _equals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.MonthNotEquals:
                    WriteDatePart(ref w, "m", colAlias, _notEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.MonthGreaterThan:
                    WriteDatePart(ref w, "m", colAlias, _greater, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.MonthLessThan:
                    WriteDatePart(ref w, "m", colAlias, _less, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.MonthGreaterThanOrEquals:
                    WriteDatePart(ref w, "m", colAlias, _greaterEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.MonthLessThanOrEquals:
                    WriteDatePart(ref w, "m", colAlias, _lessEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.MonthContains://TODO: Month contains. This probably cannot be parameterized
                case FilterConditions.MonthDoesNotContain://TODO: MONTH does not contain. This probably cannot be parameterized
                    throw new NotSupportedException("This is pending implementation");

                case FilterConditions.DayEquals:
                    WriteDatePart(ref w, "d", colAlias, _equals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DayNotEquals:
                    WriteDatePart(ref w, "d", colAlias, _notEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DayGreaterThan:
                    WriteDatePart(ref w, "d", colAlias, _greater, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DayLessThan:
                    WriteDatePart(ref w, "d", colAlias, _less, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DayGreaterThanOrEquals:
                    WriteDatePart(ref w, "d", colAlias, _greaterEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DayLessThanOrEquals:
                    WriteDatePart(ref w, "d", colAlias, _lessEquals, prop, paramSuffix, paramOrdinal);
                    return;

                case FilterConditions.DayContains://TODO: Day contains. This probably cannot be parameterized
                case FilterConditions.DayDoesNotContain://TODO: Day does not contain. This probably cannot be parameterized
                default:
                    throw new NotSupportedException($"FilterCondition {filter.Condition} is not supported.");
            }
        }

        private static void WriteConditionWhenNull(ref SqlText w, string colAlias, IQueryFilter filter)
        {
            switch(filter.Condition)
            {
                case FilterConditions.Equals:
                    w.Append('(');
                    w.Append(colAlias);
                    w.Append(_isNull);
                    w.Append(')');
                    return;

                case FilterConditions.NotEquals:
                    w.Append('(');
                    w.Append(colAlias);
                    w.Append(_isNotNull);
                    w.Append(')');
                    return;

                default:
                    throw new NotSupportedException($"When the value is null the only supported conditions are Equals and NotEquals.");
            }
        }

        private static void WriteConditionWhenIsArray(ref SqlText w, string colAlias, IQueryFilter filter, PropertyInfo prop)
        {
            var typeCode = Type.GetTypeCode(filter.Type);

            switch(filter.Condition)
            {
                case FilterConditions.Contains:
                    w.Append('(');
                    w.Append(colAlias);
                    w.Append(_in);
                    w.Append('(');
                    WriteList(ref w, typeCode, filter.Value);
                    w.Append("))");
                    return;

                case FilterConditions.DoesNotContain:
                    w.Append('(');
                    w.Append(colAlias);
                    w.Append(_notIn);
                    w.Append('(');
                    WriteList(ref w, typeCode, filter.Value);
                    w.Append("))");
                    return;

                default:
                    throw new NotSupportedException($"When the value is an array the only supported conditions are Contains and DoesNotContain.");
            }
        }

        /// <summary>
        /// The values of an IN list, separated by commas: numbers with the invariant culture, strings quoted.
        /// </summary>
        private static void WriteList(ref SqlText w, TypeCode typeCode, object val)
        {
            switch(typeCode)
            {
                case TypeCode.Int32:
                    WriteInts(ref w, val as int[]);
                    return;
                case TypeCode.Int64:
                    if(val is long[] longs)
                    {
                        CheckNotEmpty(longs.Length);
                        for(var i = 0; i < longs.Length; i++)
                        {
                            if(i > 0)
                                w.Append(',');
                            w.AppendNumber(longs[i]);
                        }
                    }
                    else
                    {
                        WriteInts(ref w, val as int[]);
                    }
                    return;
                case TypeCode.Int16:
                    var shorts = val as short[];
                    CheckNotEmpty(shorts.Length);
                    for(var i = 0; i < shorts.Length; i++)
                    {
                        if(i > 0)
                            w.Append(',');
                        w.AppendNumber(shorts[i]);
                    }
                    return;
                case TypeCode.Byte:
                    var bytes = val as byte[];
                    CheckNotEmpty(bytes.Length);
                    for(var i = 0; i < bytes.Length; i++)
                    {
                        if(i > 0)
                            w.Append(',');
                        w.AppendNumber(bytes[i]);
                    }
                    return;
                case TypeCode.String:
                    var strings = val as string[];
                    CheckNotEmpty(strings.Length);
                    for(var i = 0; i < strings.Length; i++)
                    {
                        if(i > 0)
                            w.Append(',');
                        w.AppendQuoted(strings[i], false);
                    }
                    return;

                case TypeCode.Single:
                case TypeCode.Double:
                case TypeCode.Decimal:
                case TypeCode.DateTime:
                default:
                    throw new NotSupportedException($"Type {typeCode} is not supported as an array.");
            }
        }

        private static void WriteInts(ref SqlText w, int[] ints)
        {
            CheckNotEmpty(ints.Length);
            for(var i = 0; i < ints.Length; i++)
            {
                if(i > 0)
                    w.Append(',');
                w.AppendNumber(ints[i]);
            }
        }

        private static void CheckNotEmpty(int length)
        {
            if(length < 1)
                throw new ArgumentException("Empty arrays are not valid. Please pass a valid array.");
        }
        #endregion
    }
}
