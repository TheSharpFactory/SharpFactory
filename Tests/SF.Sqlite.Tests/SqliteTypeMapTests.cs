#region Usings
using SF.Models;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The translation of a SQLite declared type to a Lookup type id and a size (SqliteTypeMap.cs).
/// </summary>
public sealed class SqliteTypeMapTests
{
    [Theory]
    [InlineData("INTEGER", "bigint", null)]
    [InlineData("integer", "bigint", null)]
    [InlineData("  Integer  ", "bigint", null)]
    [InlineData("int", "int", null)]
    [InlineData("INT", "int", null)]
    [InlineData("REAL", "float", null)]
    [InlineData("double", "float", null)]
    [InlineData("DOUBLE PRECISION", "float", null)]
    [InlineData("double   precision", "float", null)]
    [InlineData("TEXT", "nvarchar", -1)]
    [InlineData("CLOB", "nvarchar", -1)]
    [InlineData("BLOB", "varbinary", -1)]
    [InlineData("BOOLEAN", "bit", null)]
    [InlineData("TIMESTAMP", "datetime", null)]
    [InlineData("GUID", "uniqueidentifier", null)]
    [InlineData("uuid", "uniqueidentifier", null)]
    public void SqliteNamesMeanWhatSqliteMeans(string declaredType, string expectedStoreType, int? expectedSize)
    {
        AssertType(declaredType, false, expectedStoreType, expectedSize);
    }

    [Theory]
    [InlineData("", "nvarchar", -1)]
    [InlineData("   ", "nvarchar", -1)]
    [InlineData(null, "nvarchar", -1)]
    public void AnEmptyDeclaredTypeIsNvarcharMax(string declaredType, string expectedStoreType, int? expectedSize)
    {
        AssertType(declaredType, false, expectedStoreType, expectedSize);
        AssertType(declaredType, true, expectedStoreType, expectedSize);
    }

    [Theory]
    [InlineData("INT", "bigint", null)]
    [InlineData("INTEGER", "bigint", null)]
    [InlineData("integer", "bigint", null)]
    [InlineData("REAL", "float", null)]
    [InlineData("TEXT", "nvarchar", -1)]
    [InlineData("text", "nvarchar", -1)]
    [InlineData("BLOB", "varbinary", -1)]
    public void StrictTablesUseTheSixTypes(string declaredType, string expectedStoreType, int? expectedSize)
    {
        AssertType(declaredType, true, expectedStoreType, expectedSize);
    }

    [Theory]
    [InlineData("ANY")]
    [InlineData("any")]
    public void StrictAnyIsNotSupported(string declaredType)
    {
        var type = SqliteTypeMap.MapDeclaredType(declaredType, true);

        Assert.Equal(-1, type.TypeId);
        Assert.Null(type.Size);
    }

    [Fact]
    public void AnyOutsideStrictTablesFollowsTheOtherRules()
    {
        var type = SqliteTypeMap.MapDeclaredType("ANY", false);

        //"any" has no int, char, clob, text, blob, real, floa or doub in it: NUMERIC affinity
        Assert.Equal(Lookup.GetTypeId("decimal"), type.TypeId);
        Assert.Null(type.Size);
    }

    //a view over a STRICT table is read with the STRICT rules; its expression columns have no declared type
    [Fact]
    public void AStrictViewColumnReadsLikeItsTable()
    {
        AssertType("INT", true, "bigint", null);
        AssertType("", true, "nvarchar", -1);
    }

    [Theory]
    [InlineData("bool", "bit", null)]
    [InlineData("BOOL", "bit", null)]
    [InlineData("sysname", "nvarchar", 128)]
    [InlineData("rowversion", "timestamp", null)]
    public void SqlServerAndOrmNamesGiveWhatSqlServersReaderGives(string declaredType, string expectedStoreType, int? expectedSize)
    {
        AssertType(declaredType, false, expectedStoreType, expectedSize);
    }

    [Theory]
    [InlineData("image", "image", 2147483647)]
    [InlineData("ntext", "ntext", 1073741823)]
    [InlineData("hierarchyid", "hierarchyid", 892)]
    [InlineData("xml", "xml", -1)]
    [InlineData("geography", "geography", -1)]
    [InlineData("geometry", "geometry", -1)]
    public void TypesWithAFixedSqlServerSizeHaveIt(string declaredType, string expectedStoreType, int? expectedSize)
    {
        AssertType(declaredType, false, expectedStoreType, expectedSize);
    }

    [Theory]
    [InlineData("varchar(abc)", "varchar", -1)]
    [InlineData("nvarchar(-5)", "nvarchar", -1)]
    public void ALengthThatIsNotANumberIsMax(string declaredType, string expectedStoreType, int? expectedSize)
    {
        AssertType(declaredType, false, expectedStoreType, expectedSize);
    }

