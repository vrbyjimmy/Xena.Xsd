// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Spec-derived tests for complex-type derivation by restriction: XSD 1.0 Structures section 3.4.6
/// (derivation-ok-restriction) and section 3.9.6 (Particle Valid (Restriction),
/// cos-particle-restrict and its sub-clauses), and XSD 1.1 Structures sections 3.4.6.3 and 3.9.6
/// where 1.1 replaces the clause tables by language inclusion. Ported from go-xslt
/// <code>restriction_derivation_test.go</code>.
/// </summary>
[TestClass]
public sealed class XsdRestrictionDerivationTest
{
    private static readonly int VerBoth = XsdTestSupport.VerBoth;
    private static readonly int Ver10 = XsdTestSupport.Ver10;
    private static readonly int Ver11 = XsdTestSupport.Ver11;
    private const string ElA = "<xs:element name=\"a\" type=\"xs:string\"/>";
    private const string ElB = "<xs:element name=\"b\" type=\"xs:string\"/>";
    private const string ElC = "<xs:element name=\"c\" type=\"xs:string\"/>";
    private const string OptB = "<xs:element name=\"b\" type=\"xs:string\" minOccurs=\"0\"/>";
    private const string CkElA = "<xs:sequence><xs:element name=\"a\" minOccurs=\"0\"/></xs:sequence>";

    private static string Group(string name, params string[] members)
    {
        return "<xs:" + name + ">" + string.Join("", members) + "</xs:" + name + ">";
    }

    private static string Seq(params string[] members)
    {
        return Group("sequence", members);
    }

    private static string Choice(params string[] members)
    {
        return Group("choice", members);
    }

    private static string All(params string[] members)
    {
        return Group("all", members);
    }

    /// <summary>
    /// Declare base type B with the given content and derive D from it by restriction with the other
    /// content; extra holds further global declarations.
    /// </summary>
    private static string RestrictionSchema(string @base, string derived, string extra)
    {
        return "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
            "  <xs:complexType name=\"B\">" +
            @base +
                      "</xs:complexType>\n" +
                          "  <xs:complexType name=\"D\"><xs:complexContent><xs:restriction base=\"B\">" +
                          derived +
                          "</xs:restriction></xs:complexContent></xs:complexType>\n" +
                          "  <xs:element name=\"root\" type=\"D\"/>" +
                          extra +
                          "\n" +
                          "</xs:schema>";
    }

    private static Case C(string name, int ver, string @base, string derived, string extra, bool valid)
    {
        return new Case(name, ver, RestrictionSchema(@base, derived, extra), valid);
    }

