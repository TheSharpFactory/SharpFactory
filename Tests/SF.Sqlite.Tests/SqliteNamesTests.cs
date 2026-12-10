#region Usings
using System;
using System.Collections.Generic;
using Xunit;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The names of the primary, unique and foreign keys (SqliteNames.cs).
/// </summary>
public sealed class SqliteNamesTests
{
    [Theory]
    [InlineData("Store", "PK_Store")]
    [InlineData("Order Line", "PK_Order_Line")]
    [InlineData("Order-Line#1", "PK_Order_Line_1")]
    [InlineData("Table2", "PK_Table2")]
    [InlineData("Ünïcode", "PK__n_code")]
    public void PrimaryKeyNameCleansTheTableName(string tableName, string expected)
    {
        Assert.Equal(expected, SqliteNames.CreatePrimaryKeyName(tableName));
    }

    [Fact]
    public void PrimaryKeyNameNeedsATableName()
    {
        try
        {
            SqliteNames.CreatePrimaryKeyName(null);
            Assert.Fail("ArgumentNullException was expected.");
        }
        catch(ArgumentNullException)
        {
        }
    }

    [Theory]
    [InlineData("Store", "Code", "UK_Store_Code")]
    [InlineData("Person", "First|Last", "UK_Person_First_Last")]
    [InlineData("Order Line", "Line No.|2nd", "UK_Order_Line_Line_No__2nd")]
    public void UniqueKeyNameJoinsTheCleanedColumnsInOrder(string tableName, string columnText, string expected)
    {
        var columnNames = new List<string>(columnText.Split('|'));
        Assert.Equal(expected, SqliteNames.CreateUniqueKeyName(tableName, columnNames));
    }

    [Fact]
    public void UniqueKeyNameKeepsTheColumnOrderOfTheKey()
    {
        var columnNames = new List<string> { "Last", "First" };
        Assert.Equal("UK_Person_Last_First", SqliteNames.CreateUniqueKeyName("Person", columnNames));
    }

    [Fact]
    public void UniqueKeyNameNeedsATableName()
    {
        try
        {
            SqliteNames.CreateUniqueKeyName(null, new List<string> { "Code" });
            Assert.Fail("ArgumentNullException was expected.");
        }
        catch(ArgumentNullException)
        {
        }
    }

    [Fact]
    public void UniqueKeyNameNeedsTheColumns()
    {
        try
        {
            SqliteNames.CreateUniqueKeyName("Store", null);
            Assert.Fail("ArgumentNullException was expected.");
        }
        catch(ArgumentNullException)
        {
        }
    }

    [Fact]
    public void UniqueKeyNameRejectsAnEmptyColumnList()
    {
        try
        {
            SqliteNames.CreateUniqueKeyName("Store", new List<string>());
            Assert.Fail("ArgumentException was expected.");
        }
        catch(ArgumentException)
        {
        }
    }

    [Fact]
    public void UniqueKeyNameRejectsANullColumnName()
    {
        try
        {
            SqliteNames.CreateUniqueKeyName("Store", new List<string> { "Code", null });
            Assert.Fail("ArgumentNullException was expected.");
        }
        catch(ArgumentNullException)
        {
        }
    }

    [Theory]
    [InlineData(1, "FK_Shipment_Warehouse")]
    [InlineData(2, "FK_Shipment_Warehouse_2")]
    [InlineData(10, "FK_Shipment_Warehouse_10")]
    public void ForeignKeyNameAddsTheNumberFromTheSecondOn(int number, string expected)
    {
        Assert.Equal(expected, SqliteNames.CreateForeignKeyName("Shipment", "Warehouse", number));
    }

    [Fact]
    public void ForeignKeyNameCleansSpacesAndDigits()
    {
        Assert.Equal("FK_Order_Line_Sales_Order", SqliteNames.CreateForeignKeyName("Order Line", "Sales Order", 1));
        Assert.Equal("FK_Table2_Store_3", SqliteNames.CreateForeignKeyName("Table2", "Store 3", 1));
        Assert.Equal("FK_Order_Line_Sales_Order_2", SqliteNames.CreateForeignKeyName("Order Line", "Sales-Order", 2));
    }

    [Fact]
    public void ForeignKeyNameRejectsANumberBelowOne()
    {
        try
        {
            SqliteNames.CreateForeignKeyName("Shipment", "Warehouse", 0);
            Assert.Fail("ArgumentOutOfRangeException was expected.");
        }
        catch(ArgumentOutOfRangeException)
        {
        }

        try
        {
            SqliteNames.CreateForeignKeyName("Shipment", "Warehouse", -1);
            Assert.Fail("ArgumentOutOfRangeException was expected.");
        }
        catch(ArgumentOutOfRangeException)
        {
        }
    }

    [Fact]
    public void ForeignKeyNameNeedsBothTableNames()
    {
        try
        {
            SqliteNames.CreateForeignKeyName(null, "Warehouse", 1);
            Assert.Fail("ArgumentNullException was expected.");
        }
        catch(ArgumentNullException)
        {
        }

        try
        {
            SqliteNames.CreateForeignKeyName("Shipment", null, 1);
            Assert.Fail("ArgumentNullException was expected.");
        }
        catch(ArgumentNullException)
        {
        }
    }
}
