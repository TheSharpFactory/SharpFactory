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
using System.Collections.Generic;
using System.Data;
using System.Data.SqlTypes;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
#endregion

namespace SF.Repository.Common;

public static partial class Database
{
    private enum FinishBehavior : int
    {
        Cancel,
        CloseReader,
        DisposeCommand,
    }
    private static readonly Dictionary<int, string> _conStrings = new Dictionary<int, string>();
    //one writer at a time per model: SQLite makes waiting writers sleep and retry, so without this some wait for seconds
    private static readonly Dictionary<int, SemaphoreSlim> _writeGates = new Dictionary<int, SemaphoreSlim>();
    private static bool _logEnabled;

    /// <summary>
    /// Writes every statement to Logger before it runs. Set Logger first: turning logging on without one throws
    /// here, instead of every query failing later.
    /// </summary>
    public static bool LogEnabled
    {
        get
        {
            return _logEnabled;
        }
        set
        {
            if(value && Logger == null)
                throw new InvalidOperationException("Set Database.Logger before turning LogEnabled on: there is nothing to write the statements to.");

            _logEnabled = value;
        }
    }

    public static Action<string, string> Logger { get; set; } = null;

    internal static readonly int ReturnParamId = -1000000;
    internal static readonly string TotalRowCountParam = "TRC_Internal";
    private static readonly string _select = "SELECT ";
    private static readonly string _distinct = "DISTINCT ";
    private static readonly string _insert = "INSERT INTO ";
    private static readonly string _update = "UPDATE ";
    private static readonly string _delete = "DELETE FROM ";
    private static readonly string _from = " FROM ";
    private static readonly string _set = " SET ";
    private static readonly string _asc = " ASC";
    private static readonly string _desc = " DESC";
    private static readonly string _fetchCountParam = "@fetchCount";
    private static readonly string _offsetCountParam = "@offsetCount";
    private static readonly string _where = " WHERE ";
    private static readonly string _whereExists = " WHERE EXISTS ";
    private static readonly string _like = " LIKE ";
    private static readonly string _equals = " = ";
    private static readonly string _notEquals = " <> ";
    private static readonly string _greater = " > ";
    private static readonly string _less = " < ";
    private static readonly string _greaterEquals = " >= ";
    private static readonly string _lessEquals = " <= ";
    private static readonly string _and = " AND ";
    private static readonly string _or = " OR ";
    private static readonly string _in = " IN ";
    private static readonly string _notIn = " NOT IN ";
    private static readonly string _as = " AS ";
    private static readonly string _null = "NULL";
    private static readonly string _isNull = " IS NULL";
    private static readonly string _isNotNull = " IS NOT NULL";
    //private static readonly string _year = "YEAR";
    //private static readonly string _month = "MONTH";
    //private static readonly string _day = "DAY";
    //private static readonly string _datePart = "DATEPART";
    private static readonly string _orderBy = " ORDER BY ";
    //private static readonly string _join = " JOIN ";
    private static readonly string _on = " ON ";
    //private static readonly string _rowlock = " (ROWLOCK) ";//all supported HINTS: https://msdn.microsoft.com/en-us/library/ms187373.aspx
    //private static readonly string _updlock = " (UPDLOCK) ";
    //private static readonly string _nolock = " (NOLOCK) ";
    //private static readonly string _scopeIdentity = "SCOPE_IDENTITY()";
    private static readonly string _innerJoin = " INNER JOIN ";

    private static readonly string _nextValueFor = "NEXT VALUE FOR ";
    /// <summary>
    /// Registers one model's connection string. Call it once per model, when the application starts, before any query
    /// runs: a second call for the same model throws, and the registry is not meant to change while queries read it.
    /// </summary>
    public static void RegisterModelConnectionString(int modelId, string connectionString)
    {
        if(!_conStrings.TryAdd(modelId, connectionString))
            throw new ArgumentException($"A connection string for model with id {modelId} already exists");

        _writeGates.Add(modelId, new SemaphoreSlim(1, 1));
    }

    //the model's connection string, or an error that says how to register it (a missing key would only say "key not found")
    private static string ConnectionString(int modelId)
    {
        if(!_conStrings.TryGetValue(modelId, out var connectionString))
            throw NotRegistered(modelId);

        return connectionString;
    }

    //the model's write gate: inserts, updates and deletes wait here for their turn instead of in SQLite's sleep-and-retry
    private static SemaphoreSlim WriteGate(int modelId)
    {
        if(!_writeGates.TryGetValue(modelId, out var gate))
            throw NotRegistered(modelId);

        return gate;
    }