    private static readonly Case[] ParticleCases = { C("elt-same", VerBoth, Seq(ElA), Seq(ElA), "", true),
        C("elt-occurs-narrower", VerBoth, Seq("<xs:element name=\"a\" minOccurs=\"0\" maxOccurs=\"5\"/>"), Seq("<xs:element name=\"a\" minOccurs=\"1\" maxOccurs=\"3\"/>"), "", true),
        C("elt-occurs-wider-max", VerBoth, Seq("<xs:element name=\"a\" maxOccurs=\"5\"/>"), Seq("<xs:element name=\"a\" maxOccurs=\"6\"/>"), "", false),
        C("elt-occurs-unbounded-vs-bounded", VerBoth, Seq("<xs:element name=\"a\" maxOccurs=\"5\"/>"), Seq("<xs:element name=\"a\" maxOccurs=\"unbounded\"/>"), "", false),
        C("elt-occurs-lower-min", VerBoth, Seq("<xs:element name=\"a\" minOccurs=\"2\" maxOccurs=\"5\"/>"), Seq("<xs:element name=\"a\" minOccurs=\"1\" maxOccurs=\"5\"/>"), "", false),
        C("elt-other-name", VerBoth, Seq(ElA), Seq(ElB), "", false),
        C("elt-type-derived", VerBoth, Seq("<xs:element name=\"a\" type=\"xs:decimal\"/>"), Seq("<xs:element name=\"a\" type=\"xs:integer\"/>"), "", true),
        C("elt-type-not-derived", VerBoth, Seq("<xs:element name=\"a\" type=\"xs:decimal\"/>"), Seq("<xs:element name=\"a\" type=\"xs:string\"/>"), "", false),
        C("elt-nillable-added", VerBoth, Seq(ElA), Seq("<xs:element name=\"a\" type=\"xs:string\" nillable=\"true\"/>"), "", false),
        C("elt-nillable-removed", VerBoth, Seq("<xs:element name=\"a\" type=\"xs:string\" nillable=\"true\"/>"), Seq(ElA), "", true),
        C("elt-fixed-dropped", VerBoth, Seq("<xs:element name=\"a\" type=\"xs:string\" fixed=\"x\"/>"), Seq(ElA), "", false),
        C("elt-fixed-kept", VerBoth, Seq("<xs:element name=\"a\" type=\"xs:string\" fixed=\"x\"/>"), Seq("<xs:element name=\"a\" type=\"xs:string\" fixed=\"x\"/>"), "", true),
        C("elt-fixed-changed", VerBoth, Seq("<xs:element name=\"a\" type=\"xs:string\" fixed=\"x\"/>"), Seq("<xs:element name=\"a\" type=\"xs:string\" fixed=\"y\"/>"), "", false),
        C("elt-fixed-added", VerBoth, Seq(ElA), Seq("<xs:element name=\"a\" type=\"xs:string\" fixed=\"y\"/>"), "", true),
        C("elt-block-weakened", VerBoth, Seq("<xs:element name=\"a\" type=\"xs:string\" block=\"extension\"/>"), Seq(ElA), "", false),
        C("elt-block-strengthened", VerBoth, Seq(ElA), Seq("<xs:element name=\"a\" type=\"xs:string\" block=\"#all\"/>"), "", true),
        C("elt-restricts-any", VerBoth, Seq("<xs:any processContents=\"lax\"/>"), Seq(ElA), "", true),
        C("elt-restricts-any-too-many", VerBoth, Seq("<xs:any processContents=\"lax\"/>"), Seq("<xs:element name=\"a\" maxOccurs=\"2\"/>"), "", false),
        C("elt-not-in-other", VerBoth, Seq("<xs:any namespace=\"##other\" processContents=\"lax\"/>"), Seq(ElA), "", false),
        C("elt-in-local", VerBoth, Seq("<xs:any namespace=\"##local\" processContents=\"lax\"/>"), Seq(ElA), "", true),
        C("any-restricts-elt", VerBoth, Seq(ElA), Seq("<xs:any processContents=\"lax\"/>"), "", false),
        C("any-subset", VerBoth, Seq("<xs:any processContents=\"lax\"/>"), Seq("<xs:any namespace=\"##other\" processContents=\"lax\"/>"), "", true),
        C("any-superset", VerBoth, Seq("<xs:any namespace=\"##other\" processContents=\"lax\"/>"), Seq("<xs:any processContents=\"lax\"/>"), "", false),
        C("any-list-subset", VerBoth, Seq("<xs:any namespace=\"urn:a urn:b\" processContents=\"lax\"/>"), Seq("<xs:any namespace=\"urn:a\" processContents=\"lax\"/>"), "", true),
        C("any-list-superset", VerBoth, Seq("<xs:any namespace=\"urn:a\" processContents=\"lax\"/>"), Seq("<xs:any namespace=\"urn:a urn:b\" processContents=\"lax\"/>"), "", false),
        C("any-process-stronger", VerBoth, Seq("<xs:any processContents=\"skip\"/>"), Seq("<xs:any processContents=\"strict\"/>"), "", true),
        C("any-process-weaker", VerBoth, Seq("<xs:any processContents=\"strict\"/>"), Seq("<xs:any processContents=\"lax\"/>"), "", false),
        C("any-occurs-wider", VerBoth, Seq("<xs:any processContents=\"lax\" maxOccurs=\"2\"/>"), Seq("<xs:any processContents=\"lax\" maxOccurs=\"3\"/>"), "", false),
        C("group-restricts-any-unbounded", VerBoth, Seq("<xs:any processContents=\"lax\" maxOccurs=\"unbounded\"/>"), Seq(ElA, ElB), "", true),
        C("group-restricts-any-count-exceeded", VerBoth, Seq("<xs:any processContents=\"lax\"/>"), Seq(ElA, ElB), "", false),
        C("choice-restricts-any", VerBoth, Seq("<xs:any processContents=\"lax\"/>"), Seq(Choice(ElA, ElB)), "", true),
        C("group-restricts-any-ns-mismatch", VerBoth, Seq("<xs:any namespace=\"##other\" processContents=\"lax\" maxOccurs=\"unbounded\"/>"), Seq(ElA, ElB), "", false),
        C("seq-drop-optional", VerBoth, Seq(ElA, OptB, ElC), Seq(ElA, ElC), "", true),
        C("seq-drop-required", VerBoth, Seq(ElA, OptB, ElC), Seq(ElA), "", false),
        C("seq-add-particle", VerBoth, Seq(ElA, OptB), Seq(ElA, ElB, ElC), "", false),
        C("seq-reorder", VerBoth, Seq(ElA, ElC), Seq(ElC, ElA), "", false),
        C("seq-group-occurs-narrower", VerBoth, "<xs:sequence maxOccurs=\"3\">" + ElA + "</xs:sequence>", "<xs:sequence maxOccurs=\"2\">" + ElA + "</xs:sequence>", "", true),
        C("seq-group-occurs-wider", VerBoth, "<xs:sequence maxOccurs=\"2\">" + ElA + ElB + "</xs:sequence>", "<xs:sequence maxOccurs=\"3\">" + ElA + ElB + "</xs:sequence>", "", false),
        C("all-drop-optional", VerBoth, All(ElA, OptB, "<xs:element name=\"c\" minOccurs=\"0\"/>"), All(ElA), "", true),
        C("all-drop-required", VerBoth, All(ElA, ElB), All(ElA), "", false),
        C("all-add-new", VerBoth, All(ElA, OptB), All(ElA, ElC), "", false),
        C("choice-subset", VerBoth, Choice(ElA, ElB, ElC), Choice(ElA, ElC), "", true),
        C("choice-new-branch", VerBoth, Choice(ElA, ElB), Choice(ElA, ElC), "", false),
        C("choice-occurs-wider", VerBoth, "<xs:choice maxOccurs=\"2\">" + ElA + ElB + "</xs:choice>", "<xs:choice maxOccurs=\"3\">" + ElA + ElB + "</xs:choice>", "", false),
        C("choice-reorder-1.0", Ver10, Choice(ElA, ElB, ElC), Choice(ElC, ElA), "", false),
        C("choice-reorder-1.1", Ver11, Choice(ElA, ElB, ElC), Choice(ElC, ElA), "", true),
        C("seq-restricts-choice-sum-fits", VerBoth, "<xs:choice maxOccurs=\"2\">" + ElA + ElB + "</xs:choice>", Seq(ElA, ElB), "", true),
        C("seq-restricts-choice-sum-exceeds", VerBoth, Choice(ElA, ElB), Seq(ElA, ElB), "", false),
        C("seq-restricts-choice-unmapped", VerBoth, "<xs:choice maxOccurs=\"2\">" + ElA + ElB + "</xs:choice>", Seq(ElA, ElC), "", false),
        C("elt-restricts-seq", VerBoth, Seq(Seq(ElA, OptB), ElC), Seq(ElA, ElC), "", true),
        C("elt-restricts-seq-missing-required", VerBoth, Seq(Seq(ElA, ElB), ElC), Seq(ElA, ElC), "", false),
        C("elt-restricts-choice", VerBoth, Seq(Choice(ElA, ElB), ElC), Seq(ElA, ElC), "", true),
        C("elt-restricts-choice-not-a-branch", VerBoth, Seq(Choice(ElA, ElB), ElC), Seq(ElC, ElC), "", false),
        C("elt-restricts-repeating-choice", VerBoth, Seq("<xs:choice maxOccurs=\"unbounded\">" +
        ElA +
        ElB +
        "</xs:choice>"), Seq("<xs:element name=\"a\" type=\"xs:string\" maxOccurs=\"3\"/>"), "", true),
        C("no-type-is-anyType", VerBoth, Seq(ElA), Seq("<xs:element name=\"a\"/>"), "", false),
        C("bare-element-in-restriction", VerBoth, Seq(ElA), ElA, "", false),
        C("choice-restricts-seq-1.0", Ver10, Seq("<xs:element name=\"a\" minOccurs=\"0\"/>", OptB), Choice(ElA, ElB), "", false),
        C("choice-restricts-seq-1.1", Ver11, Seq("<xs:element name=\"a\" minOccurs=\"0\"/>", OptB), Choice(ElA, ElB), "", true),
        C("empty-base-empty-derived", VerBoth, "", "", "", true),
        C("empty-base-optional-elt", VerBoth, "", Seq("<xs:element name=\"a\" minOccurs=\"0\"/>"), "", false),
        C("empty-base-empty-seq", VerBoth, "", "<xs:sequence/>", "", true),
        C("emptiable-base-empty-derived", VerBoth, Seq("<xs:element name=\"a\" minOccurs=\"0\"/>"), "", "", true),
        C("non-emptiable-base-empty-derived", Ver10, Seq(ElA), "", "", false),
        C("non-emptiable-base-empty-derived", Ver11, Seq(ElA), "", "", false),
        C("member-restricts-head", VerBoth, Seq("<xs:element ref=\"head\"/>"), Seq("<xs:element ref=\"member\"/>"), "<xs:element name=\"head\" type=\"xs:string\"/><xs:element name=\"member\" substitutionGroup=\"head\" type=\"xs:string\"/>", true),
        C("non-member-restricts-head", VerBoth, Seq("<xs:element ref=\"head\"/>"), Seq("<xs:element ref=\"other\"/>"), "<xs:element name=\"head\" type=\"xs:string\"/><xs:element name=\"other\" type=\"xs:string\"/>", false) };

