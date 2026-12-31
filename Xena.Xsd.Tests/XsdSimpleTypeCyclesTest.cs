// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Port of go-xslt <code>TestSimpleTypeCyclesTerminate</code> (issue 12): a
/// simple type that reaches itself must neither overflow a walk nor survive
/// compilation. A pure-union cycle is tolerated in XSD 1.0, collapsed to the
/// members that do not lead back; a cycle through a restriction base or a list
/// item type is a circular derivation in both versions; any cycle is one in
/// XSD 1.1.
/// </summary>
[TestClass]
public sealed class XsdSimpleTypeCyclesTest
{
    private const string Circular = "circular";

    private sealed record CycleCase(string Name, string Schema, string Want10, string Want11)
    {}

    private static string Verdicts(CycleCase @case, XsdVersion version, string want)
    {
        Compiled compiled = XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
            @case.Schema +
                                                                                                              "</xs:schema>", null, version);
        if (Circular.Equals(want))
        {
            Assert.AreEqual(Verdict.Invalid, compiled.Verdict, @case.Name + ", " + version);
            Assert.IsTrue(compiled.Message!.Contains("circular simpleType derivation"), @case.Name + ", " + version + ": " + compiled.Message);
            return Circular;
        }
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, @case.Name + ", " + version + ": " + compiled.Message);
        List<string> got = new();
        foreach (var value in new string[] { "x", "7" })
        {
            string instance = @case.Name.Contains("attribute") ? "<e a=\"" + value + "\"/>" : "<e>" + value + "</e>";
            got.Add(XsdTestSupport.Validate(compiled.Schema!, instance) == Verdict.Valid ? "valid" : "invalid");
        }
        return got[0] + "/" + got[1];
    }

    [TestMethod]

    public void TestSimpleTypeCyclesTerminate()
    {
        CycleCase[] cases = { new CycleCase("self as element type", "<xs:simpleType name=\"u\"><xs:union memberTypes=\"u xs:string\"/></xs:simpleType><xs:element name=\"e\" type=\"u\"/>", "valid/valid", Circular),
            new CycleCase("self as attribute type", "<xs:simpleType name=\"u\"><xs:union memberTypes=\"u xs:int\"/></xs:simpleType><xs:element name=\"e\"><xs:complexType><xs:attribute name=\"a\" type=\"u\"/></xs:complexType></xs:element>", "invalid/valid", Circular),
            new CycleCase("self as restriction base with enumeration", "<xs:simpleType name=\"u\"><xs:union memberTypes=\"u xs:string\"/></xs:simpleType><xs:simpleType name=\"v\"><xs:restriction base=\"u\"><xs:enumeration value=\"x\"/></xs:restriction></xs:simpleType><xs:element name=\"e\" type=\"v\"/>", "valid/invalid", Circular),
            new CycleCase("self as list item type", "<xs:simpleType name=\"u\"><xs:union memberTypes=\"u xs:string\"/></xs:simpleType><xs:simpleType name=\"l\"><xs:list itemType=\"u\"/></xs:simpleType><xs:element name=\"e\" type=\"l\"/>", "valid/valid", Circular),
            new CycleCase("self as only member", "<xs:simpleType name=\"u\"><xs:union memberTypes=\"u\"/></xs:simpleType><xs:element name=\"e\" type=\"u\"/>", "invalid/invalid", Circular),
            new CycleCase("two unions (stE110)", "<xs:simpleType name=\"st\"><xs:union memberTypes=\"xs:int xs:string st2\"/></xs:simpleType><xs:simpleType name=\"st2\"><xs:union memberTypes=\"st\"/></xs:simpleType><xs:element name=\"e\" type=\"st2\"/>", "valid/valid", Circular),
            new CycleCase("three unions", "<xs:simpleType name=\"a\"><xs:union memberTypes=\"b xs:int\"/></xs:simpleType><xs:simpleType name=\"b\"><xs:union memberTypes=\"c\"/></xs:simpleType><xs:simpleType name=\"c\"><xs:union memberTypes=\"a xs:string\"/></xs:simpleType><xs:element name=\"e\" type=\"b\"/>", "valid/valid", Circular),
            new CycleCase("inline union naming the enclosing union", "<xs:simpleType name=\"u\"><xs:union><xs:simpleType><xs:union memberTypes=\"u xs:string\"/></xs:simpleType></xs:union></xs:simpleType><xs:element name=\"e\" type=\"u\"/>", "valid/valid", Circular),
            new CycleCase("inline restriction of the enclosing union", "<xs:simpleType name=\"u\"><xs:union memberTypes=\"xs:int\"><xs:simpleType><xs:restriction base=\"u\"/></xs:simpleType></xs:union></xs:simpleType><xs:element name=\"e\" type=\"u\"/>", Circular, Circular),
            new CycleCase("inline list of the enclosing union", "<xs:simpleType name=\"u\"><xs:union memberTypes=\"xs:int\"><xs:simpleType><xs:list itemType=\"u\"/></xs:simpleType></xs:union></xs:simpleType><xs:element name=\"e\" type=\"u\"/>", Circular, Circular),
            new CycleCase("restriction of an inline union naming it", "<xs:simpleType name=\"u\"><xs:restriction><xs:simpleType><xs:union memberTypes=\"u xs:string\"/></xs:simpleType></xs:restriction></xs:simpleType><xs:element name=\"e\" type=\"u\"/>", Circular, Circular),
            new CycleCase("list of an inline union naming it", "<xs:simpleType name=\"u\"><xs:list><xs:simpleType><xs:union memberTypes=\"u xs:string\"/></xs:simpleType></xs:list></xs:simpleType><xs:element name=\"e\" type=\"u\"/>", Circular, Circular) };
        foreach (CycleCase @case in cases)
        {
            Assert.AreEqual(@case.Want10, Verdicts(@case, XsdVersion.V10, @case.Want10), @case.Name + ", XSD 1.0");
            Assert.AreEqual(@case.Want11, Verdicts(@case, XsdVersion.V11, @case.Want11), @case.Name + ", XSD 1.1");
        }
    }

    [TestMethod]

    public void TestCollapsedUnionHasNoCycle()
    {
        Compiled compiled = XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
            "<xs:simpleType name=\"t\"><xs:union memberTypes=\"t xs:int xs:string\"/></xs:simpleType></xs:schema>", null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        XsdSimpleType? type = (XsdSimpleType)compiled.Schema!.types.Get(new XsdName("", "t"))!;
        Assert.AreEqual(2, type!.members.Count);
        Assert.IsTrue(!type.members.Any(x => x == type));
    }
}
