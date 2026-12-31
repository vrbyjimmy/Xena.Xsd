// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Composition of schemas from several documents: xs:include (chameleon
/// include), xs:import, xs:redefine, XSD 1.1 xs:override, conditional
/// inclusion (vc:*), and xsi:schemaLocation hints. Ported from go-xslt
/// <code>imports_override_test.go</code> and <code>xsd_test.go</code>.
/// </summary>
[TestClass]
public sealed class XsdSchemaCompositionTest
{
    private const string XsTns = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"urn:t\" xmlns:t=\"urn:t\">";
    private const string XsNoNs = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";
    private const string Xsi = "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"";
    private static readonly int VerBoth = XsdTestSupport.VerBoth;
    private static readonly int Ver10 = XsdTestSupport.Ver10;
    private static readonly int Ver11 = XsdTestSupport.Ver11;

    private static readonly Case[] Cases = {
        new Case("chameleon-include", VerBoth, XsTns + "<xs:include schemaLocation=\"common.xsd\"/><xs:element name=\"root\" type=\"t:Code\"/></xs:schema>", true, new DocCheck("<t:item xmlns:t=\"urn:t\">ab</t:item>", true), new DocCheck("<t:item xmlns:t=\"urn:t\">abc</t:item>", false), new DocCheck("<item>ab</item>", false), new DocCheck("<t:pair xmlns:t=\"urn:t\"><t:item>ab</t:item><t:item>cd</t:item></t:pair>", true), new DocCheck("<t:code2 xmlns:t=\"urn:t\">ab</t:code2>", true), new DocCheck("<t:root xmlns:t=\"urn:t\">xy</t:root>", true)),
            new Case("plain-include", VerBoth, XsNoNs + "<xs:include schemaLocation=\"common.xsd\"/></xs:schema>", true, new DocCheck("<item>ab</item>", true), new DocCheck("<pair><item>ab</item><item>a</item></pair>", false)),
            new Case("include-wrong-namespace", VerBoth, XsTns + "<xs:include schemaLocation=\"wrongns.xsd\"/></xs:schema>", false),
            new Case("include-without-location", VerBoth, XsTns + "<xs:include/></xs:schema>", false),
            new Case("import", VerBoth, XsTns + "<xs:import namespace=\"urn:o\" schemaLocation=\"other.xsd\"/>\n" +
            "		  <xs:element name=\"root\"><xs:complexType><xs:sequence><xs:element ref=\"o:thing\" xmlns:o=\"urn:o\"/></xs:sequence><xs:attribute ref=\"o:flag\" xmlns:o=\"urn:o\"/></xs:complexType></xs:element></xs:schema>", true, new DocCheck("<t:root xmlns:t=\"urn:t\" xmlns:o=\"urn:o\" o:flag=\"true\"><o:thing><o:n>1</o:n></o:thing></t:root>", true), new DocCheck("<t:root xmlns:t=\"urn:t\" xmlns:o=\"urn:o\"><o:thing><o:n>x</o:n></o:thing></t:root>", false), new DocCheck("<t:root xmlns:t=\"urn:t\" xmlns:o=\"urn:o\" o:flag=\"maybe\"><o:thing><o:n>1</o:n></o:thing></t:root>", false), new DocCheck("<o:thing xmlns:o=\"urn:o\"><o:n>2</o:n></o:thing>", true)),
            new Case("import-type-derivation", VerBoth, XsTns + "<xs:import namespace=\"urn:o\" schemaLocation=\"other.xsd\"/>\n" +
            "		  <xs:complexType name=\"T2\" xmlns:o=\"urn:o\"><xs:complexContent><xs:extension base=\"o:T\"><xs:sequence><xs:element name=\"m\" type=\"xs:int\" form=\"qualified\"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>\n" +
            "		  <xs:element name=\"r\" type=\"t:T2\"/></xs:schema>", true, new DocCheck("<t:r xmlns:t=\"urn:t\" xmlns:o=\"urn:o\"><o:n>1</o:n><t:m>2</t:m></t:r>", true), new DocCheck("<t:r xmlns:t=\"urn:t\" xmlns:o=\"urn:o\"><o:n>1</o:n></t:r>", false)),
            new Case("import-namespace-mismatch", VerBoth, XsTns + "<xs:import namespace=\"urn:x\" schemaLocation=\"other.xsd\"/></xs:schema>", false),
            new Case("import-own-namespace", VerBoth, XsTns + "<xs:import namespace=\"urn:t\"/></xs:schema>", false),
            new Case("import-no-namespace-from-no-namespace", VerBoth, XsNoNs + "<xs:import/></xs:schema>", false),
            new Case("reference-without-import", VerBoth, XsTns + "<xs:element name=\"r\" type=\"o:T\" xmlns:o=\"urn:o\"/></xs:schema>", false),
            new Case("redefine", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:complexType name=\"P\"><xs:complexContent><xs:extension base=\"P\"><xs:sequence><xs:element name=\"b\" type=\"xs:int\"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>\n" +
            "		    <xs:simpleType name=\"S\"><xs:restriction base=\"S\"><xs:maxLength value=\"3\"/></xs:restriction></xs:simpleType>\n" +
            "		    <xs:group name=\"G\"><xs:sequence><xs:group ref=\"G\"/><xs:element name=\"y\" type=\"xs:string\"/></xs:sequence></xs:group>\n" +
            "		    <xs:attributeGroup name=\"AG\"><xs:attributeGroup ref=\"AG\"/><xs:attribute name=\"v\" type=\"xs:int\"/></xs:attributeGroup>\n" +
            "		  </xs:redefine></xs:schema>", true, new DocCheck("<p><a>x</a><b>1</b></p>", true), new DocCheck("<p><a>x</a></p>", false), new DocCheck("<s>abc</s>", true), new DocCheck("<s>abcd</s>", false), new DocCheck("<g u=\"1\" v=\"2\"><x/><y/></g>", true), new DocCheck("<g><x/></g>", false), new DocCheck("<g v=\"z\"><x/><y/></g>", false)),
            new Case("redefine-attribute-group-restricting", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:attributeGroup name=\"AG\"><xs:attribute name=\"u\" type=\"xs:string\"/></xs:attributeGroup>\n" +
            "		  </xs:redefine></xs:schema>", true, new DocCheck("<g u=\"1\"><x/></g>", true), new DocCheck("<g w=\"1\"><x/></g>", false)),
            new Case("redefine-group-restricting", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:group name=\"G\"><xs:sequence><xs:element name=\"x\" type=\"xs:string\" minOccurs=\"1\"/></xs:sequence></xs:group>\n" +
            "		  </xs:redefine></xs:schema>", true, new DocCheck("<g><x/></g>", true)),
            new Case("redefine-type-not-self-derived", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:simpleType name=\"S\"><xs:restriction base=\"xs:string\"/></xs:simpleType></xs:redefine></xs:schema>", false),
            new Case("redefine-complex-not-self-derived", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:complexType name=\"P\"><xs:sequence><xs:element name=\"z\"/></xs:sequence></xs:complexType></xs:redefine></xs:schema>", false),
            new Case("redefine-group-self-ref-occurs", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:group name=\"G\"><xs:sequence><xs:group ref=\"G\" maxOccurs=\"2\"/></xs:sequence></xs:group></xs:redefine></xs:schema>", false),
            new Case("redefine-group-self-ref-twice", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:group name=\"G\"><xs:sequence><xs:group ref=\"G\"/><xs:group ref=\"G\"/></xs:sequence></xs:group></xs:redefine></xs:schema>", false),
            new Case("redefine-group-not-restriction", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:group name=\"G\"><xs:sequence><xs:element name=\"q\"/></xs:sequence></xs:group></xs:redefine></xs:schema>", false),
            new Case("redefine-attribute-group-not-restriction", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:attributeGroup name=\"AG\"><xs:attribute name=\"zz\"/></xs:attributeGroup></xs:redefine></xs:schema>", false),
            new Case("redefine-missing-component", VerBoth, XsNoNs + "<xs:redefine schemaLocation=\"redef-base.xsd\">\n" +
            "		    <xs:simpleType name=\"Nope\"><xs:restriction base=\"Nope\"/></xs:simpleType></xs:redefine></xs:schema>", false),
            new Case("redefine-namespace-mismatch", VerBoth, XsTns + "<xs:redefine schemaLocation=\"wrongns.xsd\"/></xs:schema>", false),
            new Case("override-1.0", Ver10, XsNoNs + "<xs:override schemaLocation=\"override-base.xsd\"/></xs:schema>", false),
            new Case("override", Ver11, XsNoNs + "<xs:override schemaLocation=\"override-base.xsd\">\n" +
            "		    <xs:element name=\"e\" type=\"xs:string\"/>\n" +
            "		    <xs:element name=\"f\" type=\"xs:int\"/>\n" +
            "		    <xs:simpleType name=\"S\"><xs:restriction base=\"xs:string\"><xs:maxLength value=\"4\"/></xs:restriction></xs:simpleType>\n" +
            "		    <xs:complexType name=\"P\"><xs:sequence><xs:element name=\"b\"/></xs:sequence></xs:complexType>\n" +
            "		    <xs:group name=\"G\"><xs:sequence><xs:element name=\"y\"/></xs:sequence></xs:group>\n" +
            "		    <xs:attributeGroup name=\"AG\"><xs:attribute name=\"v\" type=\"xs:int\"/></xs:attributeGroup>\n" +
            "		    <xs:attribute name=\"ga\" type=\"xs:boolean\"/>\n" +
            "		    <xs:element name=\"absent\" type=\"xs:int\"/>\n" +
            "		  </xs:override></xs:schema>", true, new DocCheck("<e>abc</e>", true), new DocCheck("<f>12</f>", true), new DocCheck("<f>x</f>", false), new DocCheck("<s>abcd</s>", true), new DocCheck("<s>abcde</s>", false), new DocCheck("<p><b/></p>", true), new DocCheck("<p><a/></p>", false), new DocCheck("<g><y/></g>", true), new DocCheck("<g><x/></g>", false), new DocCheck("<ag v=\"1\"/>", true), new DocCheck("<ag u=\"1\"/>", false), new DocCheck("<absent>1</absent>", false)),
            new Case("override-empty", Ver11, XsNoNs + "<xs:override schemaLocation=\"override-base.xsd\"/></xs:schema>", true, new DocCheck("<e>1</e>", true), new DocCheck("<e>abc</e>", false), new DocCheck("<f>abc</f>", true)),
            new Case("override-duplicate", Ver11, XsNoNs + "<xs:override schemaLocation=\"override-base.xsd\">\n" +
            "		    <xs:element name=\"e\" type=\"xs:string\"/><xs:element name=\"e\" type=\"xs:date\"/></xs:override></xs:schema>", false),
            new Case("override-plus-include-same-doc", Ver11, XsNoNs + "<xs:override schemaLocation=\"override-base.xsd\"><xs:element name=\"e\" type=\"xs:string\"/></xs:override>\n" +
            "		  <xs:element name=\"top\"><xs:complexType><xs:sequence><xs:element ref=\"e\"/></xs:sequence></xs:complexType></xs:element></xs:schema>", true, new DocCheck("<top><e>abc</e></top>", true)),
            new Case("override-namespace-mismatch", Ver11, XsTns + "<xs:override schemaLocation=\"wrongns.xsd\"/></xs:schema>", false),
            new Case("vc-version-select-1.0", Ver10, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:vc=\"http://www.w3.org/2007/XMLSchema-versioning\">\n" +
            "		    <xs:element name=\"e\" type=\"xs:int\" vc:minVersion=\"1.1\"/><xs:element name=\"e\" type=\"xs:string\" vc:maxVersion=\"1.1\"/></xs:schema>", true, new DocCheck("<e>abc</e>", true)),
            new Case("vc-version-select-1.1", Ver11, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:vc=\"http://www.w3.org/2007/XMLSchema-versioning\">\n" +
            "		    <xs:element name=\"e\" type=\"xs:int\" vc:minVersion=\"1.1\"/><xs:element name=\"e\" type=\"xs:string\" vc:maxVersion=\"1.1\"/></xs:schema>", true, new DocCheck("<e>abc</e>", false), new DocCheck("<e>12</e>", true)),
            new Case("vc-type-available", Ver11, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:vc=\"http://www.w3.org/2007/XMLSchema-versioning\">\n" +
            "		    <xs:element name=\"e\" type=\"xs:dateTimeStamp\" vc:typeAvailable=\"xs:dateTimeStamp\"/>\n" +
            "		    <xs:element name=\"e\" type=\"xs:dateTime\" vc:typeUnavailable=\"xs:dateTimeStamp\"/>\n" +
            "		    <xs:element name=\"g\" type=\"xs:int\" vc:typeAvailable=\"xs:noSuchType\"/>\n" +
            "		    <xs:element name=\"g\" type=\"xs:string\" vc:typeUnavailable=\"xs:noSuchType xs:int\"/></xs:schema>", true, new DocCheck("<e>2020-01-01T00:00:00</e>", false), new DocCheck("<e>2020-01-01T00:00:00Z</e>", true), new DocCheck("<g>abc</g>", true)),
            new Case("vc-type-available-1.0", Ver10, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:vc=\"http://www.w3.org/2007/XMLSchema-versioning\">\n" +
            "		    <xs:element name=\"e\" type=\"xs:dateTimeStamp\" vc:typeAvailable=\"xs:dateTimeStamp\"/>\n" +
            "		    <xs:element name=\"e\" type=\"xs:dateTime\" vc:typeUnavailable=\"xs:dateTimeStamp\"/></xs:schema>", true, new DocCheck("<e>2020-01-01T00:00:00</e>", true)),
            new Case("vc-facet-available", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:vc=\"http://www.w3.org/2007/XMLSchema-versioning\">\n" +
            "		    <xs:element name=\"e\"><xs:simpleType><xs:restriction base=\"xs:string\">\n" +
            "		      <xs:maxLength value=\"2\" vc:facetAvailable=\"xs:maxLength\"/>\n" +
            "		      <xs:minLength value=\"5\" vc:facetUnavailable=\"xs:maxLength\"/>\n" +
            "		    </xs:restriction></xs:simpleType></xs:element></xs:schema>", true, new DocCheck("<e>ab</e>", true), new DocCheck("<e>abc</e>", false)),
            new Case("vc-bad-version", Ver11, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:vc=\"http://www.w3.org/2007/XMLSchema-versioning\">\n" +
            "		    <xs:element name=\"e\" vc:minVersion=\"one\"/></xs:schema>", false),
            new Case("vc-undeclared-prefix", Ver11, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:vc=\"http://www.w3.org/2007/XMLSchema-versioning\">\n" +
            "		    <xs:element name=\"e\" vc:typeAvailable=\"q:int\"/></xs:schema>", false)
  };

