#region Usings
using System;
using System.Collections.Generic;
using System.Globalization;
using SF.Models;
#endregion

namespace SF.Sqlite.Tests;

/// <summary>
/// The model comparison of the parity tests: every difference between two models is a text line, so a test can
/// hold the lines against a table of the differences that are allowed.
/// </summary>
public sealed partial class SqliteModelParityTests
{
    private const int _maxTextLength = 60;

    /// <summary>
    /// Compares the Entities and the Views categories of two models. The schema names, the key names, the foreign key
    /// names and the foreign key ids are not compared: the schema is different in each database, a SQLite database
    /// keeps no key names, and the ids are only numbers. Everything else is, and every difference is one line.
    /// </summary>
    private static List<string> CompareModels(Model expected, Model actual)
    {
        var differences = new List<string>();
        CompareCategory(expected, actual, CategoryNames.Entities, "", differences);
        CompareCategory(expected, actual, CategoryNames.Views, "view ", differences);
        CompareForeignKeys(expected, actual, differences);
        return differences;
    }

    private static void CompareCategory(Model expected, Model actual, string categoryName, string prefix, List<string> differences)
    {
        var expectedSchemas = expected.Categories.GetByName(categoryName).Schemas;
        var actualSchemas = actual.Categories.GetByName(categoryName).Schemas;
        if(expectedSchemas.Count != 1 || actualSchemas.Count != 1)
        {
            differences.Add(prefix + "schemas: " + expectedSchemas.Count.ToString(CultureInfo.InvariantCulture) + " -> " + actualSchemas.Count.ToString(CultureInfo.InvariantCulture));
            return;
        }

        AddIfDifferent(differences, prefix + "schema", "Type", expectedSchemas[0].Type.ToString(), actualSchemas[0].Type.ToString());
        var expectedEntities = categoryName == CategoryNames.Entities ? expectedSchemas[0].Entities : expectedSchemas[0].Views;
        var actualEntities = categoryName == CategoryNames.Entities ? actualSchemas[0].Entities : actualSchemas[0].Views;

        var expectedNames = GetEntityNames(expectedEntities);
        var actualNames = GetEntityNames(actualEntities);
        if(!AreSameLists(expectedNames, actualNames))
        {
            differences.Add(prefix + "entities: [" + string.Join(", ", expectedNames) + "] -> [" + string.Join(", ", actualNames) + "]");
            return;
        }

        for(var i = 0; i < expectedEntities.Count; i++)
            CompareEntity(expected, actual, prefix, expectedEntities[i], actualEntities[i], differences);
    }

    private static void CompareEntity(Model expected, Model actual, string prefix, Entity expectedEntity, Entity actualEntity, List<string> differences)
    {
        var owner = prefix + expectedEntity.SN;
        AddIfDifferent(differences, owner, "N", expectedEntity.N, actualEntity.N);
        AddIfDifferent(differences, owner, "HTr", ConvertToText(expectedEntity.HTr), ConvertToText(actualEntity.HTr));
        AddIfDifferent(differences, owner, "HId", ConvertToText(expectedEntity.HId), ConvertToText(actualEntity.HId));
        AddIfDifferent(differences, owner, "PK", DescribeKey(expectedEntity.PK), DescribeKey(actualEntity.PK));
        AddIfDifferent(differences, owner, "UKs", DescribeKeys(expectedEntity.UKs), DescribeKeys(actualEntity.UKs));

        var expectedNavs = DescribeNavProps(expected, expectedEntity);
        var actualNavs = DescribeNavProps(actual, actualEntity);
        if(!AreSameLists(expectedNavs, actualNavs))
            differences.Add(owner + " NPs: [" + string.Join("; ", expectedNavs) + "] -> [" + string.Join("; ", actualNavs) + "]");

        //the properties are matched by store name: a column only one side has is one line ("column present -> absent"),
        //and the columns both sides have must be in the same order
        var actualByName = new Dictionary<string, Property>(StringComparer.Ordinal);
        foreach(var p in actualEntity.Ps)
            actualByName.Add(p.SN, p);

        var expectedByName = new HashSet<string>(StringComparer.Ordinal);
        var expectedMatched = new List<Property>();
        foreach(var p in expectedEntity.Ps)
        {
            expectedByName.Add(p.SN);
            if(actualByName.ContainsKey(p.SN))
                expectedMatched.Add(p);
            else
                AddIfDifferent(differences, owner + "." + p.SN, "column", "present", "absent");
        }

        var actualMatched = new List<Property>();
        foreach(var p in actualEntity.Ps)
        {
            if(expectedByName.Contains(p.SN))
                actualMatched.Add(p);
            else
                AddIfDifferent(differences, owner + "." + p.SN, "column", "absent", "present");
        }

        var expectedOrder = new List<string>();
        foreach(var p in expectedMatched)
            expectedOrder.Add(p.SN);

        var actualOrder = new List<string>();
        foreach(var p in actualMatched)
            actualOrder.Add(p.SN);

        if(!AreSameLists(expectedOrder, actualOrder))
        {
            differences.Add(owner + " properties: [" + string.Join(", ", expectedOrder) + "] -> [" + string.Join(", ", actualOrder) + "]");
            return;
        }

        for(var i = 0; i < expectedMatched.Count; i++)
            CompareProperty(owner, expectedMatched[i], actualMatched[i], differences);
    }

