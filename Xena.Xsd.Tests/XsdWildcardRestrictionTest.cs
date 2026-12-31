// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Wildcard namespace algebra in restrictions (1.0 section 3.10.6 Wildcard
/// Subset, 1.1 section 3.10.6.2 with notNamespace/notQName), xs:all mappings,
/// substitution groups and the 1.1-only language-inclusion routes (1.1 section
/// 3.4.6.4 Content type restricts). Ported from go-xslt
/// <code>wildcard_restriction_test.go</code>.
/// </summary>
[TestClass]
public sealed class XsdWildcardRestrictionTest
{
    private static readonly int VerBoth = XsdTestSupport.VerBoth;
    private static readonly int Ver10 = XsdTestSupport.Ver10;
    private static readonly int Ver11 = XsdTestSupport.Ver11;
    private const string ElA = "<xs:element name=\"a\" type=\"xs:string\"/>";
    private const string ElB = "<xs:element name=\"b\" type=\"xs:string\"/>";
    private const string ElC = "<xs:element name=\"c\" type=\"xs:string\"/>";
    private const string Sub = "<xs:element name=\"h\" type=\"xs:string\"/><xs:element name=\"m1\" substitutionGroup=\"h\" type=\"xs:string\"/><xs:element name=\"m2\" substitutionGroup=\"h\" type=\"xs:string\"/>";

    private static string Wrap(string group, string body)
    {
        return "<xs:" + group + ">" + body + "</xs:" + group + ">";
    }

    private static string AnyW(string attrs)
    {
        return "<xs:any processContents=\"lax\" " + attrs + "/>";
    }

    /// <summary>
    /// Declare base type B with the given content and derive D from it by
    /// restriction with the other content; extra holds further global declarations.
    /// </summary>
    private static string RestrictionSchema(string @base, string derived, string extra)
    {
        return "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">\n" +
            "  <xs:complexType name=\"B\">" + @base + "</xs:complexType>\n" +
            "  <xs:complexType name=\"D\"><xs:complexContent><xs:restriction base=\"B\">" + derived + "</xs:restriction></xs:complexContent></xs:complexType>\n" +
            "  <xs:element name=\"root\" type=\"D\"/>" + extra + "\n" +
            "</xs:schema>";
    }

    private static Case C(string name, int ver, string @base, string derived, string extra, bool valid)
    {
        return new Case(name, ver, RestrictionSchema(@base, derived, extra), valid);
    }

