// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Identity constraints on instances (Structures section 3.11): cvc-identity-constraint
/// (field tuples, value equality, key presence, keyref resolution), and
/// the namespaces of selectors and fields (go-xslt
/// <code>identity_spec_test.go</code>). The selector and field XPath subset is
/// tested in XsdIdentityCompilerTest.
/// </summary>
[TestClass]
public sealed class XsdIdentityValidationTest
{
    private const string KeyIsbn = "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@isbn\"/></xs:key>";

    private sealed record Ic(string Name, string IcText, string Instance, bool Valid)
    {}

    private static readonly Ic[] Cases = {
        new Ic("key-ok", KeyIsbn, "<lib><book isbn=\"1\"/><book isbn=\"2\"/></lib>", true),
            new Ic("key-duplicate", KeyIsbn, "<lib><book isbn=\"1\"/><book isbn=\"1\"/></lib>", false),
            new Ic("key-missing-field", KeyIsbn, "<lib><book isbn=\"1\"/><book/></lib>", false),
            new Ic("unique-missing-field", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@isbn\"/></xs:unique>", "<lib><book isbn=\"1\"/><book/><book/></lib>", true),
            new Ic("unique-duplicate", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@isbn\"/></xs:unique>", "<lib><book isbn=\"1\"/><book isbn=\"1\"/></lib>", false),
            new Ic("key-element-field", "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"title\"/></xs:key>", "<lib><book><title>A</title></book><book><title>B</title></book></lib>", true),
            new Ic("key-element-field-dup", "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"title\"/></xs:key>", "<lib><book><title>A</title></book><book><title>A</title></book></lib>", false),
            new Ic("field-multiple-nodes", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"author\"/></xs:unique>", "<lib><book><author>x</author><author>y</author></book></lib>", false),
            new Ic("field-complex-element", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"meta\"/></xs:unique>", "<lib><book><meta><m/></meta></book></lib>", false),
            new Ic("multi-field-distinct", "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@a\"/><xs:field xpath=\"@b\"/></xs:key>", "<lib><book a=\"1\" b=\"1\"/><book a=\"1\" b=\"2\"/></lib>", true),
            new Ic("multi-field-dup", "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@a\"/><xs:field xpath=\"@b\"/></xs:key>", "<lib><book a=\"1\" b=\"2\"/><book a=\"1\" b=\"2\"/></lib>", false),
        // Tuples of three fields: the keys are joined in field order, so a shifted value is distinct
        new Ic("three-field-distinct", "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@a\"/><xs:field xpath=\"@b\"/><xs:field xpath=\"@n\"/></xs:key>", "<lib><book a=\"1\" b=\"2\" n=\"3\"/><book a=\"2\" b=\"1\" n=\"3\"/><book a=\"12\" b=\"\" n=\"3\"/></lib>", true),
            new Ic("three-field-dup", "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@a\"/><xs:field xpath=\"@b\"/><xs:field xpath=\"@n\"/></xs:key>", "<lib><book a=\"1\" b=\"2\" n=\"3.0\"/><book a=\"1\" b=\"2\" n=\"03\"/></lib>", false),
        // xs:string keys keep their whitespace and are compared as written
        new Ic("string-whitespace-distinct", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@s\"/></xs:unique>", "<lib><book s=\" x \"/><book s=\"x\"/></lib>", true),
            new Ic("string-equal", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@s\"/></xs:unique>", "<lib><book s=\" x \"/><book s=\" x \"/></lib>", false),
            new Ic("decimal-value-equal", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@n\"/></xs:unique>", "<lib><book n=\"1.0\"/><book n=\"01\"/></lib>", false),
            new Ic("decimal-value-distinct", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@n\"/></xs:unique>", "<lib><book n=\"1.0\"/><book n=\"1.5\"/></lib>", true),
            new Ic("string-lexical-distinct", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@s\"/></xs:unique>", "<lib><book s=\"1.0\"/><book s=\"1\"/></lib>", true),
            new Ic("selector-union", "<xs:unique name=\"u\"><xs:selector xpath=\"book | ref\"/><xs:field xpath=\"@isbn\"/></xs:unique>", "<lib><book isbn=\"1\"/><book isbn=\"2\"/></lib>", true),
            new Ic("selector-descendant", "<xs:unique name=\"u\"><xs:selector xpath=\".//author\"/><xs:field xpath=\".\"/></xs:unique>", "<lib><book><author>x</author></book><book><author>x</author></book></lib>", false),
            new Ic("selector-child-axis", "<xs:unique name=\"u\"><xs:selector xpath=\"child::book/child::title\"/><xs:field xpath=\".\"/></xs:unique>", "<lib><book><title>x</title></book><book><title>x</title></book></lib>", false),
            new Ic("selector-wildcard", "<xs:unique name=\"u\"><xs:selector xpath=\"*\"/><xs:field xpath=\"@isbn\"/></xs:unique>", "<lib><book isbn=\"1\"/><book isbn=\"1\"/></lib>", false),
            new Ic("field-attribute-axis", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"attribute::isbn\"/></xs:unique>", "<lib><book isbn=\"1\"/><book isbn=\"1\"/></lib>", false),
            new Ic("field-descendant", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\".//m\"/></xs:unique>", "<lib><book><meta><m>1</m></meta></book><book><meta><m>1</m></meta></book></lib>", false),
            new Ic("keyref-ok", KeyIsbn + "<xs:keyref name=\"r\" refer=\"k\"><xs:selector xpath=\"ref\"/><xs:field xpath=\"@to\"/></xs:keyref>", "<lib><book isbn=\"1\"/><ref to=\"1\"/><ref/></lib>", true),
            new Ic("keyref-dangling", KeyIsbn + "<xs:keyref name=\"r\" refer=\"k\"><xs:selector xpath=\"ref\"/><xs:field xpath=\"@to\"/></xs:keyref>", "<lib><book isbn=\"1\"/><ref to=\"2\"/></lib>", false),
            new Ic("keyref-to-unique", "<xs:unique name=\"u\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@isbn\"/></xs:unique><xs:keyref name=\"r\" refer=\"u\"><xs:selector xpath=\"ref\"/><xs:field xpath=\"@to\"/></xs:keyref>", "<lib><book isbn=\"1\"/><ref to=\"1\"/></lib>", true),
            new Ic("keyref-value-space", "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@n\"/></xs:key><xs:keyref name=\"r\" refer=\"k\"><xs:selector xpath=\"ref\"/><xs:field xpath=\"@num\"/></xs:keyref>", "<lib><book n=\"2\"/><ref num=\"2.00\"/></lib>", true),
            new Ic("keyref-integer-vs-decimal", "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@n\"/></xs:key><xs:keyref name=\"r\" refer=\"k\"><xs:selector xpath=\"ref\"/><xs:field xpath=\"@int\"/></xs:keyref>", "<lib><book n=\"3.0\"/><ref int=\"3\"/></lib>", true),
            new Ic("keyref-string-vs-decimal", "<xs:key name=\"k\"><xs:selector xpath=\"book\"/><xs:field xpath=\"@n\"/></xs:key><xs:keyref name=\"r\" refer=\"k\"><xs:selector xpath=\"ref\"/><xs:field xpath=\"@to\"/></xs:keyref>", "<lib><book n=\"3\"/><ref to=\"3\"/></lib>", false)
    };