    private static void CompareProperty(string entityOwner, Property expected, Property actual, List<string> differences)
    {
        var owner = entityOwner + "." + expected.SN;
        AddIfDifferent(differences, owner, "N", expected.N, actual.N);
        AddIfDifferent(differences, owner, "TId", ConvertToText(expected.TId), ConvertToText(actual.TId));
        AddIfDifferent(differences, owner, "S", ConvertToText(expected.S), ConvertToText(actual.S));
        AddIfDifferent(differences, owner, "Nul", ConvertToText(expected.Nul), ConvertToText(actual.Nul));
        AddIfDifferent(differences, owner, "Def", ConvertToText(expected.Def), ConvertToText(actual.Def));
        AddIfDifferent(differences, owner, "Ide", ConvertToText(expected.Ide), ConvertToText(actual.Ide));
        AddIfDifferent(differences, owner, "IsComp", ConvertToText(expected.IsComp), ConvertToText(actual.IsComp));
        AddIfDifferent(differences, owner, "IsGen", ConvertToText(expected.IsGen), ConvertToText(actual.IsGen));
    }

    private static void CompareForeignKeys(Model expected, Model actual, List<string> differences)
    {
        var expectedKeys = GetForeignKeysByIdentity(expected);
        var actualKeys = GetForeignKeysByIdentity(actual);
        foreach(var pair in expectedKeys)
        {
            if(!actualKeys.ContainsKey(pair.Key))
            {
                differences.Add("foreign key " + pair.Key + " is missing");
                continue;
            }

            var other = actualKeys[pair.Key];
            AddIfDifferent(differences, "foreign key " + pair.Key, "PMu", pair.Value.PMu, other.PMu);
            AddIfDifferent(differences, "foreign key " + pair.Key, "CMu", pair.Value.CMu, other.CMu);
            AddIfDifferent(differences, "foreign key " + pair.Key, "PKey", DescribeParentKey(expected, pair.Value), DescribeParentKey(actual, other));
        }

        foreach(var pair in actualKeys)
        {
            if(!expectedKeys.ContainsKey(pair.Key))
                differences.Add("foreign key " + pair.Key + " is extra");
        }

        if(expected.FKeys.Count != actual.FKeys.Count)
            differences.Add("foreign key count: " + expected.FKeys.Count.ToString(CultureInfo.InvariantCulture) + " -> " + actual.FKeys.Count.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// A foreign key is told apart by its child table, its parent table and its column pairs in order, not by its name or id.
    /// </summary>
    private static string GetForeignKeyIdentity(FKey fk)
    {
        var pairs = new List<string>();
        foreach(var part in fk.FKParts)
            pairs.Add(part.CCol + "=" + part.PCol);

        return fk.CT + ">" + fk.PT + "(" + string.Join(",", pairs) + ")";
    }

    private static Dictionary<string, FKey> GetForeignKeysByIdentity(Model model)
    {
        var result = new Dictionary<string, FKey>(StringComparer.Ordinal);
        foreach(var fk in model.FKeys)
            result[GetForeignKeyIdentity(fk)] = fk;

        return result;
    }

    /// <summary>
    /// The parent key of a foreign key is told by its columns: the primary key of the parent table, or one of its unique keys.
    /// </summary>
    private static string DescribeParentKey(Model model, FKey fk)
    {
        var parent = FindEntityByStoreName(model, fk.PT);
        if(parent == null)
            return "parent table " + fk.PT + " not found";

        if(parent.PK != null && string.Equals(parent.PK.N, fk.PKey, StringComparison.Ordinal))
            return "PK" + DescribeKey(parent.PK);

        if(parent.UKs != null)
        {
            foreach(var uk in parent.UKs)
            {
                if(string.Equals(uk.N, fk.PKey, StringComparison.Ordinal))
                    return "UK" + DescribeKey(uk);
            }
        }

        return "no key named " + fk.PKey;
    }

    private static Entity FindEntityByStoreName(Model model, string storeName)
    {
        foreach(var schema in model.Categories.GetByName(CategoryNames.Entities).Schemas)
        {
            foreach(var entity in schema.Entities)
            {
                if(string.Equals(entity.SN, storeName, StringComparison.Ordinal))
                    return entity;
            }
        }

        return null;
    }

    private static List<string> DescribeNavProps(Model model, Entity entity)
    {
        var result = new List<string>();
        if(entity.NPs == null)
            return result;

        foreach(var np in entity.NPs)
        {
            var fk = model.FKeys.GetById(np.FKId);
            var other = np.End == NavPropertyEnd.Parent ? fk.PT : fk.CT;
            result.Add(np.N + " " + np.Mul + " " + np.End.ToString() + " -> " + other + " via " + GetForeignKeyIdentity(fk));
        }

        return result;
    }

    private static string DescribeKey(Key key)
    {
        if(key == null)
            return "<none>";

        var names = new List<string>();
        foreach(var p in key.Ps)
            names.Add(p.N);

        return "(" + string.Join(",", names) + ")";
    }

    private static string DescribeKeys(KeyCollection keys)
    {
        var result = new List<string>();
        if(keys != null)
        {
            foreach(var key in keys)
                result.Add(DescribeKey(key));
        }

        //in order: the generator numbers the unique keys by their position
        return string.Join(" ", result);
    }

    private static List<string> GetEntityNames(EntityCollection entities)
    {
        var result = new List<string>();
        foreach(var e in entities)
            result.Add(e.SN);

        return result;
    }

    private static bool AreSameLists(List<string> first, List<string> second)
    {
        if(first.Count != second.Count)
            return false;

        for(var i = 0; i < first.Count; i++)
        {
            if(!string.Equals(first[i], second[i], StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private static void AddIfDifferent(List<string> differences, string owner, string field, string expected, string actual)
    {
        if(!string.Equals(expected, actual, StringComparison.Ordinal))
            differences.Add(FormatDifference(owner, field, Shorten(expected), Shorten(actual)));
    }

    /// <summary>
    /// The one text a difference has, in the comparison and in the table of the allowed differences.
    /// </summary>
    private static string FormatDifference(string owner, string field, string expected, string actual)
    {
        return owner + " " + field + ": " + expected + " -> " + actual;
    }

    private static string Shorten(string value)
    {
        if(value == null || value.Length <= _maxTextLength)
            return value;

        return value.Substring(0, _maxTextLength) + "... (" + value.Length.ToString(CultureInfo.InvariantCulture) + " characters)";
    }

    private static string ConvertToText(object value)
    {
        if(value == null)
            return "<null>";

        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }
}