    /// <summary>The xsi:schemaLocation hint cases (go-xslt TestSchemaLocationHints).</summary>
    private static readonly string HintBase = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
        "  <xs:element name=\"w\"><xs:complexType><xs:sequence><xs:any namespace=\"##other\" processContents=\"strict\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType></xs:element>\n" +
        "  <xs:element name=\"lw\"><xs:complexType><xs:sequence><xs:any processContents=\"lax\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType></xs:element>\n" +
        "</xs:schema>";

    private static readonly Case[] HintCases = {
        new Case("hint-used", VerBoth, HintBase, true, new DocCheck("<w " + Xsi + " xsi:schemaLocation=\"urn:h hint.xsd\"><h:hinted xmlns:h=\"urn:h\">1</h:hinted></w>", true)),
            new Case("hint-value-checked", VerBoth, HintBase, true, new DocCheck("<w " + Xsi + " xsi:schemaLocation=\"urn:h hint.xsd\"><h:hinted xmlns:h=\"urn:h\">x</h:hinted></w>", false)),
            new Case("no-hint-strict-fails", VerBoth, HintBase, true, new DocCheck("<w><h:hinted xmlns:h=\"urn:h\">1</h:hinted></w>", false)),
            new Case("missing-hint-ignored", VerBoth, HintBase, true, new DocCheck("<lw " + Xsi + " xsi:noNamespaceSchemaLocation=\"nope.xsd\"><z/></lw>", true)),
            new Case("late-hint-1.0", Ver10, HintBase, true, new DocCheck("<lw><h:hinted xmlns:h=\"urn:h\">1</h:hinted><x " + Xsi + " xsi:schemaLocation=\"urn:h hint.xsd\"/></lw>", false)),
            new Case("late-hint-1.1", Ver11, HintBase, true, new DocCheck("<lw><h:hinted xmlns:h=\"urn:h\">1</h:hinted><x " + Xsi + " xsi:schemaLocation=\"urn:h hint.xsd\"/></lw>", true)),
            new Case("early-hint-1.0", Ver10, HintBase, true, new DocCheck("<lw><x " + Xsi + " xsi:schemaLocation=\"urn:h hint.xsd\"/><h:hinted xmlns:h=\"urn:h\">1</h:hinted></lw>", true)) };