    /// <summary>lib holds book children; the constraints are inserted into lib's declaration.</summary>
    private static string Lib(string identityConstraints)
    {
        return """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="lib"><xs:complexType><xs:sequence>
            <xs:element name="book" minOccurs="0" maxOccurs="unbounded"><xs:complexType><xs:sequence>
            <xs:element name="title" type="xs:string" minOccurs="0"/>
            <xs:element name="author" type="xs:string" minOccurs="0" maxOccurs="unbounded"/>
            <xs:element name="meta" minOccurs="0"><xs:complexType><xs:sequence><xs:element name="m" minOccurs="0"/></xs:sequence></xs:complexType></xs:element>
            </xs:sequence>
            <xs:attribute name="isbn" type="xs:string"/><xs:attribute name="n" type="xs:decimal"/>
            <xs:attribute name="s" type="xs:string"/><xs:attribute name="a" type="xs:string"/><xs:attribute name="b" type="xs:string"/>
            </xs:complexType></xs:element>
            <xs:element name="ref" minOccurs="0" maxOccurs="unbounded"><xs:complexType>
            <xs:attribute name="to" type="xs:string"/><xs:attribute name="num" type="xs:decimal"/><xs:attribute name="int" type="xs:integer"/>
            </xs:complexType></xs:element>
            </xs:sequence></xs:complexType>
            """ + identityConstraints + """
            </xs:element>
            </xs:schema>
            """;
    }

    [TestMethod]

    public void TestIdentityConstraintSemantics()
    {
        Tally tally = new Tally();
        foreach (Ic @case in Cases)
            foreach (var version in new XsdVersion[] { XsdVersion.V10, XsdVersion.V11 })
            {
                Compiled compiled = XsdTestSupport.Compile(Lib(@case.IcText), null, version);
                if (compiled.Verdict == Verdict.Unsupported)
                {
                    tally.undecided++;
                    continue;
                }
                Assert.IsTrue(compiled.Verdict == Verdict.Valid, @case.Name + ": " + compiled.Message);
                Verdict verdict = XsdTestSupport.Validate(compiled.Schema!, @case.Instance);
                if (verdict == Verdict.Unsupported)
                {
                    tally.undecided++;
                    continue;
                }
                tally.decided++;
                if ((verdict == Verdict.Valid) != @case.Valid)
                    tally.wrong.Add(@case.Name + "/" + version.ID + ": valid=" + (verdict == Verdict.Valid));
            }
        tally.Finish("identity constraints");
        Assert.IsTrue(tally.wrong.Count == 0, JavaExtensions.JavaString(tally.wrong));
    }

    private static string NsSchema(string identityConstraint, string schemaAttrs)
    {
        return """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:t" xmlns:t="urn:t" elementFormDefault="qualified" attributeFormDefault="qualified"
            """ + schemaAttrs + """
            >
              <xs:element name="root"><xs:complexType><xs:sequence>
                <xs:element name="it" maxOccurs="unbounded"><xs:complexType><xs:attribute name="id" type="xs:string"/></xs:complexType></xs:element>
              </xs:sequence></xs:complexType>
            """ + identityConstraint + """
            </xs:element></xs:schema>
            """;
    }

