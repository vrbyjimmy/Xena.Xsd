// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// The schema-for-schemas content model of complexType, simpleContent and
/// complexContent, and the position of schema-for-schemas errors (go-xslt
/// <code>content_grammar_test.go</code>, <code>located_test.go</code>). Only the
/// line is compared: a node position here is where the SAX parser reports the
/// end of the start tag, so the column differs from go-xslt's.
/// </summary>
[TestClass]
public sealed class XsdContentGrammarTest
{
    private const string Head = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n";
    private const string Tail = "\n</xs:schema>";
    private const string ErrElementContent = "s4s-elt-invalid-content.1";

    private sealed record Rejected(string Name, string Ct, int Line, bool InV10)
    {}

    private static readonly Rejected[] RejectedCases = { new Rejected("assert next to simpleContent", "<xs:complexType name=\"t\">\n  <xs:simpleContent><xs:extension base=\"xs:integer\"/></xs:simpleContent>\n  <xs:assert test=\". ge 2\"/>\n</xs:complexType>", 4, false),
        new Rejected("attribute next to simpleContent", "<xs:complexType name=\"t\">\n  <xs:simpleContent><xs:extension base=\"xs:integer\"/></xs:simpleContent>\n  <xs:attribute name=\"a\"/>\n</xs:complexType>", 4, true),
        new Rejected("openContent next to simpleContent", "<xs:complexType name=\"t\">\n  <xs:simpleContent><xs:extension base=\"xs:integer\"/></xs:simpleContent>\n  <xs:openContent><xs:any/></xs:openContent>\n</xs:complexType>", 4, false),
        new Rejected("openContent after complexContent", "<xs:complexType name=\"t\">\n  <xs:complexContent><xs:extension base=\"xs:anyType\"/></xs:complexContent>\n  <xs:openContent><xs:any/></xs:openContent>\n</xs:complexType>", 4, false),
        new Rejected("attribute next to complexContent", "<xs:complexType name=\"t\">\n  <xs:complexContent><xs:extension base=\"xs:anyType\"/></xs:complexContent>\n  <xs:attribute name=\"a\"/>\n</xs:complexType>", 4, true),
        new Rejected("anyAttribute next to complexContent", "<xs:complexType name=\"t\">\n  <xs:complexContent><xs:extension base=\"xs:anyType\"/></xs:complexContent>\n  <xs:anyAttribute/>\n</xs:complexType>", 4, true),
        new Rejected("attributeGroup before simpleContent", "<xs:attributeGroup name=\"g\"/>\n<xs:complexType name=\"t\">\n  <xs:attributeGroup ref=\"g\"/>\n  <xs:simpleContent><xs:extension base=\"xs:integer\"/></xs:simpleContent>\n</xs:complexType>", 4, true),
        new Rejected("particle next to complexContent", "<xs:complexType name=\"t\">\n  <xs:complexContent><xs:extension base=\"xs:anyType\"/></xs:complexContent>\n  <xs:sequence/>\n</xs:complexType>", 4, true),
        new Rejected("two simpleContents", "<xs:complexType name=\"t\">\n  <xs:simpleContent><xs:extension base=\"xs:integer\"/></xs:simpleContent>\n  <xs:simpleContent><xs:extension base=\"xs:integer\"/></xs:simpleContent>\n</xs:complexType>", 4, true),
        new Rejected("simpleContent and complexContent", "<xs:complexType name=\"t\">\n  <xs:simpleContent><xs:extension base=\"xs:integer\"/></xs:simpleContent>\n  <xs:complexContent><xs:extension base=\"xs:anyType\"/></xs:complexContent>\n</xs:complexType>", 4, true),
        new Rejected("two model groups", "<xs:complexType name=\"t\">\n  <xs:sequence/>\n  <xs:choice/>\n</xs:complexType>", 4, true),
        new Rejected("two openContents", "<xs:complexType name=\"t\">\n  <xs:openContent><xs:any/></xs:openContent>\n  <xs:openContent><xs:any/></xs:openContent>\n</xs:complexType>", 4, false),
        new Rejected("extension and restriction in simpleContent", "<xs:complexType name=\"t\">\n  <xs:simpleContent>\n    <xs:extension base=\"xs:integer\"/>\n    <xs:restriction base=\"xs:integer\"/>\n  </xs:simpleContent>\n</xs:complexType>", 5, true),
        new Rejected("two extensions in complexContent", "<xs:complexType name=\"t\">\n  <xs:complexContent>\n    <xs:extension base=\"xs:anyType\"/>\n    <xs:extension base=\"xs:anyType\"/>\n  </xs:complexContent>\n</xs:complexType>", 5, true),
        new Rejected("empty simpleContent", "<xs:complexType name=\"t\">\n  <xs:simpleContent/>\n</xs:complexType>", 3, true),
        new Rejected("anonymous type in an element", "<xs:element name=\"n\">\n <xs:complexType>\n  <xs:simpleContent><xs:extension base=\"xs:integer\"/></xs:simpleContent>\n  <xs:assert test=\". ge 2\"/>\n </xs:complexType>\n</xs:element>", 5, false) };