    private static InvalidOperationException NotRegistered(int modelId)
    {
        return new InvalidOperationException($"No connection string is registered for the model with id {modelId}. Call Database.RegisterModelConnectionString with that model's RepoLookup.ModelId and its connection string once, when the application starts, before the first query.");
    }

    internal static DateTime GetStoreDateTime(int modelId)
    {
        throw new NotSupportedException("GetStoreDateTime is not supported on SQLite.");
    }
    internal static Task<DateTime> GetStoreDateTimeAsync(int modelId)
    {
        throw new NotSupportedException("GetStoreDateTimeAsync is not supported on SQLite.");
    }

    internal static DateTime GetStoreUtcDateTime(int modelId)
    {
        throw new NotSupportedException("GetStoreUtcDateTime is not supported on SQLite.");
    }
    internal static Task<DateTime> GetStoreUtcDateTimeAsync(int modelId)
    {
        throw new NotSupportedException("GetStoreUtcDateTimeAsync is not supported on SQLite.");
    }

    internal static int GetServerTimeZoneOffsetInMinutes(int modelId)
    {
        throw new NotSupportedException("GetServerTimeZoneOffsetInMinutes is not supported on SQLite.");
    }
    internal static Task<int> GetServerTimeZoneOffsetInMinutesAsync(int modelId)
    {
        throw new NotSupportedException("GetServerTimeZoneOffsetInMinutesAsync is not supported on SQLite.");
    }

    internal static bool GetDataBaseHeartBeat(int modelId)
    {
        //read-write without create: a missing file fails to open (error 14) instead of creating an empty database
        var heartBeatConnString = new SqliteConnectionStringBuilder(ConnectionString(modelId)) { Mode = SqliteOpenMode.ReadWrite }.ToString();
        var sqlCon = (SqlConnection)null;

        try
        {
            sqlCon = new SqlConnection(heartBeatConnString);
            sqlCon.Open();
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if(sqlCon != null)
            {
                if(sqlCon.State != ConnectionState.Closed)
                    sqlCon.Close();

                sqlCon.Dispose();
                sqlCon = null;
            }
        }
    }

    /// <summary>
    /// Writes SQL text in two passes: the first only measures it, the second writes it into the final string
    /// (string.Create), so a statement costs one string and nothing else: no pieces, no pooled buffers.
    /// </summary>
    private ref struct SqlText
    {
        private readonly Span<char> _buffer;
        private readonly bool _measuring;
        private int _length;

        private SqlText(Span<char> buffer, bool measuring)
        {
            _buffer = buffer;
            _measuring = measuring;
            _length = 0;
        }

        public static SqlText Measuring()
        {
            return new SqlText(default, true);
        }

        public static SqlText Writing(Span<char> buffer)
        {
            return new SqlText(buffer, false);
        }

        public readonly int Length
        {
            get
            {
                return _length;
            }
        }

        public void Append(string value)
        {
            if(value == null)
                return;

            if(!_measuring)
                value.AsSpan().CopyTo(_buffer.Slice(_length));

            _length += value.Length;
        }

        public void Append(char value)
        {
            if(!_measuring)
                _buffer[_length] = value;

            _length++;
        }

        public void Append(char value, int count)
        {
            if(count < 1)
                return;

            if(!_measuring)
                _buffer.Slice(_length, count).Fill(value);

            _length += count;
        }

        /// <summary>
        /// A number as SQL Server reads it (invariant culture: digits and '-'), without making a string of it.
        /// </summary>
        public void AppendNumber(long value)
        {
            if(_measuring)
            {
                //the digits, and the invariant minus sign: what the writing branch writes
                var magnitude = value < 0 ? (ulong)(-(value + 1)) + 1 : (ulong)value;
                _length += CountDigits(magnitude);
                if(value < 0)
                    _length++;

                return;
            }

            value.TryFormat(_buffer.Slice(_length), out var written, ReadOnlySpan<char>.Empty, CultureInfo.InvariantCulture);
            _length += written;
        }

        private static int CountDigits(ulong value)
        {
            var digits = 1;
            while(value >= 10)
            {
                value /= 10;
                digits++;
            }

            return digits;
        }

        /// <summary>
        /// A string value between quotes, its quotes doubled; N'...' (a Unicode literal) when <paramref name="unicode"/>.
        /// </summary>
        public void AppendQuoted(string value, bool unicode)
        {
            var quotes = value.AsSpan().Count('\'');
            if(_measuring)
            {
                _length += value.Length + quotes + (unicode ? 3 : 2);
                return;
            }

            if(unicode)
                Append('N');

            Append('\'');
            if(quotes == 0)
            {
                Append(value);
            }
            else
            {
                for(var i = 0; i < value.Length; i++)
                {
                    var c = value[i];
                    Append(c);
                    if(c == '\'')
                        Append('\'');
                }
            }

            Append('\'');
        }

        /// <summary>
        /// After the writing pass: it must have written exactly what the measuring pass counted.
        /// </summary>
        public readonly void CheckComplete()
        {
            if(!_measuring && _length != _buffer.Length)
                throw new InvalidOperationException("The SQL text changed while it was being written.");
        }
    }