    /// <summary>
    /// Namespaced selectors and fields: prefixes resolve against the schema
    /// document's in-scope namespaces; 1.1 xpathDefaultNamespace sets the
    /// namespace of unprefixed names.
    /// </summary>
    [TestMethod]
    public void TestIdentityConstraintNamespaces()
    {
        string dup = "<t:root xmlns:t=\"urn:t\"><t:it t:id=\"1\"/><t:it t:id=\"1\"/></t:root>";
        // name, versions (0 both, 2 only 1.1), constraint, schema attributes, verdict on the duplicate
        object[][] cases = [
            [ "prefixed", (0), "<xs:unique name=\"u\"><xs:selector xpath=\"t:it\"/><xs:field xpath=\"@t:id\"/></xs:unique>", "", false ],
            // Unprefixed names are in no namespace: the selector selects nothing, so no duplicates are found
            [ "unprefixed-no-namespace", (0), "<xs:unique name=\"u\"><xs:selector xpath=\"it\"/><xs:field xpath=\"@t:id\"/></xs:unique>", "", true ],
            [ "ns-wildcard", (0), "<xs:unique name=\"u\"><xs:selector xpath=\"t:*\"/><xs:field xpath=\"@t:id\"/></xs:unique>", "", false ],
            [ "xpath-default-ns-selector", (2), "<xs:unique name=\"u\"><xs:selector xpath=\"it\" xpathDefaultNamespace=\"##targetNamespace\"/><xs:field xpath=\"@t:id\"/></xs:unique>", "", false ],
            [ "xpath-default-ns-schema", (2), "<xs:unique name=\"u\"><xs:selector xpath=\"it\"/><xs:field xpath=\"@t:id\"/></xs:unique>", " xpathDefaultNamespace=\"urn:t\"", false ],
            [ "xpath-default-ns-local", (2), "<xs:unique name=\"u\"><xs:selector xpath=\"it\"/><xs:field xpath=\"@t:id\"/></xs:unique>", " xpathDefaultNamespace=\"##local\"", true ] ];
        Tally tally = new Tally();
        foreach (object[] @case in cases)
            foreach (var version in XsdTestSupport.VersionsOf(((int?) @case[1]).Value))
            {
                Compiled compiled = XsdTestSupport.Compile(NsSchema((string)@case[2], (string)@case[3]), null, version);
                if (compiled.Verdict == Verdict.Unsupported)
                {
                    tally.undecided++;
                    continue;
                }
                Assert.IsTrue(compiled.Verdict == Verdict.Valid, @case[0] + ": " + compiled.Message);
                Verdict verdict = XsdTestSupport.Validate(compiled.Schema!, dup);
                if (verdict == Verdict.Unsupported)
                {
                    tally.undecided++;
                    continue;
                }
                tally.decided++;
                if ((verdict == Verdict.Valid) != ((bool?) @case[4]).Value)
                    tally.wrong.Add(@case[0] + "/" + version.ID + ": valid=" + (verdict == Verdict.Valid));
            }
        tally.Finish("identity constraint namespaces");
        Assert.IsTrue(tally.wrong.Count == 0, JavaExtensions.JavaString(tally.wrong));
    }

    private const string NilRule = "cvc-identity-constraint.4.2.3";

    /// <summary>go-xslt <code>ic</code>: a constraint of the given kind on element r.</summary>
    private static string IcImpl(string kind, string selector, params string[] fields)
    {
        StringBuilder sb = new StringBuilder("<xs:" + kind + " name=\"k\"><xs:selector xpath=\"" + selector + "\"/>");
        foreach (var field in fields)
            sb.Append("<xs:field xpath=\"").Append(field).Append("\"/>");
        return sb.Append("</xs:").Append(kind).Append('>').ToString();
    }

    private static RuleCase NillableCase(string name, int ver, string content, string globals, string ic, string instance, string rule)
    {
        return new RuleCase(name, ver, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
            globals +
            "<xs:element name=\"r\"><xs:complexType><xs:sequence>" +
            content +
            "</xs:sequence></xs:complexType>" +
            ic +
            "</xs:element></xs:schema>", instance, rule);
    }

