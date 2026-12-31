// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Rules for schemas that no case of the W3C suite covers, each next to a schema
/// that keeps it. Ported from go-xslt (Tim Riep, Apache License 2.0)
/// <code>internal/xsd/schema_rules_test.go</code> (<code>TestSchemaRules</code>)
/// of v0.5.2.
/// </summary>
[TestClass]
public sealed class XsdSchemaRulesTest
{
    private const string RulesHead = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns=\"t\" targetNamespace=\"t\" xmlns:u=\"u\">";
    private static readonly int VerBoth = XsdTestSupport.VerBoth;
    private static readonly int Ver10 = XsdTestSupport.Ver10;
    private static readonly int Ver11 = XsdTestSupport.Ver11;

    private const string A = "<xs:element name=\"a\" type=\"xs:string\"/>";
    private const string B = "<xs:element name=\"b\" type=\"xs:string\"/>";
    private const string AOpt = "<xs:element name=\"a\" type=\"xs:string\" minOccurs=\"0\"/>";

    private static string St(string name, string body)
    {
        return "<xs:simpleType name=\"" + name + "\">" + body + "</xs:simpleType>";
    }

    private static string Rs(string @base, string facets)
    {
        return "<xs:restriction base=\"" + @base + "\">" + facets + "</xs:restriction>";
    }

    private static string El(string name, string type, string more)
    {
        return "<xs:element name=\"" + name + "\" type=\"" + type + "\" " + more + "/>";
    }

    private static string Ct(string name, string body)
    {
        return "<xs:complexType name=\"" + name + "\">" + body + "</xs:complexType>";
    }

    private static string Cc(string how, string @base, string body)
    {
        return "<xs:complexContent><xs:" + how + " base=\"" + @base + "\">" + body + "</xs:" + how + "></xs:complexContent>";
    }

    private static string Sc(string how, string @base, string body)
    {
        return "<xs:simpleContent><xs:" + how + " base=\"" + @base + "\">" + body + "</xs:" + how + "></xs:simpleContent>";
    }

    private static string Seq(string body)
    {
        return "<xs:sequence>" + body + "</xs:sequence>";
    }

    private static string Inline(string body)
    {
        return "<xs:simpleType>" + body + "</xs:simpleType>";
    }

    private static string Alt(string name, string type, string alternative, string more)
    {
        return "<xs:element name=\"" +
            name +
            "\" type=\"" +
            type +
            "\" " +
            more +
            "><xs:alternative test=\"@x\" type=\"" +
            alternative +
            "\"/></xs:element>";
    }

    private static string Ag(string name, string body)
    {
        return "<xs:attributeGroup name=\"" + name + "\">" + body + "</xs:attributeGroup>";
    }

    private static string Ref(string name)
    {
        return "<xs:attributeGroup ref=\"" + name + "\"/>";
    }

    private static string At(string name)
    {
        return "<xs:attribute name=\"" + name + "\"/>";
    }

    private static readonly string Lang = Ct("L", Sc("extension", "xs:language", ""));