    /// <summary>
    /// What a statement is written from, carried into string.Create.
    /// </summary>
    private readonly struct StatementText
    {
        public StatementText(EntityInfo entityInfo, int topCount, List<IQueryFilter> where, List<ISortFilter> sort, IPaginationSettings pagination, string paramSuffix, bool useColumnName, List<IQueryFilter> values, string valuesSuffix)
        {
            EntityInfo = entityInfo;
            TopCount = topCount;
            Where = where;
            Sort = sort;
            Pagination = pagination;
            ParamSuffix = paramSuffix ?? string.Empty;
            UseColumnName = useColumnName;
            Values = values;
            ValuesSuffix = valuesSuffix ?? string.Empty;
        }

        public EntityInfo EntityInfo { get; }
        public int TopCount { get; }
        public List<IQueryFilter> Where { get; }
        public List<ISortFilter> Sort { get; }
        public IPaginationSettings Pagination { get; }
        public string ParamSuffix { get; }
        public bool UseColumnName { get; }
        public List<IQueryFilter> Values { get; }
        public string ValuesSuffix { get; }
    }

    private static class Parameters
    {
        internal static SqlParameter[] Compose(EntityInfo entityInfo, List<IQueryFilter> queryFilters, IPaginationSettings paginationSettings, string paramSuffix = "")
        {
            var filterParamCount = 0;
            var pagingParamCount = 0;

            if(queryFilters?.Count > 0)
                filterParamCount = queryFilters.Count;

            if(paginationSettings != null)
                pagingParamCount = 2;

            var totalParamCount = filterParamCount + pagingParamCount;
            if(totalParamCount < 1)
                return null;

            //not every filter is a parameter (an IN list of numbers or strings is written into the SQL): count them first, for an array of the exact size
            var parameterCount = pagingParamCount;
            for(var i = 0; i < filterParamCount; i++)
            {
                if(IsParameter(queryFilters[i], entityInfo))
                    parameterCount++;
            }

            var result = new SqlParameter[parameterCount];
            var index = 0;

            for(var i = 0; i < filterParamCount; i++)
            {
                var filter = queryFilters[i];
                if(!IsParameter(filter, entityInfo))
                    continue;

                var prop = entityInfo.Props[filter.PropertyId];

                var paramName = string.Concat(prop.ParamName, paramSuffix, i.ToString());

                var param = new SqlParameter { ParameterName = paramName };

                param.IsNullable = filter.IsNullable;

                //at this point this filter has a value
                param.Value = filter.Value;

                result[index++] = param;
            }

            if(pagingParamCount > 0)
            {
                var offsetParam = new SqlParameter { ParameterName = _offsetCountParam };
                var fetchParam = new SqlParameter { ParameterName = _fetchCountParam };
                offsetParam.IsNullable = false;
                fetchParam.IsNullable = false;
                offsetParam.Value = paginationSettings.PageNumberForRep * paginationSettings.PageSize;
                fetchParam.Value = paginationSettings.PageSize;
                result[index++] = offsetParam;
                result[index++] = fetchParam;
            }

            return result;
        }

        /// <summary>
        /// True when the filter is sent as a parameter: it has a value, and it is not an IN list written into the SQL
        /// (binary values are always parameters).
        /// </summary>
        private static bool IsParameter(IQueryFilter filter, EntityInfo entityInfo)
        {
            if(!filter.HasValue)
                return false;

            if(!filter.IsArray)
                return true;

            var sqlType = entityInfo.Props[filter.PropertyId].SqlType;
            return sqlType == SqlDbType.Binary || sqlType == SqlDbType.VarBinary || sqlType == SqlDbType.Image || sqlType == SqlDbType.Timestamp;
        }