    /// <summary>
    /// cvc-identity-constraint.4.2.3: no element member of the key-sequence of a
    /// key may be assessed against an element declaration whose {nillable} is
    /// true - whether or not the element is nilled (go-xslt
    /// <code>TestKeyFieldOnNillableElement</code>).
    /// </summary>
    [TestMethod]
    public void TestKeyFieldOnNillableElement()
    {
        string nillableI = "<xs:element name=\"i\" type=\"xs:string\" nillable=\"true\" maxOccurs=\"9\"/>";
        string plainI = "<xs:element name=\"i\" type=\"xs:string\" maxOccurs=\"9\"/>";
        string attrI = "<xs:element name=\"i\" nillable=\"true\" maxOccurs=\"9\"><xs:complexType><xs:simpleContent><xs:extension base=\"xs:string\"><xs:attribute name=\"a\" type=\"xs:string\"/></xs:extension></xs:simpleContent></xs:complexType></xs:element>";
        string globalI = "<xs:element name=\"i\" type=\"xs:string\" nillable=\"true\"/>";
        string plainG = "<xs:element name=\"i\" type=\"xs:string\"/>";
        string row = "<xs:element name=\"row\" maxOccurs=\"9\"><xs:complexType><xs:sequence><xs:element name=\"i\" type=\"xs:string\" nillable=\"true\" minOccurs=\"0\"/><xs:element name=\"j\" type=\"xs:string\" minOccurs=\"0\"/></xs:sequence></xs:complexType></xs:element>";
        // row has a type whose i is nillable, and in 1.1 an alternative that
        // restricts it to one whose i is not
        string altTypes = "<xs:complexType name=\"T\"><xs:sequence><xs:element name=\"i\" type=\"xs:string\" nillable=\"true\"/></xs:sequence><xs:attribute name=\"v\"/></xs:complexType>" +
            "<xs:complexType name=\"U\"><xs:complexContent><xs:restriction base=\"T\"><xs:sequence><xs:element name=\"i\" type=\"xs:string\"/></xs:sequence></xs:restriction></xs:complexContent></xs:complexType>";
        string altRow = "<xs:element name=\"row\" type=\"T\" maxOccurs=\"9\"><xs:alternative test=\"@v = 'u'\" type=\"U\"/></xs:element>";
        string sameMixed = "<xs:element name=\"i\" type=\"xs:string\"/><xs:element name=\"b\"/><xs:element name=\"i\" type=\"xs:string\" nillable=\"true\" minOccurs=\"0\"/>";
        int both = XsdTestSupport.VerBoth;
        XsdTestSupport.AssertRuleCases("key field on a nillable element", NillableCase("key", both, nillableI, "", IcImpl("key", "i", "."), "<r><i>a</i></r>", NilRule), NillableCase("key-nil-false", both, nillableI, "", IcImpl("key", "i", "."), "<r><i xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:nil=\"false\">a</i></r>", NilRule), NillableCase("key-nothing-selected", both, nillableI, "", IcImpl("key", "x", "."), "<r><i>a</i></r>", ""), NillableCase("unique", both, nillableI, "", IcImpl("unique", "i", "."), "<r><i>a</i><i>b</i></r>", ""), NillableCase("unique-duplicate", both, nillableI, "", IcImpl("unique", "i", "."), "<r><i>a</i><i>a</i></r>", "cvc-identity-constraint.4.1"), NillableCase("key-not-nillable", both, plainI, "", IcImpl("key", "i", "."), "<r><i>a</i><i>b</i></r>", ""), NillableCase("key-attribute-of-nillable", both, attrI, "", IcImpl("key", "i", "@a"), "<r><i a=\"1\">x</i><i a=\"2\">x</i></r>", ""), NillableCase("key-simple-content", both, attrI, "", IcImpl("key", "i", "."), "<r><i a=\"1\">x</i></r>", NilRule),
                                                                        // A keyref's own fields are not covered by the clause
                                                                        NillableCase("keyref", both, plainI + "<xs:element name=\"n\" type=\"xs:string\" nillable=\"true\"/>", "", IcImpl("key", "i", ".") +
                                                                            "<xs:keyref name=\"kr\" refer=\"k\"><xs:selector xpath=\"n\"/><xs:field xpath=\".\"/></xs:keyref>", "<r><i>a</i><n>a</n></r>", ""),
                                                                        // Any field counts; a target with a field missing violates 4.2.1 instead
                                                                        NillableCase("second-field", both, row, "", IcImpl("key", "row", "j", "i"), "<r><row><i>a</i><j>b</j></row></r>", NilRule), NillableCase("other-field", both, row, "", IcImpl("key", "row", "j"), "<r><row><i>a</i><j>b</j></row></r>", ""), NillableCase("field-missing", both, row, "", IcImpl("key", "row", "i", "j"), "<r><row><i>a</i></row></r>", "cvc-identity-constraint.4.2.1"),
                                                                        // The global declaration governs a reference, a substitution-group
                                                                        // member and a wildcard's child; none governs a skipped one
                                                                        NillableCase("ref", both, "<xs:element ref=\"i\"/>", globalI, IcImpl("key", "i", "."), "<r><i>a</i></r>", NilRule), NillableCase("subst-member", both, "<xs:element ref=\"h\"/>", "<xs:element name=\"h\" type=\"xs:string\"/><xs:element name=\"i\" substitutionGroup=\"h\" nillable=\"true\"/>", IcImpl("key", "i", "."), "<r><i>a</i></r>", NilRule), NillableCase("subst-head-only", both, "<xs:element ref=\"h\"/>", "<xs:element name=\"h\" type=\"xs:string\" nillable=\"true\"/><xs:element name=\"i\" substitutionGroup=\"h\"/>", IcImpl("key", "i", "."), "<r><i>a</i></r>", ""), NillableCase("lax-wildcard", both, "<xs:any processContents=\"lax\"/>", globalI, IcImpl("key", "i", "."), "<r><i>a</i></r>", NilRule), NillableCase("lax-wildcard-not-nillable", both, "<xs:any processContents=\"lax\"/>", plainG, IcImpl("key", "i", "."), "<r><i>a</i></r>", ""), NillableCase("skip-wildcard", both, "<xs:any processContents=\"skip\"/>", globalI, IcImpl("key", "i", "."), "<r><i>a</i></r>", ""),
                                                                        // Two particles of one name may differ in {nillable}: the child's place says which governs
                                                                        NillableCase("same-name-mixed", both, sameMixed, "", IcImpl("key", "i", "."), "<r><i>a</i><b/></r>", ""), NillableCase("same-name-second", both, sameMixed, "", IcImpl("key", "i", "."), "<r><i>a</i><b/><i>c</i></r>", NilRule), NillableCase("same-name-nillable-first", both, "<xs:element name=\"i\" type=\"xs:string\" nillable=\"true\" minOccurs=\"0\"/><xs:element name=\"b\"/><xs:element name=\"i\" type=\"xs:string\"/>", "", IcImpl("key", "i", "."), "<r><b/><i>c</i></r>", ""),
                                                                        // Also where the declaration's default is the value
                                                                        NillableCase("defaulted", both, "<xs:element name=\"i\" type=\"xs:string\" nillable=\"true\" default=\"x\"/>", "", IcImpl("key", "i", "."), "<r><i/></r>", NilRule), NillableCase("same-name-both", both, "<xs:element name=\"i\" type=\"xs:string\" nillable=\"true\"/><xs:element name=\"b\"/><xs:element name=\"i\" type=\"xs:string\" nillable=\"true\" minOccurs=\"0\"/>", "", IcImpl("key", "i", "."), "<r><i>a</i><b/></r>", NilRule),
                                                                        // The child after b is the wildcard's, governed by the global i
                                                                        NillableCase("wildcard-after-particle", both, "<xs:element name=\"i\" type=\"xs:string\" nillable=\"true\" minOccurs=\"0\"/><xs:element name=\"b\"/><xs:any processContents=\"lax\"/>", plainG, IcImpl("key", "i", "."), "<r><b/><i>a</i></r>", ""), NillableCase("alternative-not-nillable", XsdTestSupport.Ver11, altRow, altTypes, IcImpl("key", "row", "i"), "<r><row v=\"u\"><i>a</i></row></r>", ""), NillableCase("alternative-not-selected", XsdTestSupport.Ver11, altRow, altTypes, IcImpl("key", "row", "i"), "<r><row v=\"t\"><i>a</i></row></r>", NilRule));
    }