    [TestMethod]

    public void TestSchemaComposition()
    {
        Tally tally = XsdTestSupport.RunCases(Cases, XsdTestSupport.ResourceDir("imports"), false);
        tally.Finish("schema composition");
        Assert.IsTrue(tally.wrong.Count == 0, string.Join("\n", tally.wrong));
        Assert.IsTrue(tally.decided > 15);
    }

    [TestMethod]

    public void TestSchemaLocationHints()
    {
        Tally tally = XsdTestSupport.RunCases(HintCases, XsdTestSupport.ResourceDir("imports"), false, true);
        tally.Finish("schema location hints");
        Assert.IsTrue(tally.wrong.Count == 0, string.Join("\n", tally.wrong));
    }

    /// <summary>
    /// An xs:import whose location cannot be resolved is legal: its namespace's
    /// components are simply unavailable (go-xslt
    /// TestImportMissingLocationCompiles).
    /// </summary>
    [TestMethod]
    public void TestImportMissingLocationCompiles()
    {
        string schema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
            "  <xs:import namespace=\"urn:x\" schemaLocation=\"does-not-exist.xsd\"/>\n" +
            "  <xs:element name=\"v\" type=\"xs:string\"/>\n" +
            "</xs:schema>";
        Compiled compiled = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        Verdict instance = XsdTestSupport.Validate(compiled.Schema!, "<v>hi</v>");
        Assert.IsTrue(instance == Verdict.Valid || instance == Verdict.Unsupported);
    }

