// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Numerics;
using System.Text;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for identity constraints (XML Schema 1.1 Part 1, section 3.11.4,
/// Identity-constraint Satisfied): random instances with items carrying an xs:int key, an xs:int
/// reference and an xs:string unique field are validated, and the verdict must equal a Java
/// computation: a key needs the field on every item and distinct values, a unique constraint only
/// distinct values among the items that have the field, and every reference must equal the value
/// of a key (or unique) field. Values compare in the value space, so <code>01</code>,
/// <code>+1</code> and <code> 1</code> are the same xs:int, while the xs:string values
/// <code>a</code> and <code>a </code> differ.
/// </summary>
[TestClass]
public sealed class XsdIdentityConstraintPropertyTest
{
    /// <summary>Key values; null for an absent attribute</summary>
    private static readonly string?[] Ids = { null, "1", "01", " 2", "3", "+1", "x" };
    private static readonly string?[] Refs = { null, "1", "+1", "2", "4", "03" };
    private static readonly string?[] Uniques = { null, "a", "a ", "b", "A" };

    /// <summary>A generated item: its attribute values, each <code>null</code> if absent.</summary>
    private sealed record Item(string? Id, string? Ref, string? U)
    {}

    private static string Schema(bool key)
    {
        return XsdPropertyTestHelper.SchemaStart +
            "<xs:element name=\"r\"><xs:complexType><xs:sequence>" +
            "<xs:element name=\"item\" minOccurs=\"0\" maxOccurs=\"unbounded\"><xs:complexType>" +
            "<xs:attribute name=\"id\" type=\"xs:int\"/><xs:attribute name=\"ref\" type=\"xs:int\"/>" +
            "<xs:attribute name=\"u\" type=\"xs:string\"/></xs:complexType></xs:element>" +
            "</xs:sequence></xs:complexType>" +
            (key ? "<xs:key" : "<xs:unique") +
            " name=\"k\"><xs:selector xpath=\"item\"/><xs:field xpath=\"@id\"/>" +
            (key ? "</xs:key>" : "</xs:unique>") +
            "<xs:keyref name=\"kr\" refer=\"k\"><xs:selector xpath=\"item\"/><xs:field xpath=\"@ref\"/></xs:keyref>" +
            "<xs:unique name=\"uq\"><xs:selector xpath=\"item\"/><xs:field xpath=\"@u\"/></xs:unique>" +
            "</xs:element>" +
            XsdPropertyTestHelper.SchemaEnd;
    }

    private static Generator<Item> Items()
    {
        return Generators.Lists(Generators.Ints(0, 6), 3, 3)
                                          .Map(draws => new Item(Ids![draws[0] % Ids.Length], Refs![draws[1] % Refs.Length], Uniques![draws[2] % Uniques.Length]));
    }

    private static string Instance(List<Item> items)
    {
        StringBuilder sb = new StringBuilder("<r>");
        foreach (var item in items)
        {
            sb.Append("<item");
            if (item.Id != null)
                sb.Append(" id=\"").Append(item.Id).Append('"');
            if (item.Ref != null)
                sb.Append(" ref=\"").Append(item.Ref).Append('"');
            if (item.U != null)
                sb.Append(" u=\"").Append(item.U).Append('"');
            sb.Append("/>");
        }
        return sb.Append("</r>").ToString();
    }


    private static BigInteger? Int(string lexical)
    {
        string s = lexical.Strip();
        if (!s.Matches("[+-]?[0-9]+"))
            return null;
        return BigInteger.Parse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    }

    private static bool IsExpectedValid(List<Item> items, bool key)
    {
        HashSet<BigInteger> iDs = new();
        HashSet<string> uniques = new();
        foreach (var item in items)
        {
            if (item.Id == null)
            {
                if (key)
                    return false;
            }
            else
            {
                BigInteger? id = Int(item.Id);
                if (id == null || !iDs.Add(id.Value))
                    return false;
            }
            if (item.Ref != null && Int(item.Ref) == null)
                return false;
            if (item.U != null && !uniques.Add(item.U))
                return false;
        }
        foreach (var item in items)
            if (item.Ref != null && !iDs.Contains(Int(item.Ref)!.Value))
                return false;
        return true;
    }

    /// <summary>
    /// Model property: the verdict of an instance with key (or unique), keyref and unique constraints
    /// equals the Java computation of missing fields, duplicates and dangling references, under both
    /// versions.
    /// </summary>
    [TestMethod]
    public void TestIdentityConstraints()
    {
        XsdSchema[]? keySchemas = XsdPropertyTestHelper.CompileBoth(Schema(true));
        XsdSchema[]? uniqueSchemas = XsdPropertyTestHelper.CompileBoth(Schema(false));
        Assert.IsNotNull(keySchemas);
        Assert.IsNotNull(uniqueSchemas);
        new PropertyChecker().SetTries(500).ForAll(Generators.Booleans(), Generators.Lists(Items(), 0, 6), (key, items) => {
            bool keyFlag = key;
            XsdSchema[] schemas = keyFlag ? keySchemas : uniqueSchemas;
            string instance = Instance(items);
            bool expected = IsExpectedValid(items, keyFlag);
            Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidInstance(schemas[0], instance)), (keyFlag ? "key " : "unique ") + instance + " (1.0)");
            Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidInstance(schemas[1], instance)), (keyFlag ? "key " : "unique ") + instance + " (1.1)");
        });
    }

    /// <summary>
    /// Model property for a key with two fields: every item needs both fields, and the pairs of
    /// values (an xs:int and an xs:string) must be distinct.
    /// </summary>
    [TestMethod]
    public void TestCompositeKey()
    {
        string schema = XsdPropertyTestHelper.SchemaStart +
            "<xs:element name=\"r\"><xs:complexType><xs:sequence>" +
            "<xs:element name=\"item\" minOccurs=\"0\" maxOccurs=\"unbounded\"><xs:complexType>" +
            "<xs:attribute name=\"id\" type=\"xs:int\"/><xs:attribute name=\"ref\" type=\"xs:int\"/>" +
            "<xs:attribute name=\"u\" type=\"xs:string\"/></xs:complexType></xs:element>" +
            "</xs:sequence></xs:complexType>" +
            "<xs:key name=\"k\"><xs:selector xpath=\"item\"/><xs:field xpath=\"@id\"/><xs:field xpath=\"@u\"/></xs:key>" +
            "</xs:element>" +
            XsdPropertyTestHelper.SchemaEnd;
        XsdSchema[]? schemas = XsdPropertyTestHelper.CompileBoth(schema);
        Assert.IsNotNull(schemas);
        new PropertyChecker().SetTries(300).ForAll(Generators.Lists(Items(), 0, 6), items => {
            string instance = Instance(items);
            bool expected = true;
            HashSet<string> tuples = new();
            foreach (var item in items)
            {
                if (item.Id == null || item.U == null || (item.Ref != null && Int(item.Ref) == null))
                {
                    expected = false;
                    break;
                }
                BigInteger? id = Int(item.Id);
                if (id == null || !tuples.Add(id + "|" + item.U))
                {
                    expected = false;
                    break;
                }
            }
            Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidInstance(schemas[0], instance)), instance + " (1.0)");
            Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidInstance(schemas[1], instance)), instance + " (1.1)");
        });
    }
}
