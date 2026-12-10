#region Usings
using System;
using System.Text.RegularExpressions;
#endregion

namespace SF.Sqlite;

/// <summary>
/// Writes a SQLite default value (pragma_table_xinfo's dflt_value) the way SQL Server writes it, which is what the
/// generator's default-value code expects.
/// </summary>
internal static class SqliteDefaults
{
    private const string _getDate = "(getdate())";

    private static readonly Regex _numberRegex = new Regex(@"^[+-]?(\d+(\.\d*)?|\.\d+)([eE][+-]?\d+)?$", RegexOptions.CultureInvariant);
    private static readonly Regex _stringRegex = new Regex(@"^'([^']|'')*'$", RegexOptions.CultureInvariant);
    private static readonly Regex _blobRegex = new Regex(@"^[xX]'([0-9A-Fa-f]*)'$", RegexOptions.CultureInvariant);
    //date, time, datetime, julianday and unixepoch with 'now' first, and strftime with 'now' after its format
    private static readonly Regex _nowCallRegex = new Regex(@"^(?:(?:date|time|datetime|julianday|unixepoch)\s*\(\s*'now'|strftime\s*\(\s*'[^']*'\s*,\s*'now')\s*(,.*)?\)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    /// <summary>
    /// The default value in SQL Server's form, or null when the column has no default (null, empty or NULL).
    /// </summary>
    public static string ConvertDefault(string sqliteDefault)
    {
        if(string.IsNullOrWhiteSpace(sqliteDefault))
            return null;

        var text = sqliteDefault.Trim();

        if(string.Equals(text, "NULL", StringComparison.OrdinalIgnoreCase))
            return null;

        if(_numberRegex.IsMatch(text))
            return "((" + text + "))";

        if(_stringRegex.IsMatch(text))
            return "(" + text + ")";

        var blob = _blobRegex.Match(text);
        if(blob.Success)
            return "(0x" + blob.Groups[1].Value + ")";

        if(string.Equals(text, "TRUE", StringComparison.OrdinalIgnoreCase))
            return "((1))";

        if(string.Equals(text, "FALSE", StringComparison.OrdinalIgnoreCase))
            return "((0))";

        if(IsCurrentTime(text))
            return _getDate;

        return "(" + text + ")";
    }

    private static bool IsCurrentTime(string text)
    {
        if(string.Equals(text, "CURRENT_TIMESTAMP", StringComparison.OrdinalIgnoreCase))
            return true;

        if(string.Equals(text, "CURRENT_DATE", StringComparison.OrdinalIgnoreCase))
            return true;

        if(string.Equals(text, "CURRENT_TIME", StringComparison.OrdinalIgnoreCase))
            return true;

        return _nowCallRegex.IsMatch(text);
    }
}
