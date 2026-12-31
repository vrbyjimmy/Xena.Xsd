// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Value;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// The value checks of simple types, beyond the table of XsdFacetTest:
/// the primitive lexical spaces, the value-space equality of fixed values and
/// the bounded walks over cyclic unions (go-xslt issue 12).
/// </summary>
[TestClass]
public sealed class XsdSimpleTypeValidatorTest
{
    private const string Xs = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";

    private static XsdSimpleType Type(string body, XsdVersion version)
    {
        Compiled compiled = XsdTestSupport.Compile(Xs + body + "</xs:schema>", null, version);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        return (XsdSimpleType)compiled.Schema!.types.Get(new XsdName("", "t"))!;
    }

    private static bool ValidImpl(XsdSimpleType type, string value, XsdVersion version)
    {
        try
        {
            XsdSimpleTypeValidator.Validate(type, value, version);
            return true;
        }
        catch (XsdInvalidException)
        {
            return false;
        }
    }

    private static bool Lexical(AtomicType prim, string value, XsdVersion version)
    {
        try
        {
            XsdSimpleTypeValidator.CheckPrimitiveLexical(prim, value, version);
            return true;
        }
        catch (XsdInvalidException)
        {
            return false;
        }
    }

    [TestMethod]

    public void TestPrimitiveLexical()
    {
        Assert.IsTrue(Lexical(AtomicType.Integer, "+12", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.Integer, "1.5", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Integer, "123456789012345678901234567890", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Byte, "127", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.Byte, "128", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.UnsignedByte, "-1", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.UnsignedLong, "18446744073709551615", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.UnsignedLong, "18446744073709551616", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.PositiveInteger, "0", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.NegativeInteger, "-1", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Decimal, ".5", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Decimal, "5.", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.Decimal, "1/2", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.Decimal, ".", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Double, "1e400", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Double, "-INF", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Float, "NaN", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.Double, "1e", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Date, "2024-02-29", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.Date, "2023-02-29", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Boolean, "1", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.Boolean, "yes", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.HexBinary, "0aFF", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.HexBinary, "0aF", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Base64Binary, "AQ==", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.Base64Binary, "AQ=", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.NCName, "a.b-c", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.NCName, "a:b", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Name, "a:b", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.NmToken, "1:2", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.Language, "en-GB", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.Language, "toolonglanguage", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.QName, "p:a", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.QName, "a:b:c", XsdVersion.V11));
        Assert.IsTrue(Lexical(AtomicType.String, "anything\u0001goes", XsdVersion.V11));
    }

    [TestMethod]

    public void TestFixedEqual()
    {
        XsdSimpleType @decimal = Type("<xs:simpleType name=\"t\"><xs:restriction base=\"xs:decimal\"/></xs:simpleType>", XsdVersion.V11);
        Assert.IsTrue(XsdSimpleTypeValidator.FixedEqual(@decimal, "2", null, " 2.0 ", null, XsdVersion.V11));
        Assert.IsFalse(XsdSimpleTypeValidator.FixedEqual(@decimal, "2", null, "3", null, XsdVersion.V11));
        XsdSimpleType @string = Type("<xs:simpleType name=\"t\"><xs:restriction base=\"xs:string\"/></xs:simpleType>", XsdVersion.V11);
        Assert.IsTrue(XsdSimpleTypeValidator.FixedEqual(@string, "   1  2", null, "   1  2", null, XsdVersion.V11));
        Assert.IsFalse(XsdSimpleTypeValidator.FixedEqual(@string, "   1  2", null, " 1 2", null, XsdVersion.V11));
        XsdSimpleType list = Type("<xs:simpleType name=\"t\"><xs:list itemType=\"xs:int\"/></xs:simpleType>", XsdVersion.V11);
        Assert.IsTrue(XsdSimpleTypeValidator.FixedEqual(list, "1 02", null, " 01   2 ", null, XsdVersion.V11));
        Assert.IsFalse(XsdSimpleTypeValidator.FixedEqual(list, "1 2", null, "1 2 3", null, XsdVersion.V11));
        XsdSimpleType union = Type("<xs:simpleType name=\"t\"><xs:union memberTypes=\"xs:int xs:boolean\"/></xs:simpleType>", XsdVersion.V11);
        Assert.IsTrue(XsdSimpleTypeValidator.FixedEqual(union, "1", null, "01", null, XsdVersion.V11));
        // 1 is an int, true a boolean: different members
        Assert.IsFalse(XsdSimpleTypeValidator.FixedEqual(union, "1", null, "true", null, XsdVersion.V11));
        Assert.IsNotNull(XsdSimpleTypeValidator.FirstMemberRaw(union, "true", XsdVersion.V11));
        Assert.IsNull(XsdSimpleTypeValidator.FirstMemberRaw(union, "x", XsdVersion.V11));
    }

