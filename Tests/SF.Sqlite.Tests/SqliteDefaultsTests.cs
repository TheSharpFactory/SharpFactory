#region Usings
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// SQLite default values written in SQL Server's form (SqliteDefaults.cs). The comment above each rule says what the
/// entity generator (EntityGenerator.GeneratePropDefaultValue) emits for the converted value; the model parity test
/// runs the generator itself.
/// </summary>
public sealed class SqliteDefaultsTests
{
    //no Def: the generator emits no C# default
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("NULL")]
    [InlineData("null")]
    [InlineData("Null")]
    [InlineData("  NULL  ")]
    public void NoDefaultGivesNull(string sqliteDefault)
    {
        Assert.Null(SqliteDefaults.ConvertDefault(sqliteDefault));
    }

    //((0)) emits 0 on an int, 0L on a long, 0M on a decimal and false on a bool; ((1)) emits true on a bool
    [Theory]
    [InlineData("0", "((0))")]
    [InlineData("-1", "((-1))")]
    [InlineData("+5", "((+5))")]
    [InlineData("42", "((42))")]
    [InlineData("1.5", "((1.5))")]
    [InlineData("-0.25", "((-0.25))")]
    [InlineData(".5", "((.5))")]
    [InlineData("5.", "((5.))")]
    [InlineData("1e10", "((1e10))")]
    [InlineData("1.5E-3", "((1.5E-3))")]
    [InlineData("  7  ", "((7))")]
    public void NumbersAreWrappedInTwoPairsOfParentheses(string sqliteDefault, string expected)
    {
        Assert.Equal(expected, SqliteDefaults.ConvertDefault(sqliteDefault));
    }

    //('abc') emits "abc" on a string
    [Theory]
    [InlineData("'abc'", "('abc')")]
    [InlineData("''", "('')")]
    [InlineData("'it''s'", "('it''s')")]
    [InlineData("'a b'", "('a b')")]
    [InlineData("'(x)'", "('(x)')")]
    [InlineData("  'abc'  ", "('abc')")]
    public void StringsAreWrappedInOnePairOfParentheses(string sqliteDefault, string expected)
    {
        Assert.Equal(expected, SqliteDefaults.ConvertDefault(sqliteDefault));
    }

    //(0x0A0B) emits { 10,11 } on a byte[]
    [Theory]
    [InlineData("X'0A0B'", "(0x0A0B)")]
    [InlineData("x'0a0b'", "(0x0a0b)")]
    [InlineData("x'FF'", "(0xFF)")]
    [InlineData("X''", "(0x)")]
    [InlineData("  X'0A0B'  ", "(0x0A0B)")]
    public void BlobsBecomeHexLiterals(string sqliteDefault, string expected)
    {
        Assert.Equal(expected, SqliteDefaults.ConvertDefault(sqliteDefault));
    }

    //((1)) emits true and ((0)) false on a bool
    [Theory]
    [InlineData("TRUE", "((1))")]
    [InlineData("true", "((1))")]
    [InlineData("True", "((1))")]
    [InlineData("FALSE", "((0))")]
    [InlineData("false", "((0))")]
    [InlineData("False", "((0))")]
    [InlineData("  TRUE ", "((1))")]
    public void BooleansBecomeOneAndZero(string sqliteDefault, string expected)
    {
        Assert.Equal(expected, SqliteDefaults.ConvertDefault(sqliteDefault));
    }

    //(getdate()) contains () so the column is read-only (Property.RO): no C# default, the database fills it
    [Theory]
    [InlineData("CURRENT_TIMESTAMP")]
    [InlineData("current_timestamp")]
    [InlineData("Current_Date")]
    [InlineData("CURRENT_DATE")]
    [InlineData("CURRENT_TIME")]
    [InlineData("current_time")]
    [InlineData("  CURRENT_TIMESTAMP  ")]
    [InlineData("datetime('now')")]
    [InlineData("DATETIME('NOW')")]
    [InlineData("date('now')")]
    [InlineData("time('now')")]
    [InlineData("datetime ( 'now' )")]
    [InlineData("datetime('now','localtime')")]
    [InlineData("date('now', 'start of month')")]
    [InlineData("time('now','+1 hour')")]
    [InlineData("  datetime('now')  ")]
    [InlineData("julianday('now')")]
    [InlineData("unixepoch('now')")]
    [InlineData("strftime('%s','now')")]
    [InlineData("strftime('%Y','now')")]
    [InlineData("STRFTIME('%Y-%m-%d %H:%M:%S', 'now', 'localtime')")]
    public void CurrentTimeBecomesGetDate(string sqliteDefault)
    {
        Assert.Equal("(getdate())", SqliteDefaults.ConvertDefault(sqliteDefault));
    }

    //anything else is wrapped in one pair of parentheses, as SQL Server wraps an expression, and the generator treats it
    //as the same SQL Server default: (1+2) emits 1+2 on an int; a function call with arguments such as (abs(-3)) has no
    //() in it, so it is not read-only and is emitted as written, the same as for a SQL Server default
    [Theory]
    [InlineData("datetime('2020-01-01')", "(datetime('2020-01-01'))")]
    [InlineData("strftime('%Y','2020-01-01')", "(strftime('%Y','2020-01-01'))")]
    [InlineData("1+2", "(1+2)")]
    [InlineData("abs(-3)", "(abs(-3))")]
    [InlineData("lower('A')", "(lower('A'))")]
    [InlineData("0x10", "(0x10)")]
    [InlineData("  1 + 2  ", "(1 + 2)")]
    [InlineData("'a' || 'b'", "('a' || 'b')")]
    public void OtherExpressionsAreWrappedInOnePairOfParentheses(string sqliteDefault, string expected)
    {
        Assert.Equal(expected, SqliteDefaults.ConvertDefault(sqliteDefault));
    }
}