    /// <summary>An absolute base directory resolves the same documents (go-xslt TestCompileAbsoluteBaseDir).</summary>
    [TestMethod]
    public void TestCompileAbsoluteBaseDir()
    {
        string abs = System.IO.Path.GetFullPath(XsdTestSupport.ResourceDir("imports"));
        Compiled compiled = XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:include schemaLocation=\"common.xsd\"/></xs:schema>", abs, XsdVersion.V10);
        Assert.IsTrue(compiled.Verdict != Verdict.Invalid, compiled.Message);
        if (compiled.Schema != null)
        {
            Verdict instance = XsdTestSupport.Validate(compiled.Schema, "<item>ab</item>");
            Assert.IsTrue(instance == Verdict.Valid || instance == Verdict.Unsupported);
        }
    }

    /// <summary>Without a base directory no relative location is followed: the include contributes nothing.</summary>
    [TestMethod]
    public void TestNoBaseDirFollowsNothing()
    {
        Compiled compiled = XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:include schemaLocation=\"common.xsd\"/><xs:element name=\"e\" type=\"Code\"/></xs:schema>", null, XsdVersion.V10);
        // Code is not defined: in XSD 1.0 a missing type is tolerated until used
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        Assert.AreEqual("[element e]", JavaExtensions.JavaString(compiled.Schema!.View.AllUnresolved));
    }
}