    private static string DefaultsSchema(string model, string ic, string globals)
    {
        return "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:p=\"urn:p\"><xs:element name=\"r\"><xs:complexType>" +
            model +
            "</xs:complexType>" +
            ic +
            "</xs:element>" +
            globals +
            "</xs:schema>";
    }

    private static string Seq(string items)
    {
        return "<xs:sequence>" + items + "</xs:sequence>";
    }

    private static RuleCase Vc(string name, string schema, string instance, bool valid)
    {
        return new RuleCase(name, XsdTestSupport.VerBoth, schema, instance, valid ? "" : XsdTestSupport.AnyRule);
    }

    /// <summary>
    /// A field that selects an element without content takes the default or
    /// fixed value of the element's declaration into the key-sequence (section
    /// 3.11.4: the [schema actual value] in 1.1, the [schema normalized value] in
    /// 1.0), for keyref as well (go-xslt
    /// <code>TestIdentityConstraintElementDefaults</code>).
    /// </summary>
    [TestMethod]
    public void TestIdentityConstraintElementDefaults()
    {
        string self = "<xs:selector xpath=\"i\"/><xs:field xpath=\".\"/>";
        string uni = "<xs:unique name=\"u\">" + self + "</xs:unique>";
        string key = "<xs:key name=\"k\">" + self + "</xs:key>";
        string @ref = "<xs:keyref name=\"f\" refer=\"k\"><xs:selector xpath=\"j\"/><xs:field xpath=\".\"/></xs:keyref>";
        Func<string, string> elemI = s => Seq("<xs:element name=\"i\" maxOccurs=\"9\" " + s + "/>");
        string str = elemI("type=\"xs:string\" default=\"x\"");
        string ij = Seq("<xs:element name=\"i\" type=\"xs:string\" default=\"x\" maxOccurs=\"9\"/><xs:element name=\"j\" type=\"xs:string\" default=\"x\" minOccurs=\"0\" maxOccurs=\"9\"/>");
        string ijy = Seq("<xs:element name=\"i\" type=\"xs:string\" maxOccurs=\"9\"/><xs:element name=\"j\" type=\"xs:string\" fixed=\"y\" minOccurs=\"0\" maxOccurs=\"9\"/>");
        // Two particles of one name (and type) with different defaults
        string twice = Seq("<xs:element name=\"i\" type=\"xs:string\" default=\"x\"/><xs:element name=\"b\"/><xs:element name=\"i\" type=\"xs:string\" default=\"y\" maxOccurs=\"9\"/>");
        string xsi = " xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"";
        string small = "<xs:simpleType name=\"small\"><xs:restriction base=\"xs:decimal\"><xs:maxInclusive value=\"9\"/></xs:restriction></xs:simpleType>";
        string sc = "<xs:complexType name=\"sc\"><xs:simpleContent><xs:extension base=\"xs:string\"><xs:attribute name=\"a\"/></xs:extension></xs:simpleContent></xs:complexType>";
        string head = "<xs:element name=\"h\" type=\"xs:string\"/><xs:element name=\"m\" type=\"xs:string\" substitutionGroup=\"h\" default=\"x\"/>";
        string childUni = "<xs:unique name=\"u\"><xs:selector xpath=\"t\"/><xs:field xpath=\"i\"/></xs:unique>";
        string anyUni = "<xs:unique name=\"u\"><xs:selector xpath=\"*\"/><xs:field xpath=\".\"/></xs:unique>";
        XsdTestSupport.AssertRuleCases("element defaults in key-sequences", Vc("default-dup", DefaultsSchema(str, uni, ""), "<r><i/><i>x</i></r>", false), Vc("default-dup-both-empty", DefaultsSchema(str, uni, ""), "<r><i/><i></i></r>", false), Vc("default-distinct", DefaultsSchema(str, uni, ""), "<r><i/><i>y</i></r>", true), Vc("no-default", DefaultsSchema(elemI("type=\"xs:string\""), uni, ""), "<r><i/><i>x</i></r>", true), Vc("no-default-dup", DefaultsSchema(elemI("type=\"xs:string\""), uni, ""), "<r><i/><i/></r>", false), Vc("comment-is-no-content", DefaultsSchema(str, uni, ""), "<r><i><!--c--></i><i>x</i></r>", false), Vc("white-space-is-content", DefaultsSchema(str, uni, ""), "<r><i> </i><i>x</i></r>", true), Vc("fixed-dup", DefaultsSchema(elemI("type=\"xs:string\" fixed=\"x\""), uni, ""), "<r><i/><i>x</i></r>", false), Vc("fixed-once", DefaultsSchema(elemI("type=\"xs:string\" fixed=\"x\""), uni, ""), "<r><i/></r>", true), Vc("key-dup", DefaultsSchema(str, key, ""), "<r><i/><i>x</i></r>", false), Vc("key-distinct", DefaultsSchema(str, key, ""), "<r><i/><i>y</i></r>", true),
                                                                        // The value space and the white space of the governing type
                                                                        Vc("decimal-dup", DefaultsSchema(elemI("type=\"xs:decimal\" default=\"1.0\""), uni, ""), "<r><i/><i>01</i></r>", false), Vc("decimal-distinct", DefaultsSchema(elemI("type=\"xs:decimal\" default=\"1.0\""), uni, ""), "<r><i/><i>10</i></r>", true), Vc("token-dup", DefaultsSchema(elemI("type=\"xs:token\" default=\" x  y \""), uni, ""), "<r><i/><i>x y</i></r>", false), Vc("list-dup", DefaultsSchema(elemI("type=\"xs:NMTOKENS\" default=\"a  b\""), uni, ""), "<r><i/><i>a b</i></r>", false), Vc("list-distinct", DefaultsSchema(elemI("type=\"xs:NMTOKENS\" default=\"a  b\""), uni, ""), "<r><i/><i>ab</i></r>", true), Vc("xsi-type-dup", DefaultsSchema(elemI("type=\"xs:decimal\" default=\"1.0\""), uni, small), "<r" + xsi + "><i xsi:type=\"small\"/><i>1</i></r>", false), Vc("xsi-type-distinct", DefaultsSchema(elemI("type=\"xs:decimal\" default=\"1.0\""), uni, small), "<r" + xsi + "><i xsi:type=\"small\"/><i>2</i></r>", true),
                                                                        // A QName default is read with the schema's prefixes
                                                                        Vc("qname-dup", DefaultsSchema(elemI("type=\"xs:QName\" default=\"p:n\""), uni, ""), "<r xmlns:p=\"urn:other\"><i/><i xmlns:q=\"urn:p\">q:n</i></r>", false), Vc("qname-distinct", DefaultsSchema(elemI("type=\"xs:QName\" default=\"p:n\""), uni, ""), "<r xmlns:p=\"urn:other\"><i/><i>p:n</i></r>", true),
                                                                        // Complex type with simple content; a nilled element has no value
                                                                        Vc("simple-content-dup", DefaultsSchema(elemI("type=\"sc\" default=\"x\""), uni, sc), "<r><i a=\"1\"/><i a=\"2\">x</i></r>", false), Vc("simple-content-distinct", DefaultsSchema(elemI("type=\"sc\" default=\"x\""), uni, sc), "<r><i a=\"1\"/><i a=\"2\">y</i></r>", true), Vc("nilled", DefaultsSchema(elemI("type=\"xs:string\" default=\"x\" nillable=\"true\""), uni, ""), "<r" + xsi + "><i xsi:nil=\"true\"/><i>x</i></r>", true), Vc("nillable-not-nilled", DefaultsSchema(elemI("type=\"xs:string\" default=\"x\" nillable=\"true\""), uni, ""), "<r" + xsi + "><i xsi:nil=\"false\"/><i>x</i></r>", false),
                                                                        // The declaration: a child of the target, a substitution-group member,
                                                                        // one of several particles of the same name
                                                                        Vc("child-field-dup", DefaultsSchema(Seq("<xs:element name=\"t\" maxOccurs=\"9\"><xs:complexType>" + str + "</xs:complexType></xs:element>"), childUni, ""), "<r><t><i/></t><t><i>x</i></t></r>", false), Vc("child-field-absent", DefaultsSchema(Seq("<xs:element name=\"t\" maxOccurs=\"9\"><xs:complexType>" +
                                                                            Seq("<xs:element name=\"i\" type=\"xs:string\" default=\"x\" minOccurs=\"0\"/>") +
                                                                            "</xs:complexType></xs:element>"), childUni, ""), "<r><t/><t/><t><i/></t></r>", true), Vc("member-dup", DefaultsSchema(Seq("<xs:element ref=\"h\" maxOccurs=\"9\"/>"), anyUni, head), "<r><h>x</h><m/></r>", false), Vc("member-distinct", DefaultsSchema(Seq("<xs:element ref=\"h\" maxOccurs=\"9\"/>"), anyUni, head), "<r><h/><m/></r>", true), Vc("same-name-distinct", DefaultsSchema(twice, uni, ""), "<r><i/><b/><i/></r>", true), Vc("same-name-first", DefaultsSchema(twice, uni, ""), "<r><i/><b/><i>x</i></r>", false), Vc("same-name-first-distinct", DefaultsSchema(twice, uni, ""), "<r><i/><b/><i>y</i></r>", true), Vc("same-name-second", DefaultsSchema(twice, uni, ""), "<r><i>y</i><b/><i/></r>", false),
                                                                        // keyref: the default counts on both sides
                                                                        Vc("keyref-both-default", DefaultsSchema(ij, key + @ref, ""), "<r><i/><j/></r>", true), Vc("keyref-key-default", DefaultsSchema(ij, key + @ref, ""), "<r><i/><j>x</j></r>", true), Vc("keyref-ref-default", DefaultsSchema(ij, key + @ref, ""), "<r><i>x</i><j/></r>", true), Vc("keyref-ref-default-dangling", DefaultsSchema(ij, key + @ref, ""), "<r><i>z</i><j/></r>", false), Vc("keyref-key-default-dangling", DefaultsSchema(ij, key + @ref, ""), "<r><i/><j>z</j></r>", false), Vc("keyref-fixed", DefaultsSchema(ijy, key + @ref, ""), "<r><i>y</i><j/></r>", true), Vc("keyref-fixed-not-empty-text", DefaultsSchema(ijy, key + @ref, ""), "<r><i/><j/></r>", false));
    }