        internal static SqlParameter[] ComposeForInsert(EntityInfo entityInfo, List<IQueryFilter> queryFilters)
        {
            var filterParamCount = 0;

            if(queryFilters?.Count > 0)
                filterParamCount = queryFilters.Count;

            if(filterParamCount < 1)
                return new SqlParameter[0];

            var result = new List<SqlParameter>(filterParamCount);

            for(var i = 0; i < filterParamCount; i++)
            {
                var filter = queryFilters[i];
                if(!filter.HasValue && !filter.IsNullable)
                    throw new ArgumentNullException($"Property {filter.PropertyName} is not nullable.");

                var prop = entityInfo.Props[filter.PropertyId];

                if(filter.IsArray)
                {
                    var sqlType = prop.SqlType;
                    if(sqlType != SqlDbType.Binary && sqlType != SqlDbType.VarBinary && sqlType != SqlDbType.Image && sqlType != SqlDbType.Timestamp)
                        continue;
                }

                var param = new SqlParameter { ParameterName = prop.ParamName };

                param.IsNullable = filter.IsNullable;

                if(filter.Value == null)
                    param.Value = DBNull.Value;
                else
                    param.Value = filter.Value;

                result.Add(param);
            }

            return result.ToArray();
        }

        internal static StoredProcParams ComposeForStoredProc(EntityInfo entityInfo, List<IQueryFilter> queryFilters)
        {
            var filterParamCount = 0;

            if(queryFilters?.Count > 0)
                filterParamCount = queryFilters.Count;

            var resultParams = new StoredProcParams { OutParams = new Dictionary<int, SqlParameter>(filterParamCount) };
            var result = new List<SqlParameter>(filterParamCount);

            if(filterParamCount > 0)
            {
                for(var i = 0; i < filterParamCount; i++)
                {
                    var filter = queryFilters[i];
                    if(!filter.HasValue && !filter.IsNullable)
                        throw new ArgumentNullException($"Property {filter.PropertyName} is not nullable.");

                    var prop = entityInfo.Props[filter.PropertyId];

                    if(filter.IsArray)
                    {
                        var sqlType = prop.SqlType;
                        if(sqlType != SqlDbType.Binary && sqlType != SqlDbType.VarBinary && sqlType != SqlDbType.Image && sqlType != SqlDbType.Timestamp)
                            continue;
                    }

                    var param = new SqlParameter { ParameterName = prop.ParamName };

                    param.Direction = prop.Direction;
                    param.IsNullable = filter.IsNullable;

                    if(filter.Value == null)
                        param.Value = DBNull.Value;
                    else
                        param.Value = filter.Value;

                    result.Add(param);

                    if(param.Direction == ParameterDirection.InputOutput || param.Direction == ParameterDirection.Output)
                        resultParams.OutParams.Add(filter.PropertyId, param);
                }
            }
            //add the return param                  
            result.Add(new SqlParameter { ParameterName = "Return_Value", Direction = ParameterDirection.ReturnValue });
            resultParams.Parameters = result.ToArray();

            return resultParams;
        }

        /// <summary>
        /// SQLite does not enforce declared lengths, so there is nothing to check.
        /// </summary>
        internal static void CheckSizes(SqlParameter[] param)
        {
        }
    }
    private static class Utils
    {
        internal static int[] PreCalcReaderIndexes(int startIndex, int count)
        {
            var result = new int[count];

            for(var i = 0; i < count; i++)
                result[i] = startIndex++;

            return result;
        }
    }
    private static class SqlExecute
    {
        internal static void Reader(int modelId, string dbFQName, string query, SqlParameter[] param, Action<SqlDataReader> materializer, FinishBehavior queryType, CommandType cmdType = CommandType.Text)
        {
            SqlDataReader reader = null;
            SqlConnection con = null;
            SqlCommand cmd = null;
            try
            {
                if(LogEnabled)
                    Logger(dbFQName, query);

                con = new SqlConnection(ConnectionString(modelId));
                cmd = new SqlCommand(query, con) { CommandType = cmdType };
                if(param != null)
                    cmd.Parameters.AddRange(param);
                con.Open();
                reader = cmd.ExecuteReader(CommandBehavior.SequentialAccess);
                materializer.Invoke(reader);
            }
            finally
            {
                DisposeSqlObjects(con, cmd, reader, queryType);
            }
        }
        internal static async Task<bool> ReaderAsync(int modelId, string dbFQName, string query, SqlParameter[] param, Action<SqlDataReader> materializer, FinishBehavior queryType, CommandType cmdType = CommandType.Text)
        {
            SqlDataReader reader = null;
            SqlConnection con = null;
            SqlCommand cmd = null;
            try
            {
                if(LogEnabled)
                    Logger(dbFQName, query);

                con = new SqlConnection(ConnectionString(modelId));
                cmd = new SqlCommand(query, con) { CommandType = cmdType };
                if(param != null)
                    cmd.Parameters.AddRange(param);

                await con.OpenAsync();
                reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
                materializer.Invoke(reader);
                return true;
            }
            finally
            {
                DisposeSqlObjects(con, cmd, reader, queryType);
            }
        }