    [TestMethod]

    public void TestUnionRestrictionChain()
    {
        // A restriction of a restricted union keeps the facets of every step of
        // its base chain (an enumeration value must be in the value space of the
        // base, so the enumeration is on the base and the pattern on the type)
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            XsdSimpleType type = Type("<xs:simpleType name='u0'><xs:union memberTypes='xs:int xs:boolean'/></xs:simpleType>" +
                "<xs:simpleType name='u1'><xs:restriction base='u0'>" +
                "<xs:enumeration value='true'/><xs:enumeration value='12'/>" +
                "</xs:restriction></xs:simpleType>" +
                "<xs:simpleType name='t'><xs:restriction base='u1'><xs:pattern value='[0-9]+'/></xs:restriction></xs:simpleType>", version);
            Assert.IsTrue(ValidImpl(type, "12", XsdVersion.V11));
            Assert.IsFalse(ValidImpl(type, "true", XsdVersion.V11));
            Assert.IsFalse(ValidImpl(type, "13", XsdVersion.V11));
        }
        // An enumeration value outside the value space of the base union is a
        // schema error (Datatypes 4.3.5.5)
        foreach (var version in Enum.GetValues<XsdVersion>())
            Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Compile(Xs +
                "<xs:simpleType name='u0'><xs:union memberTypes='xs:int xs:boolean'/></xs:simpleType>" +
                "<xs:simpleType name='u1'><xs:restriction base='u0'><xs:pattern value='[0-9]+'/></xs:restriction></xs:simpleType>" +
                "<xs:simpleType name='t'><xs:restriction base='u1'><xs:enumeration value='true'/></xs:restriction></xs:simpleType>" +
                "</xs:schema>", null, version)
                                                                    .Verdict);
    }

    [TestMethod]

    public void TestCyclicUnion()
    {
        // XSD 1.0 tolerates a pure-union cycle (stE110); the member walks end
        XsdSimpleType self = Type("<xs:simpleType name=\"t\"><xs:union memberTypes=\"t xs:int\"/></xs:simpleType>", XsdVersion.V10);
        Assert.IsTrue(ValidImpl(self, "12", XsdVersion.V10));
        Assert.IsFalse(ValidImpl(self, "x", XsdVersion.V10));
        Assert.IsNotNull(XsdSimpleTypeValidator.FirstMemberRaw(self, "12", XsdVersion.V10));
        Assert.IsTrue(XsdSimpleTypeValidator.FixedEqual(self, "12", null, "012", null, XsdVersion.V10));
        XsdSimpleType pair = Type("<xs:simpleType name=\"t\"><xs:union memberTypes=\"u xs:int\"/></xs:simpleType>" +
            "<xs:simpleType name=\"u\"><xs:union memberTypes=\"t xs:boolean\"/></xs:simpleType>", XsdVersion.V10);
        Assert.IsTrue(ValidImpl(pair, "true", XsdVersion.V10));
        Assert.IsTrue(ValidImpl(pair, "7", XsdVersion.V10));
        Assert.IsFalse(ValidImpl(pair, "x", XsdVersion.V10));
        Assert.IsTrue(XsdSimpleTypeValidator.FixedEqual(pair, "7", null, "07", null, XsdVersion.V10));
        // The cycle collapses to the members that do not lead back, in member
        // order (boolean, int), so "1" is the boolean true like "true"
        Assert.IsTrue(XsdSimpleTypeValidator.FixedEqual(pair, "true", null, "1", null, XsdVersion.V10));
        Assert.IsFalse(XsdSimpleTypeValidator.FixedEqual(pair, "true", null, "2", null, XsdVersion.V10));
        // Many members that all lead back: linear, not exponential
        StringBuilder sb = new StringBuilder("<xs:simpleType name=\"t\"><xs:union memberTypes=\"");
        for (int i = 0; i < 40; i++)
            sb.Append("t ");
        sb.Append("xs:int\"/></xs:simpleType>");
        XsdSimpleType wide = Type(sb.ToString(), XsdVersion.V10);
        Assert.IsTrue(ValidImpl(wide, "5", XsdVersion.V10));
        Assert.IsFalse(ValidImpl(wide, "x", XsdVersion.V10));
    }

    [TestMethod]

    public void TestQNameBinding()
    {
        XsdSimpleType qName = Type("<xs:simpleType name=\"t\"><xs:restriction base=\"xs:QName\"/></xs:simpleType>", XsdVersion.V11);
        // Without a node only the shape is checked
        Assert.IsTrue(ValidImpl(qName, "p:a", XsdVersion.V11));
        Assert.IsFalse(ValidImpl(qName, "a:b:c", XsdVersion.V11));
    }

    private static Verdict SchemaVerdict(string body, XsdVersion version)
    {
        return XsdTestSupport.Compile(Xs + body + "</xs:schema>", null, version).Verdict;
    }

    private static bool InstanceValid(string elementType, string instance, XsdVersion version)
    {
        Compiled compiled = XsdTestSupport.Compile(Xs + "<xs:element name=\"e\">" + elementType + "</xs:element></xs:schema>", null, version);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        return compiled.Schema!.ValidateText(instance).Valid;
    }

    /// <summary>
    /// XSD 1.0 has no <code>+INF</code> for xs:float and xs:double and no year 0000 in the date
    /// family. The rule applies wherever an atomic value is checked: list items, union members,
    /// facet values and value constraints, not only the top-level type of an element or attribute.
    /// </summary>
    [TestMethod]
    public void TestXsd10LexicalRules()
    {
        foreach (var prim in new AtomicType[] { AtomicType.Double, AtomicType.Float })
        {
            Assert.IsFalse(Lexical(prim, "+INF", XsdVersion.V10));
            Assert.IsTrue(Lexical(prim, "+INF", XsdVersion.V11));
            Assert.IsTrue(Lexical(prim, "INF", XsdVersion.V10));
            Assert.IsTrue(Lexical(prim, "-INF", XsdVersion.V10));
        }
        Assert.IsFalse(Lexical(AtomicType.Date, "0000-01-01", XsdVersion.V10));
        Assert.IsTrue(Lexical(AtomicType.Date, "0000-01-01", XsdVersion.V11));
        Assert.IsFalse(Lexical(AtomicType.DateTime, "-0000-01-01T00:00:00", XsdVersion.V10));
        Assert.IsFalse(Lexical(AtomicType.GYear, "0000", XsdVersion.V10));
        Assert.IsFalse(Lexical(AtomicType.GYearMonth, "0000-12", XsdVersion.V10));
        Assert.IsTrue(Lexical(AtomicType.GYear, "0001", XsdVersion.V10));

        string list = "<xs:simpleType><xs:list itemType=\"xs:double\"/></xs:simpleType>";
        string union = "<xs:simpleType><xs:union memberTypes=\"xs:double xs:boolean\"/></xs:simpleType>";
        string dateList = "<xs:simpleType><xs:list itemType=\"xs:date\"/></xs:simpleType>";
        string yearUnion = "<xs:simpleType><xs:union memberTypes=\"xs:gYear xs:boolean\"/></xs:simpleType>";
        Assert.IsFalse(InstanceValid(list, "<e>1 +INF</e>", XsdVersion.V10));
        Assert.IsTrue(InstanceValid(list, "<e>1 +INF</e>", XsdVersion.V11));
        Assert.IsFalse(InstanceValid(union, "<e>+INF</e>", XsdVersion.V10));
        Assert.IsTrue(InstanceValid(union, "<e>+INF</e>", XsdVersion.V11));
        Assert.IsFalse(InstanceValid(dateList, "<e>0000-01-01</e>", XsdVersion.V10));
        Assert.IsTrue(InstanceValid(dateList, "<e>0000-01-01</e>", XsdVersion.V11));
        Assert.IsFalse(InstanceValid(yearUnion, "<e>0000</e>", XsdVersion.V10));
        Assert.IsTrue(InstanceValid(yearUnion, "<e>0000</e>", XsdVersion.V11));

        foreach (var body in new string[] { "<xs:simpleType name=\"t\"><xs:restriction base=\"xs:double\"><xs:enumeration value=\"+INF\"/></xs:restriction></xs:simpleType>", "<xs:simpleType name=\"t\"><xs:restriction base=\"xs:double\"><xs:maxInclusive value=\"+INF\"/></xs:restriction></xs:simpleType>", "<xs:element name=\"e\" type=\"xs:double\" default=\"+INF\"/>", "<xs:simpleType name=\"t\"><xs:restriction base=\"xs:date\"><xs:enumeration value=\"0000-01-01\"/></xs:restriction></xs:simpleType>" })
        {
            Assert.AreEqual(Verdict.Invalid, SchemaVerdict(body, XsdVersion.V10), body);
            Assert.AreEqual(Verdict.Valid, SchemaVerdict(body, XsdVersion.V11), body);
        }
    }
}