    private static readonly Case[] Cases = {
        // Unique Particle Attribution where a group is repeated: what may follow
        // one round is also what begins the next.
        new Case("upa-twice", VerBoth, Ct("T", "<xs:sequence minOccurs=\"2\" maxOccurs=\"2\">" + A + AOpt + "</xs:sequence>"), false),
            new Case("upa-twice-control", VerBoth, Ct("T", "<xs:sequence minOccurs=\"2\" maxOccurs=\"2\">" + A + B + "</xs:sequence>"), true),

        // The values of facets are values of the base type, with its facets
        // (Datatypes §4.3.5 and §4.3.7 to §4.3.10).
        new Case("enumeration-outside-bounds", VerBoth, St("A", Rs("xs:int", "<xs:maxInclusive value=\"5\"/>")) + St("B", Rs("A", "<xs:enumeration value=\"6\"/>")), false),
            new Case("enumeration-inside-bounds", VerBoth, St("A", Rs("xs:int", "<xs:maxInclusive value=\"5\"/>")) + St("B", Rs("A", "<xs:enumeration value=\"5\"/>")), true),
            new Case("bound-against-pattern", VerBoth, St("A", Rs("xs:int", "<xs:pattern value=\"\\d\"/>")) + St("B", Rs("A", "<xs:maxInclusive value=\"10\"/>")), false),
            new Case("bound-against-digits", VerBoth, St("A", Rs("xs:decimal", "<xs:totalDigits value=\"2\"/>")) + St("B", Rs("A", "<xs:maxInclusive value=\"100\"/>")), false),
            new Case("bound-within-digits", VerBoth, St("A", Rs("xs:decimal", "<xs:totalDigits value=\"2\"/>")) + St("B", Rs("A", "<xs:maxInclusive value=\"99\"/>")), true),
            new Case("bound-without-timezone", Ver11, St("A", Rs("xs:date", "<xs:explicitTimezone value=\"required\"/>")) + St("B", Rs("A", "<xs:maxInclusive value=\"2024-02-29\"/>")), false),
            new Case("bound-with-timezone", Ver11, St("A", Rs("xs:date", "<xs:explicitTimezone value=\"required\"/>")) + St("B", Rs("A", "<xs:maxInclusive value=\"2024-02-29Z\"/>")), true),
            new Case("whiteSpace-on-union", VerBoth, St("A", "<xs:union memberTypes=\"xs:int xs:string\"/>") + St("B", Rs("A", "<xs:whiteSpace value=\"collapse\"/>")), false),
            new Case("minLength-below-builtin", VerBoth, St("A", Rs("xs:NMTOKENS", "<xs:minLength value=\"0\"/>")), false),
            new Case("minLength-as-builtin", VerBoth, St("A", Rs("xs:NMTOKENS", "<xs:minLength value=\"1\"/>")), true),

        // A list of lists, reached through a union.
        new Case("list-of-union-with-list", VerBoth, St("L", "<xs:list itemType=\"xs:int\"/>") + St("U", "<xs:union memberTypes=\"L xs:date\"/>") + St("X", "<xs:list itemType=\"U\"/>"), false),
            new Case("list-of-union", VerBoth, St("U", "<xs:union memberTypes=\"xs:int xs:date\"/>") + St("X", "<xs:list itemType=\"U\"/>"), true),

        // cos-valid-default.
        new Case("default-needs-children", VerBoth, "<xs:element name=\"e\" default=\"x\"><xs:complexType mixed=\"true\">" + Seq(A) + "</xs:complexType></xs:element>", false),
            new Case("default-children-optional", VerBoth, "<xs:element name=\"e\" default=\"x\"><xs:complexType mixed=\"true\">" + Seq(AOpt) + "</xs:complexType></xs:element>", true),

        // The restriction of simple content by a type of its own, which is
        // derived from the content type of the base (derivation-ok-restriction
        // 5.1.1; 1.1: 5.2.2.1).
        new Case("simple-content-other-type", VerBoth, Lang + Ct("T", Sc("restriction", "L", Inline(Rs("xs:time", "")))), false),
            new Case("simple-content-list", VerBoth, Lang + Ct("T", Sc("restriction", "L", Inline("<xs:list itemType=\"xs:language\"/>"))), false),
            new Case("simple-content-same-type", VerBoth, Lang + Ct("T", Sc("restriction", "L", Inline(Rs("xs:language", "<xs:maxLength value=\"2\"/>")))), true),
            new Case("simple-content-declared-later", VerBoth, Ct("T", Sc("restriction", "L", Inline(Rs("xs:time", "")))) + Lang, false),

        // An empty content type restricts one that can be empty, however the
        // emptiness is written, and no component comes of maxOccurs="0".
        new Case("empty-sequence-restricts-optional", VerBoth, Ct("A", "<xs:choice maxOccurs=\"3\">" + AOpt + "</xs:choice>") + Ct("B", Cc("restriction", "A", "<xs:sequence maxOccurs=\"3\"/>")), true),
            new Case("empty-sequence-restricts-required", VerBoth, Ct("A", Seq(A)) + Ct("B", Cc("restriction", "A", "<xs:sequence/>")), false),
            new Case("choice-without-its-branch", VerBoth, Ct("A", "<xs:choice>" + A + B + "</xs:choice>") + Ct("B", Cc("restriction", "A", "<xs:choice>" + A + "<xs:element name=\"b\" minOccurs=\"0\" maxOccurs=\"0\"/></xs:choice>")), true),

        // cos-ct-extends.
        new Case("extend-simple-by-choice", VerBoth, Lang + Ct("T", Cc("extension", "L", "<xs:choice/>")), false),
            new Case("extend-mixed-unmixed", VerBoth, "<xs:complexType name=\"A\" mixed=\"true\"/>" + Ct("B", Cc("extension", "A", Seq(A))), false),
            new Case("extend-empty", VerBoth, Ct("A", "") + Ct("B", Cc("extension", "A", Seq(A))), true),

        // 1.0 compares the particles, 1.1 what the models match (§3.4.6.4).
        new Case("choice-restricts-extension-1.0", Ver10, Ct("A", Seq(AOpt)) + Ct("B", Cc("extension", "A", "<xs:choice maxOccurs=\"unbounded\">" + B + "</xs:choice>")) + Ct("C", Cc("restriction", "B", "<xs:choice maxOccurs=\"unbounded\">" + B + "</xs:choice>")), false),
            new Case("choice-restricts-extension-1.1", Ver11, Ct("A", Seq(AOpt)) + Ct("B", Cc("extension", "A", "<xs:choice maxOccurs=\"unbounded\">" + B + "</xs:choice>")) + Ct("C", Cc("restriction", "B", "<xs:choice maxOccurs=\"unbounded\">" + B + "</xs:choice>")), true),
            new Case("choice-restricts-sequence-1.1", Ver11, Ct("A", "<xs:sequence minOccurs=\"0\" maxOccurs=\"unbounded\">" + AOpt + "</xs:sequence>") + Ct("B", Cc("restriction", "A", "<xs:choice minOccurs=\"0\" maxOccurs=\"unbounded\">" + AOpt + "</xs:choice>")), true),
            new Case("order-not-in-base-1.1", Ver11, Ct("A", Seq(A + B)) + Ct("B", Cc("restriction", "A", Seq(B + A))), false),
            new Case("element-without-type", VerBoth, Ct("A", Seq(A)) + Ct("B", Cc("restriction", "A", Seq("<xs:element name=\"a\"/>"))), false),

        // {final} and the substitution group: the same type is no derivation.
        new Case("final-same-type", Ver11, El("h", "xs:dateTimeStamp", "final=\"#all\"") + El("m", "xs:dateTimeStamp", "substitutionGroup=\"h\""), true),
            new Case("final-restriction", VerBoth, El("h", "xs:string", "final=\"#all\"") + El("m", "xs:token", "substitutionGroup=\"h\""), false),
            new Case("timestamp-restricts-itself", Ver11, Ct("A", Seq(El("a", "xs:dateTimeStamp", ""))) + Ct("B", Cc("restriction", "A", Seq(El("a", "xs:dateTimeStamp", "")))), true),

        // A member of a substitution group has a type derived from the head's
        // (e-props-correct.4).
        new Case("substitution-type", VerBoth, El("h", "xs:int", "") + El("m", "xs:short", "substitutionGroup=\"h\""), true),
            new Case("substitution-type-other", VerBoth, El("h", "xs:int", "") + El("m", "xs:long", "substitutionGroup=\"h\""), false),
            new Case("substitution-list-1.0", Ver10, El("h", "xs:int", "") + El("g", "xs:int", "") + El("m", "xs:int", "substitutionGroup=\"h g\""), false),
            new Case("substitution-list-1.1", Ver11, El("h", "xs:int", "") + El("g", "xs:int", "") + El("m", "xs:int", "substitutionGroup=\"h g\""), true),

        // So have the type alternatives, of a local element too, and not by a
        // method that the element blocks (e-props-correct.7).
        new Case("alternative-global", Ver11, Alt("r", "xs:int", "xs:date", ""), false),
            new Case("alternative-local", Ver11, Ct("A", Seq(Alt("r", "xs:int", "xs:date", ""))), false),
            new Case("alternative-derived", Ver11, Ct("A", Seq(Alt("r", "xs:int", "xs:short", ""))), true),
            new Case("alternative-error", Ver11, Ct("A", Seq(Alt("r", "xs:int", "xs:error", "block=\"#all\""))), true),
            new Case("alternative-blocked", Ver11, Ct("A", Seq(Alt("r", "xs:int", "xs:short", "block=\"restriction\""))), false),

        // {attribute uses} is a set: a group reached twice is no collision.
        new Case("group-twice", VerBoth, Ag("g", At("p")) + Ct("A", Ref("g") + Ref("g")), true),
            new Case("group-by-two-ways", VerBoth, Ag("g", At("p")) + Ag("h", Ref("g")) + Ct("A", Ref("g") + Ref("h")), true),
            new Case("groups-same-name", VerBoth, Ag("g", At("p")) + Ag("h", At("p")) + Ct("A", Ref("g") + Ref("h")), false),
            new Case("group-circle", Ver10, Ag("g", At("p") + Ref("h")) + Ag("h", At("q") + Ref("g")), false),

        // The values of a NOTATION enumeration are expanded names.
        new Case("notation", VerBoth, "<xs:notation name=\"n\" public=\"n\"/>" + St("N", Rs("xs:NOTATION", "<xs:enumeration value=\"n\"/>")), true),
            new Case("notation-other-namespace", VerBoth, "<xs:notation name=\"n\" public=\"n\"/>" + St("N", Rs("xs:NOTATION", "<xs:enumeration value=\"u:n\"/>")), false) };

    [TestMethod]

    public void TestSchemaRules()
    {
        Case[] cases = new Case[Cases.Length];
        for (int i = 0; i < Cases.Length; i++)
        {
            Case @case = Cases[i];
            cases[i] = new Case(@case.Name, @case.Ver, RulesHead + @case.Schema + "</xs:schema>", @case.Valid);
        }
        Tally tally = XsdTestSupport.RunCases(cases, null, false);
        tally.Finish("schema rules");
        Assert.IsTrue(tally.wrong.Count == 0, string.Join("\n", tally.wrong));
    }
}