        internal static int NonQuery(int modelId, string table, string query, SqlParameter[] param, FinishBehavior queryType, CommandType cmdType = CommandType.Text)
        {
            SqlConnection con = null;
            SqlCommand cmd = null;
            try
            {
                if(LogEnabled)
                    Logger(table, query);

                con = new SqlConnection(ConnectionString(modelId));
                cmd = new SqlCommand(query, con) { CommandType = cmdType };
                if(param != null)
                    cmd.Parameters.AddRange(param);
                con.Open();
                return cmd.ExecuteNonQuery();
            }
            finally
            {
                DisposeSqlObjects(con, cmd, null, queryType);
            }
        }
        internal static async Task<int> NonQueryAsync(int modelId, string table, string query, SqlParameter[] param, FinishBehavior queryType, CommandType cmdType = CommandType.Text)
        {
            SqlConnection con = null;
            SqlCommand cmd = null;
            try
            {
                if(LogEnabled)
                    Logger(table, query);

                con = new SqlConnection(ConnectionString(modelId));
                cmd = new SqlCommand(query, con) { CommandType = cmdType };
                if(param != null)
                    cmd.Parameters.AddRange(param);

                await con.OpenAsync();
                return await cmd.ExecuteNonQueryAsync();
            }
            finally
            {
                DisposeSqlObjects(con, cmd, null, queryType);
            }
        }

        //Reader for inserts and updates: one writer at a time per model
        internal static void WriteReader(int modelId, string dbFQName, string query, SqlParameter[] param, Action<SqlDataReader> materializer, FinishBehavior queryType)
        {
            var gate = WriteGate(modelId);
            gate.Wait();
            try
            {
                Reader(modelId, dbFQName, query, param, materializer, queryType);
            }
            finally
            {
                gate.Release();
            }
        }
        internal static async Task<bool> WriteReaderAsync(int modelId, string dbFQName, string query, SqlParameter[] param, Action<SqlDataReader> materializer, FinishBehavior queryType)
        {
            var gate = WriteGate(modelId);
            await gate.WaitAsync();
            try
            {
                return await ReaderAsync(modelId, dbFQName, query, param, materializer, queryType);
            }
            finally
            {
                gate.Release();
            }
        }

        //NonQuery for deletes: one writer at a time per model
        internal static int WriteNonQuery(int modelId, string table, string query, SqlParameter[] param, FinishBehavior queryType)
        {
            var gate = WriteGate(modelId);
            gate.Wait();
            try
            {
                return NonQuery(modelId, table, query, param, queryType);
            }
            finally
            {
                gate.Release();
            }
        }
        internal static async Task<int> WriteNonQueryAsync(int modelId, string table, string query, SqlParameter[] param, FinishBehavior queryType)
        {
            var gate = WriteGate(modelId);
            await gate.WaitAsync();
            try
            {
                return await NonQueryAsync(modelId, table, query, param, queryType);
            }
            finally
            {
                gate.Release();
            }
        }