    private static XsdInvalidException CompileInvalid(string schema, XsdVersion version)
    {
        try
        {
            XsdSchema.Compile([XsdSchemaSource.OfText(schema, null)], version, null);
        }
        catch (XsdInvalidException ex)
        {
            return ex;
        }
        catch (XsdUnsupportedException ex)
        {
            Assert.Fail("Unsupported, want a verdict: " + ex.Message);
        }
        Assert.Fail("Accepted, want a schema error");
        return null;
    }

    [TestMethod]

    public void TestComplexTypeContentGrammar()
    {
        foreach (Rejected @case in RejectedCases)
            foreach (var version in new XsdVersion[] { XsdVersion.V10, XsdVersion.V11 })
            {
                XsdInvalidException ex = CompileInvalid(Head + @case.Ct + Tail, version);
                if (version == XsdVersion.V10 && !@case.InV10)
                {
                    // An element XSD 1.0 does not have: refused by its own check
                    continue;
                }
                Assert.AreEqual(ErrElementContent, ex.Error.Code, @case.Name + " " + version);
                Assert.AreEqual(@case.Line, ex.Error.Line, @case.Name + " " + version);
            }
    }

    [TestMethod]

    public void TestLegalArrangements()
    {
        // assert and openContent are XSD 1.1 only
        string[] accepted11 = { "<xs:complexType name=\"b\"><xs:simpleContent><xs:extension base=\"xs:integer\"/></xs:simpleContent></xs:complexType><xs:complexType name=\"t\"><xs:annotation/><xs:simpleContent><xs:restriction base=\"b\"><xs:minInclusive value=\"1\"/><xs:assert test=\"true()\"/></xs:restriction></xs:simpleContent></xs:complexType>",
            "<xs:complexType name=\"t\"><xs:annotation/><xs:openContent mode=\"interleave\"><xs:any/></xs:openContent><xs:sequence><xs:element name=\"e\" minOccurs=\"0\"/></xs:sequence><xs:attribute name=\"a\"/><xs:anyAttribute/><xs:assert test=\"true()\"/><xs:assert test=\"true()\"/></xs:complexType>" };
        string[] acceptedBoth = { "<xs:complexType name=\"t\"><xs:annotation/><xs:complexContent><xs:extension base=\"xs:anyType\"><xs:sequence/><xs:attribute name=\"a\"/></xs:extension></xs:complexContent></xs:complexType>",
            "<xs:complexType name=\"t\"/>",
            "<xs:group name=\"g\"><xs:sequence/></xs:group><xs:attributeGroup name=\"ag\"/><xs:complexType name=\"t\"><xs:group ref=\"g\"/><xs:attributeGroup ref=\"ag\"/></xs:complexType>" };
        foreach (var s in accepted11)
        {
            Compiled compiled = XsdTestSupport.Compile(Head + s + Tail, null, XsdVersion.V11);
            Assert.AreEqual(Verdict.Valid, compiled.Verdict, s + ": " + compiled.Message);
        }
        foreach (var s in acceptedBoth)
            foreach (var version in new XsdVersion[] { XsdVersion.V10, XsdVersion.V11 })
            {
                Compiled compiled = XsdTestSupport.Compile(Head + s + Tail, null, version);
                Assert.AreEqual(Verdict.Valid, compiled.Verdict, s + " " + version + ": " + compiled.Message);
            }
    }

    [TestMethod]

    public void TestMisplacedAssertionElements()
    {
        string[] rejected = { "<xs:element name=\"e\"><xs:assert test=\"true()\"/></xs:element>",
            "<xs:simpleType name=\"s\"><xs:restriction base=\"xs:int\"><xs:assert test=\"true()\"/></xs:restriction></xs:simpleType>",
            "<xs:simpleType name=\"s\"><xs:assert test=\"true()\"/><xs:restriction base=\"xs:int\"/></xs:simpleType>",
            "<xs:complexType name=\"t\"><xs:complexContent><xs:restriction base=\"xs:anyType\"><xs:assertion test=\"true()\"/></xs:restriction></xs:complexContent></xs:complexType>",
            "<xs:complexType name=\"t\"><xs:simpleContent><xs:extension base=\"xs:int\"><xs:assertion test=\"true()\"/></xs:extension></xs:simpleContent></xs:complexType>",
            "<xs:complexType name=\"t\"><xs:assertion test=\"true()\"/></xs:complexType>",
            "<xs:element name=\"e\"><xs:assertion test=\"true()\"/></xs:element>" };
        foreach (var s in rejected)
            Assert.IsNotNull(CompileInvalid(Head + s + Tail, XsdVersion.V11), s);
    }

    [TestMethod]

    public void TestSchemaErrorPosition()
    {
        string schema = Head + "  <xs:element name=\"n\">\n" + "    <xs:complexType foo=\"1\"/>\n" + "  </xs:element>\n</xs:schema>";
        XsdInvalidException ex = CompileInvalid(schema, XsdVersion.V11);
        Assert.AreEqual(3, ex.Error.Line);
        Assert.AreNotEqual(0, ex.Error.Column);
    }
}