    private static string NilledFieldSchema(string ic)
    {
        return """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:complexType name="ab"><xs:sequence>
            <xs:element name="a" type="xs:string" nillable="true" minOccurs="0"/>
            <xs:element name="b" type="xs:string" nillable="true" minOccurs="0"/>
            </xs:sequence></xs:complexType>
            <xs:complexType name="sc"><xs:simpleContent><xs:extension base="xs:string"><xs:attribute name="x"/></xs:extension></xs:simpleContent></xs:complexType>
            <xs:element name="g" type="xs:string" nillable="true"/>
            <xs:element name="r"><xs:complexType><xs:sequence>
            <xs:element name="i" type="xs:string" nillable="true" minOccurs="0" maxOccurs="9"/>
            <xs:element name="n" type="xs:string" minOccurs="0" maxOccurs="9"/>
            <xs:element name="c" type="sc" nillable="true" minOccurs="0" maxOccurs="9"/>
            <xs:element name="ref" type="xs:string" nillable="true" minOccurs="0" maxOccurs="9"/>
            <xs:element name="p" type="ab" minOccurs="0" maxOccurs="9"/>
            <xs:element name="q" type="ab" minOccurs="0" maxOccurs="9"/>
            <xs:element name="w" minOccurs="0"><xs:complexType><xs:sequence><xs:any processContents="lax" maxOccurs="9"/></xs:sequence></xs:complexType></xs:element>
            </xs:sequence></xs:complexType>
            """ + ic + "</xs:element></xs:schema>";
    }