    [Theory]
    [InlineData("nvarchar(50)", "nvarchar", 50)]
    [InlineData("NVARCHAR(50)", "nvarchar", 50)]
    [InlineData("NVarChar ( 50 )", "nvarchar", 50)]
    [InlineData("nvarchar", "nvarchar", -1)]
    [InlineData("nvarchar(max)", "nvarchar", -1)]
    [InlineData("NVARCHAR(MAX)", "nvarchar", -1)]
    [InlineData("varchar(255)", "varchar", 255)]
    [InlineData("varchar", "varchar", -1)]
    [InlineData("char(2)", "char", 2)]
    [InlineData("nchar(10)", "nchar", 10)]
    [InlineData("binary(16)", "binary", 16)]
    [InlineData("varbinary(max)", "varbinary", -1)]
    [InlineData("varbinary(100)", "varbinary", 100)]
    public void SizedLookupTypesKeepTheirLength(string declaredType, string expectedStoreType, int? expectedSize)
    {
        AssertType(declaredType, false, expectedStoreType, expectedSize);
    }

    [Theory]
    [InlineData("decimal(9,2)", "decimal", null)]
    [InlineData("DECIMAL(9, 2)", "decimal", null)]
    [InlineData("DECIMAL(10,5)", "decimal", null)]
    [InlineData("numeric", "numeric", null)]
    [InlineData("NUMERIC", "numeric", null)]
    [InlineData("numeric(18,4)", "numeric", null)]
    [InlineData("money", "money", null)]
    [InlineData("smallmoney", "smallmoney", null)]
    [InlineData("datetime2", "datetime2", null)]
    [InlineData("datetime2(3)", "datetime2", null)]
    [InlineData("datetimeoffset", "datetimeoffset", null)]
    [InlineData("uniqueidentifier", "uniqueidentifier", null)]
    [InlineData("bigint", "bigint", null)]
    [InlineData("smallint", "smallint", null)]
    [InlineData("tinyint", "tinyint", null)]
    [InlineData("bit", "bit", null)]
    [InlineData("float", "float", null)]
    [InlineData("FLOAT", "float", null)]
    [InlineData("DATE", "date", null)]
    [InlineData("DATETIME", "datetime", null)]
    [InlineData("time", "time", null)]
    public void OtherLookupTypesHaveNoSize(string declaredType, string expectedStoreType, int? expectedSize)
    {
        AssertType(declaredType, false, expectedStoreType, expectedSize);
    }

    [Theory]
    [InlineData("VARYING CHARACTER(255)", "nvarchar", 255)]
    [InlineData("varying   character(255)", "nvarchar", 255)]
    [InlineData("NATIVE CHARACTER(70)", "nvarchar", 70)]
    [InlineData("CHARACTER(20)", "nvarchar", 20)]
    [InlineData("VARCHAR2(30)", "nvarchar", 30)]
    [InlineData("CHARACTER", "nvarchar", -1)]
    [InlineData("LONGTEXT", "nvarchar", -1)]
    [InlineData("UNSIGNED BIG INT", "bigint", null)]
    [InlineData("INT2", "bigint", null)]
    [InlineData("INT8", "bigint", null)]
    [InlineData("MEDIUMINT", "bigint", null)]
    [InlineData("TINYBLOB", "varbinary", -1)]
    [InlineData("LONGFLOAT", "float", null)]
    [InlineData("DOUBLE PRECISION(10)", "float", null)]
    [InlineData("STRING", "decimal", null)]
    [InlineData("WHATEVER", "decimal", null)]
    public void UnknownNamesFollowSqlitesAffinityRules(string declaredType, string expectedStoreType, int? expectedSize)
    {
        AssertType(declaredType, false, expectedStoreType, expectedSize);
    }

    [Fact]
    public void TextAndTimestampKeepTheirSqliteMeaningInBothModes()
    {
        AssertType("TEXT", false, "nvarchar", -1);
        AssertType("TEXT", true, "nvarchar", -1);
        AssertType("TIMESTAMP", false, "datetime", null);
        Assert.NotEqual(Lookup.GetTypeId("text"), SqliteTypeMap.MapDeclaredType("TEXT", false).TypeId);
        Assert.NotEqual(Lookup.GetTypeId("timestamp"), SqliteTypeMap.MapDeclaredType("TIMESTAMP", false).TypeId);
        Assert.NotEqual(Lookup.GetTypeId("real"), SqliteTypeMap.MapDeclaredType("REAL", false).TypeId);
    }

    [Fact]
    public void IntegerAndIntAreDifferentOutsideStrictTables()
    {
        Assert.Equal(Lookup.GetTypeId("bigint"), SqliteTypeMap.MapDeclaredType("INTEGER", false).TypeId);
        Assert.Equal(Lookup.GetTypeId("int"), SqliteTypeMap.MapDeclaredType("INT", false).TypeId);
        Assert.Equal(Lookup.GetTypeId("bigint"), SqliteTypeMap.MapDeclaredType("INT", true).TypeId);
    }

    private static void AssertType(string declaredType, bool isStrictTable, string expectedStoreType, int? expectedSize)
    {
        var type = SqliteTypeMap.MapDeclaredType(declaredType, isStrictTable);

        Assert.Equal(Lookup.GetTypeId(expectedStoreType), type.TypeId);
        Assert.Equal(expectedSize, type.Size);
    }
}