    private static readonly Case[] AttributeCases = { new Case("optional-to-required", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" use=\"required\"/>", ""), true),
        new Case("optional-to-prohibited", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" use=\"prohibited\"/>", ""), true),
        new Case("required-to-optional", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" use=\"required\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" use=\"optional\"/>", ""), false),
        new Case("required-to-prohibited", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" use=\"required\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" use=\"prohibited\"/>", ""), false),
        new Case("type-narrowed", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:decimal\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:integer\"/>", ""), true),
        new Case("type-unrelated", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:decimal\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:date\"/>", ""), false),
        new Case("fixed-dropped", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" fixed=\"x\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\"/>", ""), false),
        new Case("fixed-kept", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" fixed=\"x\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" fixed=\"x\"/>", ""), true),
        new Case("fixed-changed", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" fixed=\"x\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\" fixed=\"y\"/>", ""), false),
        new Case("new-attr-no-wildcard", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:attribute name=\"a\" type=\"xs:string\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"b\" type=\"xs:string\"/>", ""), false),
        new Case("new-attr-base-wildcard", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:anyAttribute processContents=\"lax\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"b\" type=\"xs:string\"/>", ""), true),
        new Case("new-attr-wildcard-excludes", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:anyAttribute namespace=\"##other\" processContents=\"lax\"/>", "<xs:sequence/>" +
        "<xs:attribute name=\"b\" type=\"xs:string\"/>", ""), false),
        new Case("wildcard-without-base", VerBoth, RestrictionSchema("<xs:sequence/>" + "", "<xs:sequence/>" + "<xs:anyAttribute/>", ""), false),
        new Case("wildcard-subset", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:anyAttribute processContents=\"lax\"/>", "<xs:sequence/>" +
        "<xs:anyAttribute namespace=\"##local\" processContents=\"lax\"/>", ""), true),
        new Case("wildcard-superset", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:anyAttribute namespace=\"##local\" processContents=\"lax\"/>", "<xs:sequence/>" +
        "<xs:anyAttribute processContents=\"lax\"/>", ""), false),
        new Case("wildcard-weaker-process", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:anyAttribute processContents=\"strict\"/>", "<xs:sequence/>" +
        "<xs:anyAttribute processContents=\"skip\"/>", ""), false),
        new Case("wildcard-stronger-process", VerBoth, RestrictionSchema("<xs:sequence/>" +
        "<xs:anyAttribute processContents=\"skip\"/>", "<xs:sequence/>" +
        "<xs:anyAttribute processContents=\"strict\"/>", ""), true) };

    private static readonly Case[] ContentKindCases = { new Case("mixed-base-element-only-derived", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
        "\t\t  <xs:complexType name=\"B\" mixed=\"true\">" +
        CkElA +
        "</xs:complexType>\n" +
        "\t\t  <xs:complexType name=\"D\"><xs:complexContent><xs:restriction base=\"B\">" +
        CkElA +
        "</xs:restriction></xs:complexContent></xs:complexType>\n" +
        "\t\t</xs:schema>", true),
        new Case("element-only-base-mixed-derived", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
        "\t\t  <xs:complexType name=\"B\">" +
        CkElA +
        "</xs:complexType>\n" +
        "\t\t  <xs:complexType name=\"D\"><xs:complexContent mixed=\"true\"><xs:restriction base=\"B\">" +
        CkElA +
        "</xs:restriction></xs:complexContent></xs:complexType>\n" +
        "\t\t</xs:schema>", false),
        new Case("final-restriction", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
        "\t\t  <xs:complexType name=\"B\" final=\"restriction\">" +
        CkElA +
        "</xs:complexType>\n" +
        "\t\t  <xs:complexType name=\"D\"><xs:complexContent><xs:restriction base=\"B\">" +
        CkElA +
        "</xs:restriction></xs:complexContent></xs:complexType>\n" +
        "\t\t</xs:schema>", false),
        new Case("final-extension-allows-restriction", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
        "\t\t  <xs:complexType name=\"B\" final=\"extension\">" +
        CkElA +
        "</xs:complexType>\n" +
        "\t\t  <xs:complexType name=\"D\"><xs:complexContent><xs:restriction base=\"B\">" +
        CkElA +
        "</xs:restriction></xs:complexContent></xs:complexType>\n" +
        "\t\t</xs:schema>", true),
        new Case("final-default-all", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" finalDefault=\"#all\">\n" +
        "\t\t  <xs:complexType name=\"B\">" +
        CkElA +
        "</xs:complexType>\n" +
        "\t\t  <xs:complexType name=\"D\"><xs:complexContent><xs:extension base=\"B\"/></xs:complexContent></xs:complexType>\n" +
        "\t\t</xs:schema>", false),
        new Case("simple-content-facet", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
        "\t\t  <xs:complexType name=\"B\"><xs:simpleContent><xs:extension base=\"xs:decimal\"><xs:attribute name=\"u\" type=\"xs:string\"/></xs:extension></xs:simpleContent></xs:complexType>\n" +
        "\t\t  <xs:complexType name=\"D\"><xs:simpleContent><xs:restriction base=\"B\"><xs:maxInclusive value=\"10\"/></xs:restriction></xs:simpleContent></xs:complexType>\n" +
        "\t\t</xs:schema>", true),
        new Case("simple-content-from-element-only", VerBoth, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
        "\t\t  <xs:complexType name=\"B\">" +
        CkElA +
        "</xs:complexType>\n" +
        "\t\t  <xs:complexType name=\"D\"><xs:simpleContent><xs:restriction base=\"B\"><xs:maxInclusive value=\"10\"/></xs:restriction></xs:simpleContent></xs:complexType>\n" +
        "\t\t</xs:schema>", false) };

    [TestMethod]

    public void TestParticleRestriction()
    {
        Tally tally = XsdTestSupport.RunCases(ParticleCases, null, false);
        tally.Finish("particle restriction");
        Assert.IsTrue(tally.wrong.Count == 0, string.Join("\n", tally.wrong));
        Assert.IsTrue(tally.decided > 100);
    }

    /// <summary>derivation-ok-restriction clauses 2-4: attribute uses and wildcards.</summary>
    [TestMethod]
    public void TestAttributeRestriction()
    {
        Tally tally = XsdTestSupport.RunCases(AttributeCases, null, false);
        tally.Finish("attribute restriction");
        Assert.IsTrue(tally.wrong.Count == 0, string.Join("\n", tally.wrong));
    }

    /// <summary>
    /// Content-type agreement of a restriction (derivation-ok-restriction 5) and final on the base
    /// (cos-ct-derived-ok / src-ct.1 via final).
    /// </summary>
    [TestMethod]
    public void TestRestrictionContentKinds()
    {
        Tally tally = XsdTestSupport.RunCases(ContentKindCases, null, false);
        tally.Finish("restriction content kinds");
        Assert.IsTrue(tally.wrong.Count == 0, string.Join("\n", tally.wrong));
    }

    /// <summary>
    /// A restricted simple-content type validates instances against the restricted value space
    /// (cvc-complex-type.2.2).
    /// </summary>
    [TestMethod]
    public void TestSimpleContentRestrictionInstances()
    {
        string schema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
            "  <xs:complexType name=\"B\"><xs:simpleContent><xs:extension base=\"xs:decimal\"><xs:attribute name=\"u\" type=\"xs:string\"/></xs:extension></xs:simpleContent></xs:complexType>\n" +
            "  <xs:complexType name=\"D\"><xs:simpleContent><xs:restriction base=\"B\"><xs:maxInclusive value=\"10\"/><xs:attribute name=\"u\" type=\"xs:string\" use=\"required\"/></xs:restriction></xs:simpleContent></xs:complexType>\n" +
            "  <xs:element name=\"v\" type=\"D\"/>\n" +
            "</xs:schema>";
        DocCheck[] docs = { new DocCheck("<v u=\"m\">10</v>", true),
            new DocCheck("<v u=\"m\">10.5</v>", false),
            new DocCheck("<v>3</v>", false),
            new DocCheck("<v u=\"m\">x</v>", false) };
        foreach (var version in new XsdVersion[] { XsdVersion.V10, XsdVersion.V11 })
        {
            Compiled compiled = XsdTestSupport.Compile(schema, null, version);
            if (compiled.Verdict == Verdict.Unsupported)
                continue;
            Assert.IsTrue(compiled.Verdict == Verdict.Valid, compiled.Message);
            foreach (var doc in docs)
            {
                Verdict verdict = XsdTestSupport.Validate(compiled.Schema!, doc.Instance);
                if (verdict != Verdict.Unsupported)
                    Assert.IsTrue((verdict == Verdict.Valid) == doc.Valid, version + " " + doc.Instance);
            }
        }
    }
}