    private static readonly Case[] Cases = {
        C("not-ns-list-subset", Ver11, Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), Wrap("sequence", AnyW("namespace=\"urn:y\"")), "", true),
            C("not-ns-list-hits-excluded", Ver11, Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), Wrap("sequence", AnyW("namespace=\"urn:x\"")), "", false),
            C("not-ns-larger-exclusion", Ver11, Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), Wrap("sequence", AnyW("notNamespace=\"urn:x urn:y\"")), "", true),
            C("not-ns-other-exclusion", Ver11, Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), Wrap("sequence", AnyW("notNamespace=\"urn:y\"")), "", false),
            C("not-ns-vs-other", Ver11, Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), Wrap("sequence", AnyW("namespace=\"##other\"")), "", false),
            C("not-local-vs-other", Ver11, Wrap("sequence", AnyW("notNamespace=\"##local\"")), Wrap("sequence", AnyW("namespace=\"##other\"")), "", true),
            C("any-base-not-derived", Ver11, Wrap("sequence", AnyW("")), Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), "", true),
            C("other-base-not-local-derived", Ver11, Wrap("sequence", AnyW("namespace=\"##other\"")), Wrap("sequence", AnyW("notNamespace=\"##local\"")), "", true),
            C("other-base-not-derived-too-wide", Ver11, Wrap("sequence", AnyW("namespace=\"##other\"")), Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), "", false),
            C("list-base-not-derived", Ver11, Wrap("sequence", AnyW("namespace=\"urn:a\"")), Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), "", false),
            C("not-ns-base-any-derived", Ver11, Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), Wrap("sequence", AnyW("")), "", false),
            C("elt-vs-not-ns", Ver11, Wrap("sequence", AnyW("notNamespace=\"urn:x\"")), Wrap("sequence", ElA), "", true),
            C("not-qname-dropped", Ver11, Wrap("sequence", AnyW("notQName=\"a\"")), Wrap("sequence", AnyW("")), "", false),
            C("not-qname-kept", Ver11, Wrap("sequence", AnyW("notQName=\"a\"")), Wrap("sequence", AnyW("notQName=\"a b\"")), "", true),
            C("elt-excluded-by-not-qname", Ver11, Wrap("sequence", AnyW("notQName=\"a\"")), Wrap("sequence", ElA), "", false),
            C("elt-not-excluded-by-not-qname", Ver11, Wrap("sequence", AnyW("notQName=\"b\"")), Wrap("sequence", ElA), "", true),
            C("other-vs-other", VerBoth, Wrap("sequence", AnyW("namespace=\"##other\"")), Wrap("sequence", AnyW("namespace=\"##other\"")), "", true),
            C("other-vs-list", VerBoth, Wrap("sequence", AnyW("namespace=\"##other\"")), Wrap("sequence", AnyW("namespace=\"urn:a\"")), "", true),
            C("other-vs-list-with-local", VerBoth, Wrap("sequence", AnyW("namespace=\"##other\"")), Wrap("sequence", AnyW("namespace=\"urn:a ##local\"")), "", false),
            C("list-vs-other", VerBoth, Wrap("sequence", AnyW("namespace=\"urn:a\"")), Wrap("sequence", AnyW("namespace=\"##other\"")), "", false),
            C("any-vs-other", VerBoth, Wrap("sequence", AnyW("")), Wrap("sequence", AnyW("namespace=\"##other\"")), "", true),
            C("seq-restricts-all", VerBoth, Wrap("all", ElA+"<xs:element name=\"b\" minOccurs=\"0\"/>"), Wrap("sequence", "<xs:element name=\"b\"/>"+ElA), "", true),
            C("seq-restricts-all-unmapped", VerBoth, Wrap("all", ElA+"<xs:element name=\"b\" minOccurs=\"0\"/>"), Wrap("sequence", ElA+ElC), "", false),
            C("seq-restricts-all-missing-required", VerBoth, Wrap("all", ElA+ElB), Wrap("sequence", ElA), "", false),
            C("all-restricts-seq", Ver10, Wrap("sequence", ElA+ElB), Wrap("all", ElA+ElB), "", false),
            C("all-restricts-choice", VerBoth, Wrap("choice", ElA+ElB), Wrap("all", ElA+"<xs:element name=\"b\" minOccurs=\"0\"/>"), "", false),
            C("choice-restricts-all", Ver10, Wrap("all", "<xs:element name=\"a\" minOccurs=\"0\"/><xs:element name=\"b\" minOccurs=\"0\"/>"), Wrap("choice", ElA+ElB), "", false),
            C("choice-restricts-all-1.1", Ver11, Wrap("all", "<xs:element name=\"a\" minOccurs=\"0\"/><xs:element name=\"b\" minOccurs=\"0\"/>"), Wrap("choice", ElA+ElB), "", true),
            C("choice-restricts-all-1.1-branch-misses", Ver11, Wrap("all", "<xs:element name=\"a\" minOccurs=\"0\"/><xs:element name=\"b\" minOccurs=\"0\"/>"), Wrap("choice", ElA+ElC), "", false),
            C("choice-over-run-1.1", Ver11, Wrap("sequence", "<xs:element name=\"a\" minOccurs=\"0\"/><xs:element name=\"b\" minOccurs=\"0\"/>"), Wrap("sequence", Wrap("choice", ElA+ElB)), "", true),
            C("choice-over-run-1.0", Ver10, Wrap("sequence", "<xs:element name=\"a\" minOccurs=\"0\"/><xs:element name=\"b\" minOccurs=\"0\"/>"), Wrap("sequence", Wrap("choice", ElA+ElB)), "", false),
            C("all-wildcard-narrowed", Ver11, Wrap("all", ElA+AnyW("namespace=\"##other\"")), Wrap("all", ElA+AnyW("namespace=\"urn:x\"")), "", true),
            C("all-wildcard-widened", Ver11, Wrap("all", ElA+AnyW("namespace=\"urn:x\"")), Wrap("all", ElA+AnyW("namespace=\"##other\"")), "", false),
            C("all-wildcard-union", Ver11, Wrap("all", AnyW("namespace=\"##local\" minOccurs=\"0\"")+AnyW("notNamespace=\"##local\" minOccurs=\"0\"")), Wrap("all", AnyW("minOccurs=\"0\"")), "", true),
            C("all-wildcard-union-gap", Ver11, Wrap("all", AnyW("namespace=\"##local\" minOccurs=\"0\"")+AnyW("namespace=\"urn:x\" minOccurs=\"0\"")), Wrap("all", AnyW("minOccurs=\"0\"")), "", false),
            C("all-members-fan-in", Ver11, Wrap("all", "<xs:element ref=\"h\" minOccurs=\"0\" maxOccurs=\"4\"/>"), Wrap("all", "<xs:element ref=\"m1\" minOccurs=\"0\" maxOccurs=\"2\"/><xs:element ref=\"m2\" minOccurs=\"0\" maxOccurs=\"2\"/>"), Sub, true),
            C("all-members-fan-in-too-many", Ver11, Wrap("all", "<xs:element ref=\"h\" minOccurs=\"0\" maxOccurs=\"3\"/>"), Wrap("all", "<xs:element ref=\"m1\" minOccurs=\"0\" maxOccurs=\"2\"/><xs:element ref=\"m2\" minOccurs=\"0\" maxOccurs=\"2\"/>"), Sub, false),
            C("choice-of-members-restricts-head", VerBoth, Wrap("sequence", "<xs:element ref=\"h\"/>"), Wrap("sequence", Wrap("choice", "<xs:element ref=\"m1\"/><xs:element ref=\"m2\"/>")), Sub, true),
            C("choice-member-or-wildcard-vs-head", VerBoth, Wrap("sequence", "<xs:element ref=\"h\"/>"), Wrap("sequence", Wrap("choice", "<xs:element ref=\"m1\"/>"+AnyW(""))), Sub, false),
            C("blocked-member-restricts-head", VerBoth, Wrap("sequence", "<xs:element ref=\"h\"/>"), Wrap("sequence", "<xs:element ref=\"m1\"/>"), "<xs:element name=\"h\" type=\"xs:string\" block=\"substitution\"/><xs:element name=\"m1\" substitutionGroup=\"h\" type=\"xs:string\"/>", false),
            C("wildcard-absorbs-run", VerBoth, Wrap("sequence", AnyW("minOccurs=\"2\" maxOccurs=\"3\"")), Wrap("sequence", ElA+ElB), "", true),
            C("wildcard-absorbs-run-too-few", VerBoth, Wrap("sequence", AnyW("minOccurs=\"3\" maxOccurs=\"3\"")), Wrap("sequence", ElA+ElB), "", false),
            C("wildcard-absorbs-run-too-many", VerBoth, Wrap("sequence", AnyW("minOccurs=\"1\" maxOccurs=\"2\"")), Wrap("sequence", ElA+ElB+ElC), "", false),
            C("choice-of-groups-vs-wildcard", VerBoth, Wrap("sequence", AnyW("maxOccurs=\"2\"")), Wrap("sequence", Wrap("choice", Wrap("sequence", ElA+ElB)+ElC)), "", true),
            C("choice-of-groups-vs-wildcard-unbounded", VerBoth, Wrap("sequence", AnyW("maxOccurs=\"2\"")), Wrap("sequence", Wrap("choice", "<xs:element name=\"a\" maxOccurs=\"unbounded\"/>"+ElC)), "", false),
            C("removed-particle", VerBoth, Wrap("sequence", ElA+"<xs:element name=\"b\" minOccurs=\"0\"/>"), Wrap("sequence", ElA+"<xs:element name=\"b\" minOccurs=\"0\" maxOccurs=\"0\"/>"), "", true),
            C("removed-choice-branch", VerBoth, Wrap("choice", ElA+ElB), Wrap("choice", ElA+"<xs:element name=\"b\" minOccurs=\"0\" maxOccurs=\"0\"/>"), "", true)
    };

    [TestMethod]

    public void TestWildcardAndAllRestriction()
    {
        Tally tally = XsdTestSupport.RunCases(Cases, null, false);
        tally.Finish("wildcard and all restriction");
        Assert.IsTrue(tally.wrong.Count == 0, string.Join("\n", tally.wrong));
        Assert.IsTrue(tally.decided > 50);
    }
}
