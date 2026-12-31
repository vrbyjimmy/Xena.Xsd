// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Test class for XsdContentSubset: the XSD 1.1 restriction by what the
/// content models match (Content Type Restricts, XSD 1.1 Part 1 section
/// 3.4.6.4), its message and its fallback to the particle comparison.
/// </summary>
[TestClass]
public sealed class XsdContentSubsetTest
{
    private const string ElA = "<xs:element name=\"a\" type=\"xs:string\"/>";
    private const string ElB = "<xs:element name=\"b\" type=\"xs:string\"/>";

    /// <summary>A schema with type A of the base content and type R restricting it.</summary>
    private static string Schema(string @base, string derived)
    {
        return XsdTestSupport.ReprSchema("<xs:complexType name=\"A\">" +
            @base +
                                                                            "</xs:complexType><xs:complexType name=\"R\"><xs:complexContent>" +
                                                                                "<xs:restriction base=\"A\">" +
                                                                                derived +
                                                                                "</xs:restriction></xs:complexContent></xs:complexType>");
    }

    [TestMethod]

    public void TestRefusedChildrenAreNamed()
    {
        Compiled c = XsdTestSupport.Compile(Schema("<xs:sequence>" + ElA + ElB + "</xs:sequence>", "<xs:sequence>" + ElB + ElA + "</xs:sequence>"), null, XsdVersion.V11);
        Assert.AreEqual(Verdict.Invalid, c.Verdict);
        Assert.IsTrue(c.Message!.Contains("which does not allow the children b, a"), c.Message);
    }

    [TestMethod]

    public void TestRefusedEmptyContent()
    {
        Compiled c = XsdTestSupport.Compile(Schema("<xs:sequence>" + ElA + "</xs:sequence>", "<xs:choice minOccurs=\"0\">" + ElA + "</xs:choice>"), null, XsdVersion.V11);
        Assert.AreEqual(Verdict.Invalid, c.Verdict);
        Assert.IsTrue(c.Message!.Contains("which does not allow empty content"), c.Message);
    }

    [TestMethod]

    public void TestAllCountsAreCompared()
    {
        // Two optional members against one member with room for both
        string @base = "<xs:all>" +
            "<xs:element name=\"a\" type=\"xs:string\" minOccurs=\"0\" maxOccurs=\"3\"/>" +
            "<xs:element name=\"b\" type=\"xs:string\" minOccurs=\"0\"/></xs:all>";
        Assert.AreEqual(Verdict.Valid, XsdTestSupport.Compile(Schema(@base, "<xs:sequence><xs:element name=\"a\" type=\"xs:string\" maxOccurs=\"3\"/></xs:sequence>"), null, XsdVersion.V11)
                                                                .Verdict);
        Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Compile(Schema(@base, "<xs:sequence><xs:element name=\"a\" type=\"xs:string\" maxOccurs=\"4\"/></xs:sequence>"), null, XsdVersion.V11)
                                                                .Verdict);
    }

    [TestMethod]

    public void TestLargeBoundsFallBackToParticles()
    {
        // Bounds beyond what the automata unroll: the particles are compared
        string @base = "<xs:sequence><xs:element name=\"a\" type=\"xs:string\" maxOccurs=\"500\"/></xs:sequence>";
        Assert.AreEqual(Verdict.Valid, XsdTestSupport.Compile(Schema(@base, "<xs:sequence><xs:element name=\"a\" type=\"xs:string\" maxOccurs=\"400\"/></xs:sequence>"), null, XsdVersion.V11)
                                                                .Verdict);
        Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Compile(Schema(@base, "<xs:sequence><xs:element name=\"a\" type=\"xs:string\" maxOccurs=\"600\"/></xs:sequence>"), null, XsdVersion.V11)
                                                                .Verdict);
    }

    [TestMethod]

    public void TestWildcardTakesWhatTheModelLeaves()
    {
        // The derived model names an element the base takes with a lax wildcard
        string @base = "<xs:sequence><xs:any processContents=\"lax\" maxOccurs=\"unbounded\"/></xs:sequence>";
        Assert.AreEqual(Verdict.Valid, XsdTestSupport.Compile(Schema(@base, "<xs:sequence>" + ElA + ElB + "</xs:sequence>"), null, XsdVersion.V11)
                                                                .Verdict);
        // A skip wildcard does not restrict a lax one
        Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Compile(Schema(@base, "<xs:sequence><xs:any processContents=\"skip\" maxOccurs=\"unbounded\"/></xs:sequence>"), null, XsdVersion.V11)
                                                                .Verdict);
    }
}