    /// <summary>Two cases of one body, for 1.0 and 1.1, with the clause number of each ("" for valid).</summary>
    private static void AddNilled(List<RuleCase> cases, string name, string ic, string body, string clause10, string clause11)
    {
        string instance = "<r xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
            body +
            "</r>";
        cases.Add(new RuleCase(name, XsdTestSupport.Ver10, NilledFieldSchema(ic), instance, clause10.Length == 0 ? "" : "cvc-identity-constraint." + clause10));
        cases.Add(new RuleCase(name, XsdTestSupport.Ver11, NilledFieldSchema(ic), instance, clause11.Length == 0 ? "" : "cvc-identity-constraint." + clause11));
    }

    /// <summary>
    /// Fields that select a nilled element (section 3.11.4). It has no value in
    /// either version, so two of them are never equal. In 1.1 the key-sequence is
    /// shorter than {fields} and the target leaves the qualified node set: a key
    /// fails on clause 4.2.1, a keyref is not checked. In 1.0 (go-xslt's reading,
    /// see XsdIdentityValidator) the target stays in it: a key fails on
    /// clause 4.2.3 and a keyref finds no equal entry (clause 4.3). Exactly one
    /// error is expected (go-xslt <code>TestIdentityConstraintNilledField</code>).
    /// </summary>
    [TestMethod]
    public void TestIdentityConstraintNilledField()
    {
        string unique = "<xs:unique name=\"u\"><xs:selector xpath=\"i\"/><xs:field xpath=\".\"/></xs:unique>";
        string key = "<xs:key name=\"k\"><xs:selector xpath=\"i\"/><xs:field xpath=\".\"/></xs:key>";
        // n is not nillable (4.2.3)
        string keyN = "<xs:key name=\"k\"><xs:selector xpath=\"n\"/><xs:field xpath=\".\"/></xs:key>";
        string refTo = "<xs:keyref name=\"f\" refer=\"";
        string refRest = "\"><xs:selector xpath=\"ref\"/><xs:field xpath=\".\"/></xs:keyref>";
        string pair = "<xs:unique name=\"p\"><xs:selector xpath=\"p\"/><xs:field xpath=\"a\"/><xs:field xpath=\"b\"/></xs:unique>";
        string pairKey = "<xs:key name=\"pk\"><xs:selector xpath=\"p\"/><xs:field xpath=\"a\"/><xs:field xpath=\"b\"/></xs:key>";
        string pairRef = pairKey +
            "<xs:keyref name=\"pf\" refer=\"pk\"><xs:selector xpath=\"q\"/><xs:field xpath=\"a\"/><xs:field xpath=\"b\"/></xs:keyref>";
        string wild = "<xs:unique name=\"w\"><xs:selector xpath=\"w/*\"/><xs:field xpath=\".\"/></xs:unique>";
        string nil = " xsi:nil=\"true\"/>";
        List<RuleCase> cases = new();
        AddNilled(cases, "unique-two-nilled", unique, "<i" + nil + "<i" + nil, "", "");
        AddNilled(cases, "unique-nil-1", unique, "<i xsi:nil=\"1\"/><i xsi:nil=\"1\"/>", "", "");
        AddNilled(cases, "unique-nilled-and-empty", unique, "<i" + nil + "<i/>", "", "");
        // xsi:nil="false" is not nilled: the value is the empty string
        AddNilled(cases, "unique-two-empty", unique, "<i/><i xsi:nil=\"false\"/>", "4.1", "4.1");
        AddNilled(cases, "unique-equal-beside-nilled", unique, "<i>x</i><i" + nil + "<i>x</i>", "4.1", "4.1");
        AddNilled(cases, "unique-simple-content", "<xs:unique name=\"u\"><xs:selector xpath=\"c\"/><xs:field xpath=\".\"/></xs:unique>", "<c" + nil + "<c" + nil, "", "");
        // A nilled target whose field is an attribute has its value
        AddNilled(cases, "unique-attribute-of-nilled", "<xs:unique name=\"u\"><xs:selector xpath=\"c\"/><xs:field xpath=\"@x\"/></xs:unique>", "<c x=\"1\"" + nil + "<c x=\"1\"" + nil, "4.1", "4.1");
        AddNilled(cases, "unique-pair-one-nilled", pair, "<p><a>1</a><b" + nil + "</p><p><a>1</a><b" + nil + "</p>", "", "");
        AddNilled(cases, "unique-pair-equal", pair, "<p><a>1</a><b/></p><p><a>1</a><b/></p>", "4.1", "4.1");
        // Below a lax wildcard: g has a global nillable declaration, h has none and so cannot be nilled
        AddNilled(cases, "unique-wildcard-declared", wild, "<w><g" + nil + "<g" + nil + "</w>", "", "");
        AddNilled(cases, "unique-wildcard-undeclared", wild, "<w><h xsi:type=\"xs:string\"" + nil + "<h xsi:type=\"xs:string\"" + nil + "</w>", "4.1", "4.1");
        AddNilled(cases, "key-nilled", key, "<i" + nil, "4.2.3", "4.2.1");
        AddNilled(cases, "key-pair-nilled", pairKey, "<p><a" + nil + "<b>1</b></p>", "4.2.3", "4.2.1");
        // The missing field takes the target out of 1.0's qualified node set too
        AddNilled(cases, "key-pair-nilled-and-missing", pairKey, "<p><a" + nil + "</p>", "4.2.1", "4.2.1");
        AddNilled(cases, "keyref-nilled", keyN + refTo + "k" + refRest, "<n>x</n><ref>x</ref><ref" + nil, "4.3", "");
        AddNilled(cases, "keyref-ok", keyN + refTo + "k" + refRest, "<n>x</n><ref>x</ref>", "", "");
        AddNilled(cases, "keyref-empty", keyN + refTo + "k" + refRest, "<n>x</n><ref/>", "4.3", "4.3");
        AddNilled(cases, "keyref-nilled-to-nilled", unique + refTo + "u" + refRest, "<i" + nil + "<ref" + nil, "4.3", "");
        // A nilled target is no entry an empty value could refer to
        AddNilled(cases, "keyref-empty-to-nilled", unique + refTo + "u" + refRest, "<i" + nil + "<ref/>", "4.3", "4.3");
        AddNilled(cases, "keyref-pair-nilled-and-missing", pairRef, "<q><a" + nil + "</q>", "", "");
        XsdTestSupport.AssertRuleCases("nilled identity-constraint fields", true, cases.ToArray());
    }
}