        //Readers for a list of inserts: one turn through the gate, one connection, one transaction for all of them
        internal static void WriteReaders(int modelId, string dbFQName, string[] queries, SqlParameter[][] param, Action<SqlDataReader, int> materializer)
        {
            var gate = WriteGate(modelId);
            gate.Wait();
            SqlConnection con = null;
            SqliteTransaction tran = null;
            try
            {
                con = new SqlConnection(ConnectionString(modelId));
                con.Open();
                tran = con.BeginTransaction();

                for(var i = 0; i < queries.Length; i++)
                {
                    if(LogEnabled)
                        Logger(dbFQName, queries[i]);

                    var cmd = new SqlCommand(queries[i], con, tran);
                    SqlDataReader reader = null;
                    try
                    {
                        if(param[i] != null)
                            cmd.Parameters.AddRange(param[i]);
                        reader = cmd.ExecuteReader(CommandBehavior.SequentialAccess);
                        materializer.Invoke(reader, i);
                    }
                    finally
                    {
                        if(reader != null)
                            reader.Dispose();
                        cmd.Dispose();
                    }
                }

                tran.Commit();
            }
            finally
            {
                if(tran != null)
                    tran.Dispose();
                if(con != null)
                    con.Dispose();
                gate.Release();
            }
        }
        internal static async Task<bool> WriteReadersAsync(int modelId, string dbFQName, string[] queries, SqlParameter[][] param, Action<SqlDataReader, int> materializer)
        {
            var gate = WriteGate(modelId);
            await gate.WaitAsync();
            SqlConnection con = null;
            SqliteTransaction tran = null;
            try
            {
                con = new SqlConnection(ConnectionString(modelId));
                await con.OpenAsync();
                tran = con.BeginTransaction();

                for(var i = 0; i < queries.Length; i++)
                {
                    if(LogEnabled)
                        Logger(dbFQName, queries[i]);

                    var cmd = new SqlCommand(queries[i], con, tran);
                    SqlDataReader reader = null;
                    try
                    {
                        if(param[i] != null)
                            cmd.Parameters.AddRange(param[i]);
                        reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
                        materializer.Invoke(reader, i);
                    }
                    finally
                    {
                        if(reader != null)
                            reader.Dispose();
                        cmd.Dispose();
                    }
                }

                await tran.CommitAsync();
                return true;
            }
            finally
            {
                if(tran != null)
                    tran.Dispose();
                if(con != null)
                    con.Dispose();
                gate.Release();
            }
        }

        internal static TScalarResult Scalar<TScalarResult>(int modelId, string table, string query, SqlParameter[] param, FinishBehavior queryType, CommandType cmdType = CommandType.Text)
        {
            SqlConnection con = null;
            SqlCommand cmd = null;
            try
            {
                if(LogEnabled)
                    Logger(table, query);

                con = new SqlConnection(ConnectionString(modelId));
                cmd = new SqlCommand(query, con) { CommandType = cmdType };

                if(param != null)
                    cmd.Parameters.AddRange(param);
                con.Open();

                var result = cmd.ExecuteScalar();

                if(result == null)
                    return default;

                return (TScalarResult)result;
            }
            finally
            {
                DisposeSqlObjects(con, cmd, null, queryType);
            }
        }
        internal static async Task<TScalarResult> ScalarAsync<TScalarResult>(int modelId, string table, string query, SqlParameter[] param, FinishBehavior queryType, CommandType cmdType = CommandType.Text)
        {
            SqlConnection con = null;
            SqlCommand cmd = null;
            try
            {
                if(LogEnabled)
                    Logger(table, query);

                con = new SqlConnection(ConnectionString(modelId));
                cmd = new SqlCommand(query, con) { CommandType = cmdType };

                if(param != null)
                    cmd.Parameters.AddRange(param);

                await con.OpenAsync();

                var result = await cmd.ExecuteScalarAsync();

                if(result == null)
                    return default;

                return (TScalarResult)result;
            }
            finally
            {
                DisposeSqlObjects(con, cmd, null, queryType);
            }
        }

        private static void DisposeSqlObjects(SqlConnection con, SqlCommand cmd, SqlDataReader reader, FinishBehavior queryType)
        {
            if(cmd != null)
            {
                cmd.Cancel();
                cmd.Dispose();
            }

            if(con != null)
            {
                if(con.State != ConnectionState.Closed)
                    con.Close();
                con.Dispose();
            }

            switch(queryType)
            {
                case FinishBehavior.Cancel:
                    if(cmd != null)
                    {
                        cmd.Cancel();
                        cmd.Dispose();
                    }

                    if(reader != null)
                    {
                        if(!reader.IsClosed)
                            reader.Close();
                        reader.Dispose();
                    }

                    break;
                case FinishBehavior.CloseReader:
                    if(reader != null)
                    {
                        if(!reader.IsClosed)
                            reader.Close();
                        reader.Dispose();
                    }

                    if(cmd != null)
                        cmd.Dispose();
                    break;
                case FinishBehavior.DisposeCommand:
                    if(cmd != null)
                    {
                        cmd.Dispose();
                    }

                    break;
                default:
                    throw new ArgumentException($"QueryType {queryType} is not supported.");
            }

            if(con != null)
            {
                if(con.State != ConnectionState.Closed)
                    con.Close();
                con.Dispose();
            }
        }
    }
}