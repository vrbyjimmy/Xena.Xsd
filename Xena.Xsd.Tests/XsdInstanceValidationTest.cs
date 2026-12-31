// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Xdm;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Instance validity per the validation rules of Structures section 3.3.4
/// (cvc-elt), 3.4.4 (cvc-complex-type), 3.10.4 (cvc-wildcard), 3.15.4 / 3.3.4
/// for ID/IDREF (cvc-id) and 3.9.4 particles with substitution groups (go-xslt
/// <code>instance_spec_test.go</code>). While the simple type and content model
/// phases are stubs a case may be undecidable; a decided verdict must be the
/// expected one.
/// </summary>
[TestClass]
public sealed class XsdInstanceValidationTest
{
    /// <summary>Declares the global components the instance tests use. Any global element may serve as the validation root.</summary>
    internal static readonly string Prelude = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
        <xs:complexType name="Base"><xs:sequence><xs:element name="a" type="xs:string"/></xs:sequence></xs:complexType>
        <xs:complexType name="Ext"><xs:complexContent><xs:extension base="Base"><xs:sequence><xs:element name="b" type="xs:int"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>
        <xs:complexType name="Res"><xs:complexContent><xs:restriction base="Base"><xs:sequence><xs:element name="a" type="xs:string" fixed="r"/></xs:sequence></xs:restriction></xs:complexContent></xs:complexType>
        <xs:complexType name="NoExt" block="extension"><xs:sequence><xs:element name="a" type="xs:string"/></xs:sequence></xs:complexType>
        <xs:complexType name="NoExtD"><xs:complexContent><xs:extension base="NoExt"><xs:sequence><xs:element name="b" type="xs:int"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>
        <xs:complexType name="Abs" abstract="true"><xs:sequence/></xs:complexType>
        <xs:complexType name="Conc"><xs:complexContent><xs:extension base="Abs"/></xs:complexContent></xs:complexType>
        <xs:simpleType name="IntOrDate"><xs:union memberTypes="xs:int xs:date"/></xs:simpleType>

        <xs:element name="eBase" type="Base"/>
        <xs:element name="eBlocked" type="Base" block="extension"/>
        <xs:element name="eNoExt" type="NoExt"/>
        <xs:element name="eAbs" type="Base" abstract="true"/>
        <xs:element name="eAbsType" type="Abs"/>
        <xs:element name="eNil" type="xs:int" nillable="true"/>
        <xs:element name="eNilFixed" type="xs:int" nillable="true" fixed="5"/>
        <xs:element name="eInt" type="xs:int"/>
        <xs:element name="eUnion" type="IntOrDate"/>
        <xs:element name="eNilCT" type="Base" nillable="true"/>
        <xs:element name="eDef" type="xs:int" default="7"/>
        <xs:element name="eFix" type="xs:string" fixed="x"/>
        <xs:element name="eFixCT" fixed="x"><xs:complexType mixed="true"><xs:sequence><xs:element name="a" minOccurs="0"/></xs:sequence></xs:complexType></xs:element>
        <xs:element name="eMixed"><xs:complexType mixed="true"><xs:sequence><xs:element name="a" type="xs:string" maxOccurs="unbounded"/></xs:sequence></xs:complexType></xs:element>
        <xs:element name="eEmpty"><xs:complexType/></xs:element>
        <xs:element name="eAnyType"/>
        <xs:element name="eSC"><xs:complexType><xs:simpleContent><xs:extension base="xs:int"><xs:attribute name="u" type="xs:int"/></xs:extension></xs:simpleContent></xs:complexType></xs:element>
        <xs:element name="eAttrs"><xs:complexType>
        <xs:attribute name="req" type="xs:int" use="required"/>
        <xs:attribute name="opt" type="xs:string" default="d"/>
        <xs:attribute name="fix" type="xs:string" fixed="f"/>
        <xs:attribute name="no" type="xs:string" use="prohibited"/>
        </xs:complexType></xs:element>
        <xs:element name="eAnyAttr"><xs:complexType><xs:anyAttribute namespace="##other" processContents="lax"/></xs:complexType></xs:element>
        <xs:element name="eAnyAttrStrict"><xs:complexType><xs:anyAttribute processContents="strict"/></xs:complexType></xs:element>
        <xs:attribute name="gAttr" type="xs:int"/>
        <xs:element name="eStrict"><xs:complexType><xs:sequence><xs:any processContents="strict" maxOccurs="unbounded"/></xs:sequence></xs:complexType></xs:element>
        <xs:element name="eLax"><xs:complexType><xs:sequence><xs:any processContents="lax" maxOccurs="unbounded"/></xs:sequence></xs:complexType></xs:element>
        <xs:element name="eSkip"><xs:complexType><xs:sequence><xs:any processContents="skip" maxOccurs="unbounded"/></xs:sequence></xs:complexType></xs:element>
        <xs:element name="eOther"><xs:complexType><xs:sequence><xs:any namespace="##other" processContents="lax"/></xs:sequence></xs:complexType></xs:element>
        <xs:element name="eList"><xs:complexType><xs:sequence><xs:any namespace="urn:a ##local" processContents="skip"/></xs:sequence></xs:complexType></xs:element>
        <xs:element name="eIDs"><xs:complexType><xs:sequence><xs:element name="item" maxOccurs="unbounded"><xs:complexType>
        <xs:attribute name="id" type="xs:ID"/><xs:attribute name="ref" type="xs:IDREF"/><xs:attribute name="refs" type="xs:IDREFS"/>
        </xs:complexType></xs:element><xs:element name="cid" type="xs:ID" minOccurs="0" maxOccurs="unbounded"/></xs:sequence></xs:complexType></xs:element>
        <xs:element name="h" type="Base"/>
        <xs:element name="m" type="Ext" substitutionGroup="h"/>
        <xs:element name="mm" substitutionGroup="m"/>
        <xs:element name="hb" type="Base" block="substitution"/>
        <xs:element name="mb" substitutionGroup="hb"/>
        <xs:element name="hx" type="Base" block="extension"/>
        <xs:element name="mx" type="Ext" substitutionGroup="hx"/>
        <xs:element name="ha" type="Base" abstract="true"/>
        <xs:element name="ma" substitutionGroup="ha"/>
        <xs:element name="eHold"><xs:complexType><xs:sequence>
        <xs:element ref="h" minOccurs="0"/><xs:element ref="hb" minOccurs="0"/><xs:element ref="hx" minOccurs="0"/><xs:element ref="ha" minOccurs="0"/>
        </xs:sequence></xs:complexType></xs:element>
        <xs:element name="eChoice"><xs:complexType><xs:choice minOccurs="2" maxOccurs="3"><xs:element name="p"/><xs:element name="q"/></xs:choice></xs:complexType></xs:element>
        <xs:element name="eAll"><xs:complexType><xs:all><xs:element name="p"/><xs:element name="q" minOccurs="0"/></xs:all></xs:complexType></xs:element>
        </xs:schema>
        """;

    private const string Xsi = " xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"";

    private sealed record Inst(string Name, string Instance, bool Valid)
    {}

    private static readonly Inst[] Cases = {
        new Inst("plain", "<eBase><a>x</a></eBase>", true),
            new Inst("undeclared-root", "<nope/>", false),
            new Inst("root-wrong-namespace", "<eBase xmlns=\"urn:x\"><a>x</a></eBase>", false),
            new Inst("xsi-type-extension", "<eBase" + Xsi + " xsi:type=\"Ext\"><a>x</a><b>1</b></eBase>", true),
            new Inst("xsi-type-extension-incomplete", "<eBase" + Xsi + " xsi:type=\"Ext\"><a>x</a></eBase>", false),
            new Inst("xsi-type-restriction", "<eBase" + Xsi + " xsi:type=\"Res\"><a>r</a></eBase>", true),
            new Inst("xsi-type-restriction-fixed", "<eBase" + Xsi + " xsi:type=\"Res\"><a>x</a></eBase>", false),
            new Inst("xsi-type-not-derived", "<eBase" + Xsi + " xsi:type=\"xs:int\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">1</eBase>", false),
            new Inst("xsi-type-unknown", "<eBase" + Xsi + " xsi:type=\"Nope\"><a>x</a></eBase>", false),
            new Inst("xsi-type-not-qname", "<eBase" + Xsi + " xsi:type=\"1x\"><a>x</a></eBase>", false),
            new Inst("xsi-type-blocked-by-element", "<eBlocked" + Xsi + " xsi:type=\"Ext\"><a>x</a><b>1</b></eBlocked>", false),
            new Inst("xsi-type-restriction-not-blocked", "<eBlocked" + Xsi + " xsi:type=\"Res\"><a>r</a></eBlocked>", true),
            new Inst("xsi-type-blocked-by-type", "<eNoExt" + Xsi + " xsi:type=\"NoExtD\"><a>x</a><b>1</b></eNoExt>", false),
            new Inst("xsi-type-simple-derived", "<eInt" + Xsi + " xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xsi:type=\"xs:short\">5</eInt>", true),
            new Inst("xsi-type-simple-derived-range", "<eInt" + Xsi + " xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xsi:type=\"xs:short\">100000</eInt>", false),
            new Inst("xsi-type-simple-not-derived", "<eInt" + Xsi + " xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xsi:type=\"xs:string\">5</eInt>", false),
            new Inst("xsi-type-union-member", "<eUnion" + Xsi + " xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xsi:type=\"xs:int\">5</eUnion>", true),
            new Inst("xsi-type-union-member-value", "<eUnion" + Xsi + " xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xsi:type=\"xs:int\">2020-01-01</eUnion>", false),
            new Inst("union-value", "<eUnion>2020-01-01</eUnion>", true),
            new Inst("anytype-xsi-type", "<eAnyType" + Xsi + " xsi:type=\"Base\"><a>x</a></eAnyType>", true),
            new Inst("anytype-xsi-type-violated", "<eAnyType" + Xsi + " xsi:type=\"Base\"><z/></eAnyType>", false),
            new Inst("abstract-element", "<eAbs><a>x</a></eAbs>", false),
            new Inst("abstract-type", "<eAbsType/>", false),
            new Inst("abstract-type-xsi-concrete", "<eAbsType" + Xsi + " xsi:type=\"Conc\"/>", true),
            new Inst("nil-empty", "<eNil" + Xsi + " xsi:nil=\"true\"/>", true),
            new Inst("nil-numeric-true", "<eNil" + Xsi + " xsi:nil=\"1\"/>", true),
            new Inst("nil-with-content", "<eNil" + Xsi + " xsi:nil=\"true\">3</eNil>", false),
            new Inst("nil-false-content", "<eNil" + Xsi + " xsi:nil=\"false\">3</eNil>", true),
            new Inst("nil-false-empty", "<eNil" + Xsi + " xsi:nil=\"false\"/>", false),
            new Inst("nil-bad-value", "<eNil" + Xsi + " xsi:nil=\"maybe\"/>", false),
            new Inst("nil-not-nillable", "<eInt" + Xsi + " xsi:nil=\"true\"/>", false),
            new Inst("nil-and-fixed", "<eNilFixed" + Xsi + " xsi:nil=\"true\"/>", false),
            new Inst("nil-complex-empty", "<eNilCT" + Xsi + " xsi:nil=\"true\"/>", true),
            new Inst("nil-complex-with-child", "<eNilCT" + Xsi + " xsi:nil=\"true\"><a>x</a></eNilCT>", false),
            new Inst("nil-complex-missing-child", "<eNilCT/>", false),
            new Inst("default-applied", "<eDef/>", true),
            new Inst("default-invalid-given", "<eDef>x</eDef>", false),
            new Inst("fixed-match", "<eFix>x</eFix>", true),
            new Inst("fixed-empty", "<eFix/>", true),
            new Inst("fixed-mismatch", "<eFix>y</eFix>", false),
            new Inst("fixed-mixed-match", "<eFixCT>x</eFixCT>", true),
            new Inst("fixed-mixed-mismatch", "<eFixCT>y</eFixCT>", false),
            new Inst("fixed-mixed-with-child", "<eFixCT>x<a/></eFixCT>", false),
            new Inst("mixed-text-and-elements", "<eMixed>t<a>x</a>u<a>y</a>v</eMixed>", true),
            new Inst("mixed-missing-element", "<eMixed>t</eMixed>", false),
            new Inst("empty-ok", "<eEmpty/>", true),
            new Inst("empty-with-text", "<eEmpty>x</eEmpty>", false),
            new Inst("empty-with-child", "<eEmpty><a/></eEmpty>", false),
            new Inst("element-only-text", "<eBase>t<a>x</a></eBase>", false),
            new Inst("element-only-comment-pi", "<eBase><!-- c --><?p x?><a>x</a></eBase>", true),
            new Inst("anytype-anything", "<eAnyType z=\"1\">t<q><r/></q></eAnyType>", true),
            new Inst("simple-content-ok", "<eSC u=\"1\">5</eSC>", true),
            new Inst("simple-content-bad-attr", "<eSC u=\"x\">5</eSC>", false),
            new Inst("simple-content-bad-value", "<eSC>x</eSC>", false),
            new Inst("simple-content-child", "<eSC><a/></eSC>", false),
            new Inst("attrs-required-present", "<eAttrs req=\"1\"/>", true),
            new Inst("attrs-required-missing", "<eAttrs/>", false),
            new Inst("attrs-required-bad", "<eAttrs req=\"x\"/>", false),
            new Inst("attrs-fixed-match", "<eAttrs req=\"1\" fix=\"f\"/>", true),
            new Inst("attrs-fixed-mismatch", "<eAttrs req=\"1\" fix=\"g\"/>", false),
            new Inst("attrs-prohibited", "<eAttrs req=\"1\" no=\"z\"/>", false),
            new Inst("attrs-undeclared", "<eAttrs req=\"1\" extra=\"z\"/>", false),
            new Inst("attrs-xsi-allowed", "<eAttrs req=\"1\"" + Xsi + " xsi:noNamespaceSchemaLocation=\"x.xsd\"/>", true),
            new Inst("attrs-xmlns-ignored", "<eAttrs req=\"1\" xmlns:p=\"urn:p\"/>", true),
            new Inst("any-attr-other", "<eAnyAttr xmlns:p=\"urn:p\" p:z=\"1\"/>", true),
            new Inst("any-attr-other-local", "<eAnyAttr z=\"1\"/>", false),
            new Inst("any-attr-strict-declared", "<eAnyAttrStrict gAttr=\"1\"/>", true),
            new Inst("any-attr-strict-declared-bad", "<eAnyAttrStrict gAttr=\"x\"/>", false),
            new Inst("any-attr-strict-undeclared", "<eAnyAttrStrict zz=\"1\"/>", false),
            new Inst("strict-declared", "<eStrict><eDef>7</eDef><eFix>x</eFix></eStrict>", true),
            new Inst("strict-declared-invalid", "<eStrict><eDef>x</eDef></eStrict>", false),
            new Inst("strict-undeclared", "<eStrict><zz/></eStrict>", false),
            new Inst("strict-xsi-type-undeclared", "<eStrict><zz" + Xsi + " xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xsi:type=\"xs:int\">1</zz></eStrict>", true),
            new Inst("lax-undeclared", "<eLax><zz><yy/></zz></eLax>", true),
            new Inst("lax-undeclared-with-declared-inside", "<eLax><zz><eDef>x</eDef></zz></eLax>", false),
            new Inst("lax-declared-invalid", "<eLax><eDef>x</eDef></eLax>", false),
            new Inst("skip-declared-invalid", "<eSkip><eDef>x</eDef></eSkip>", true),
            new Inst("other-no-namespace", "<eOther><zz/></eOther>", false),
            new Inst("other-namespaced", "<eOther><p:zz xmlns:p=\"urn:p\"/></eOther>", true),
            new Inst("list-local", "<eList><zz/></eList>", true),
            new Inst("list-listed", "<eList><p:zz xmlns:p=\"urn:a\"/></eList>", true),
            new Inst("list-unlisted", "<eList><p:zz xmlns:p=\"urn:b\"/></eList>", false),
            new Inst("ids-ok", "<eIDs><item id=\"a\"/><item id=\"b\" ref=\"a\" refs=\"a b\"/></eIDs>", true),
            new Inst("ids-duplicate", "<eIDs><item id=\"a\"/><item id=\"a\"/></eIDs>", false),
            new Inst("ids-dangling-ref", "<eIDs><item id=\"a\" ref=\"b\"/></eIDs>", false),
            new Inst("ids-dangling-refs", "<eIDs><item id=\"a\" refs=\"a c\"/></eIDs>", false),
            new Inst("ids-forward-ref", "<eIDs><item ref=\"z\"/><item id=\"z\"/></eIDs>", true),
            new Inst("ids-bad-lexical", "<eIDs><item id=\"1a\"/></eIDs>", false),
            new Inst("ids-element-content", "<eIDs><item ref=\"k\"/><cid>k</cid></eIDs>", true),
            new Inst("ids-element-content-dup", "<eIDs><item id=\"k\"/><cid>k</cid></eIDs>", false),
            new Inst("subst-head", "<eHold><h><a>x</a></h></eHold>", true),
            new Inst("subst-member", "<eHold><m><a>x</a><b>1</b></m></eHold>", true),
            new Inst("subst-transitive-member", "<eHold><mm><a>x</a><b>1</b></mm></eHold>", true),
            new Inst("subst-member-invalid-content", "<eHold><m><a>x</a></m></eHold>", false),
            new Inst("subst-blocked-substitution", "<eHold><mb><a>x</a></mb></eHold>", false),
            new Inst("subst-blocked-extension", "<eHold><mx><a>x</a><b>1</b></mx></eHold>", false),
            new Inst("subst-abstract-head", "<eHold><ha><a>x</a></ha></eHold>", false),
            new Inst("subst-abstract-head-member", "<eHold><ma><a>x</a></ma></eHold>", true),
            new Inst("subst-order", "<eHold><hb><a>x</a></hb><m><a>x</a><b>1</b></m></eHold>", false),
            new Inst("choice-min", "<eChoice><p/></eChoice>", false),
            new Inst("choice-ok", "<eChoice><p/><q/><p/></eChoice>", true),
            new Inst("choice-max", "<eChoice><p/><q/><p/><q/></eChoice>", false),
            new Inst("all-any-order", "<eAll><q/><p/></eAll>", true),
            new Inst("all-optional-absent", "<eAll><p/></eAll>", true),
            new Inst("all-missing-required", "<eAll><q/></eAll>", false),
            new Inst("all-repeated", "<eAll><p/><p/></eAll>", false),
            new Inst("all-unknown", "<eAll><p/><z/></eAll>", false)
    };

    public readonly TemporaryFolder tempFolder = new TemporaryFolder();

    [TestMethod]

    public void TestInstanceValidation()
    {
        Tally tally = new Tally();
        foreach (var version in new XsdVersion[] { XsdVersion.V10, XsdVersion.V11 })
        {
            Compiled compiled = XsdTestSupport.Compile(Prelude, null, version);
            if (compiled.Verdict == Verdict.Unsupported)
            {
                tally.undecided += Cases.Length;
                continue;
            }
            Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
            foreach (Inst @case in Cases)
            {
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
        }
        tally.Finish("instance validation");
        Assert.IsTrue(tally.wrong.Count == 0, JavaExtensions.JavaString(tally.wrong));
    }

    private static string FirstErrorCode(XsdSchema? schema, string instance)
    {
        XsdValidationResult result = schema!.ValidateText(instance);
        return result.Valid ? "" : result.Errors[0].Code;
    }

    /// <summary>
    /// Only xsi:type, xsi:nil, xsi:schemaLocation and xsi:noNamespaceSchemaLocation need neither an attribute use nor a
    /// wildcard (cvc-complex-type.3.2, cvc-type.3.1.1); an undeclared xml:* attribute or another xsi attribute is
    /// invalid under 1.0 and 1.1.
    /// </summary>
    [TestMethod]
    public void TestXmlAndXsiAttributes()
    {
        string schemaText = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="plain" nillable="true"><xs:complexType><xs:sequence/></xs:complexType></xs:element>
            <xs:element name="withRef"><xs:complexType><xs:sequence/><xs:attribute ref="xml:lang"/></xs:complexType></xs:element>
            <xs:element name="withOther"><xs:complexType><xs:sequence/><xs:anyAttribute namespace="##other" processContents="lax"/></xs:complexType></xs:element>
            <xs:element name="simple" type="xs:int" nillable="true"/>
            </xs:schema>
            """;
        string xsi = " xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance'";
        foreach (var version in new XsdVersion[] { XsdVersion.V10, XsdVersion.V11 })
        {
            Compiled compiled = XsdTestSupport.Compile(schemaText, null, version);
            Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
            XsdSchema? schema = compiled.Schema;
            string ver = version.ID + ": ";
            // Complex type without wildcard
            Assert.AreEqual("", FirstErrorCode(schema!, "<plain/>"), ver);
            foreach (var attr in new string[] { "xml:lang='en'", "xml:space='preserve'", "xml:base='a/'", "xml:id='i'" })
                Assert.AreEqual("cvc-complex-type.3.2.2", FirstErrorCode(schema!, "<plain " + attr + "/>"), ver + attr);
            Assert.AreEqual("cvc-complex-type.3.2.2", FirstErrorCode(schema!, "<plain" + xsi + " xsi:foo='x'/>"), ver);
            Assert.AreEqual("", FirstErrorCode(schema!, "<plain" + xsi + " xsi:nil='false'/>"), ver);
            Assert.AreEqual("", FirstErrorCode(schema, "<plain" + xsi + " xsi:noNamespaceSchemaLocation='x.xsd'/>"), ver);
            Assert.AreEqual("", FirstErrorCode(schema, "<plain" + xsi + " xsi:schemaLocation='urn:x x.xsd'/>"), ver);
            // An attribute use or an ##other wildcard admits xml:lang
            Assert.AreEqual("", FirstErrorCode(schema, "<withRef xml:lang='en'/>"), ver);
            Assert.AreEqual("cvc-complex-type.3.2.2", FirstErrorCode(schema, "<withRef xml:space='preserve'/>"), ver);
            Assert.AreEqual("", FirstErrorCode(schema, "<withOther xml:lang='en' xml:space='preserve'/>"), ver);
            // Simple type
            Assert.AreEqual("", FirstErrorCode(schema, "<simple>1</simple>"), ver);
            Assert.AreEqual("cvc-type.3.1.1", FirstErrorCode(schema, "<simple xml:lang='en'>1</simple>"), ver);
            Assert.AreEqual("cvc-type.3.1.1", FirstErrorCode(schema, "<simple" + xsi + " xsi:foo='x'>1</simple>"), ver);
            Assert.AreEqual("", FirstErrorCode(schema, "<simple" + xsi + " xsi:nil='true'/>"), ver);
            Assert.AreEqual("cvc-type.3.1.1", FirstErrorCode(schema, "<simple" + xsi + " xsi:nil='true' xml:lang='en'/>"), ver);
            Assert.AreEqual("", FirstErrorCode(schema, "<simple" + xsi + " xsi:type='xs:int' xmlns:xs='http://www.w3.org/2001/XMLSchema'>1</simple>"), ver);
        }
    }

    /// <summary>
    /// Element-only content admits only XML white space (space, tab, CR, LF) as character children
    /// (cvc-complex-type.2.3); other Unicode white space is character data. Empty content (cvc-complex-type.2.1) and a
    /// nilled element (cvc-elt.3.2.1) admit no character children at all, XML white space included, in both versions.
    /// </summary>
    [TestMethod]
    public void TestOnlyXmlWhiteSpaceIsWhiteSpace()
    {
        string xsi = " xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance'";
        string[] nonXmlSpaces = { "&#xA0;", "&#x3000;", "&#x2028;", "&#x85;", "&#x2003;" };
        foreach (var version in new XsdVersion[] { XsdVersion.V10, XsdVersion.V11 })
        {
            Compiled compiled = XsdTestSupport.Compile(Prelude, null, version);
            Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
            XsdSchema? schema = compiled.Schema;
            string ver = version.ID + ": ";
            // XML white space stays white space
            Assert.AreEqual("", FirstErrorCode(schema!, "<eBase> &#x9;&#xA;&#xD;<a>x</a> </eBase>"), ver);
            Assert.AreEqual("", FirstErrorCode(schema!, "<eNilCT" + xsi + " xsi:nil='true'/>"), ver);
            Assert.AreEqual("cvc-complex-type.2.1", FirstErrorCode(schema!, "<eEmpty> &#x9;&#xA;&#xD;</eEmpty>"), ver);
            Assert.AreEqual("cvc-elt.3.2.1", FirstErrorCode(schema, "<eNilCT" + xsi + " xsi:nil='true'> &#x9;</eNilCT>"), ver);
            foreach (var space in nonXmlSpaces)
            {
                // Unicode white space that is no XML white space is character data
                Assert.AreEqual("cvc-complex-type.2.3", FirstErrorCode(schema, "<eBase>" + space + "<a>x</a></eBase>"), ver + space);
                Assert.AreEqual("cvc-complex-type.2.1", FirstErrorCode(schema, "<eEmpty>" + space + "</eEmpty>"), ver + space);
                Assert.AreEqual("cvc-elt.3.2.1", FirstErrorCode(schema, "<eNilCT" + xsi + " xsi:nil='true'>" + space + "</eNilCT>"), ver + space);
            }
        }
    }

    /// <summary>A not-well-formed instance and one without a document element are invalid, never "no verdict".</summary>
    [TestMethod]
    public void TestInstanceNotWellFormed()
    {
        Compiled compiled = XsdTestSupport.Compile(Prelude, null, XsdVersion.V10);
        if (compiled.Verdict == Verdict.Unsupported)
            return;
        foreach (var instance in new string[] { "<eBase><a>x</eBase>", "", "<!-- only a comment -->" })
        {
            XsdValidationResult result = compiled.Schema!.ValidateText(instance);
            Assert.IsFalse(result.Valid, instance);
            Assert.IsFalse(result.Errors.Count == 0, instance);
        }
    }

    [TestMethod]

    public void TestErrorLocation()
    {
        Compiled compiled = XsdTestSupport.Compile(Prelude, null, XsdVersion.V10);
        if (compiled.Verdict == Verdict.Unsupported)
            return;
        XsdValidationResult result;
        try
        {
            result = compiled.Schema!.ValidateText("<eHold>\n  <h><a>x</a></h>\n  <hb><b/></hb>\n</eHold>");
        }
        catch (XsdUnsupportedException)
        {
            return;
        }
        Assert.IsFalse(result.Valid);
        XsdError error = result.Errors[0];
        Assert.AreEqual(3, error.Line);
        Assert.AreEqual("/eHold[1]/hb[1]", error.Path);
    }

    /// <summary>
    /// Deeply nested instance elements never overflow the stack. The caller's
    /// thread has a small stack here, so everything above the inline bound runs on
    /// the validator's own big-stack thread.
    /// </summary>
    [TestMethod]
    public void TestDeepNesting()
    {
        string schema = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="n"><xs:complexType><xs:sequence>
            <xs:element ref="n" minOccurs="0"/>
            </xs:sequence></xs:complexType></xs:element>
            </xs:schema>
            """;
        Compiled compiled = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
        if (compiled.Verdict == Verdict.Unsupported)
            return;
        List<Exception> failures = new();
        var thread = new Thread(() =>
        {
            try
            {
                foreach (var depth in new int[] { 50, XsdValidationRun.MaxDepth, XsdValidationRun.MaxDepth + 1, 4000, 9000 })
                {
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < depth; i++)
                        sb.Append("<n>");
                    for (int i = 0; i < depth; i++)
                        sb.Append("</n>");
                    Assert.AreEqual(Verdict.Valid, XsdTestSupport.Validate(compiled.Schema!, sb.ToString()), "depth " + depth);
                    // The innermost element is wrong
                    string wrong = sb.ToString().Replace("</n></n>", "<x/></n></n>");
                    Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Validate(compiled.Schema!, wrong), "depth " + depth);
                }
            }
            catch (Exception ex)
            {
                failures.Add(ex);
            }
        }, 512 * 1024) { Name = "deep-nesting" };
        thread.Start();
        thread.Join();
        Assert.IsTrue(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// The element depth of a tree, the root counting as one: text, comments and
    /// processing instructions do not count, the deepest branch may come anywhere,
    /// and the walk stops above the largest depth that is validated.
    /// </summary>
    [TestMethod]
    public void TestElementDepth()
    {
        Assert.AreEqual(1, XsdInstanceValidator.ElementDepth(XsdNodes.RootElement(TestXml.Parse(false, "<a/>"))!));
        Assert.AreEqual(1, XsdInstanceValidator.ElementDepth(XsdNodes.RootElement(TestXml.Parse(false, "<a>t<!--c--><?p d?></a>"))!));
        Assert.AreEqual(4, XsdInstanceValidator.ElementDepth(XsdNodes.RootElement(TestXml.Parse(false, "<a>t<b/>u<c><d>v</d></c>" +
            "<e><f><g/></f></e><h/></a>"))!));
        Assert.AreEqual(3, XsdInstanceValidator.ElementDepth(XsdNodes.RootElement(TestXml.Parse(false, "<a><b><c/></b><b><c/></b></a>"))!));
        // Deeper than the initial stack of the walk
        StringBuilder sb = new StringBuilder("<r><x/>");
        for (int i = 0; i < 300; i++)
            sb.Append("<n>t<m/>");
        for (int i = 0; i < 300; i++)
            sb.Append("</n>");
        sb.Append("<x/></r>");
        Assert.AreEqual(302, XsdInstanceValidator.ElementDepth(XsdNodes.RootElement(TestXml.Parse(false, sb.ToString()))!));
        // A built tree deeper than the parser admits: the walk stops just above
        // the bound
        IXdmNode root = IXdmNode.CreateElement(new XdmQName("n"));
        IXdmNode cur = root;
        for (int i = 0; i < XsdValidationRun.MaxDepthBigStack + 100; i++)
        {
            IXdmNode child = IXdmNode.CreateElement(new XdmQName("n"));
            cur.AppendChild(child);
            cur = child;
        }
        Assert.AreEqual(XsdValidationRun.MaxDepthBigStack + 1, XsdInstanceValidator.ElementDepth(root));
    }

    /// <summary>
    /// The depth for the choice of the stack: the recorded document depth for
    /// the document element, a bound from it for a subtree root as long as it
    /// decides the same as the walk, and the walk for a changed or built tree.
    /// </summary>
    [TestMethod]
    public void TestElementDepthForStack()
    {
        string doc = "<a>t<b/>u<c><d>v</d></c><e><f><g/></f></e><h/></a>";
        IXdmNode? a = XsdNodes.RootElement(TestXml.Parse(false, doc));
        Assert.AreEqual(4, XsdInstanceValidator.ElementDepthForStack(a!));
        // c: 2 levels, the bound from the document is 3
        IXdmNode c = a!.GetChildAtIndex(3);
        Assert.AreEqual("c", c.Name!.LocalName);
        Assert.AreEqual(3, XsdInstanceValidator.ElementDepthForStack(c));
        Assert.AreEqual(2, XsdInstanceValidator.ElementDepth(c));
        // A change drops the recorded depth: the walk counts the new level
        IXdmNode x = IXdmNode.CreateElement(new XdmQName("x"));
        x.AppendChild(IXdmNode.CreateElement(new XdmQName("y")));
        c.GetChildAtIndex(0).AppendChild(x);
        Assert.AreEqual(5, XsdInstanceValidator.ElementDepthForStack(a));
        Assert.AreEqual(4, XsdInstanceValidator.ElementDepthForStack(c));

        // Deeper than MAX_DEPTH: exact for the document element, the walk below it
        StringBuilder sb = new StringBuilder("<r>");
        for (int i = 0; i < XsdValidationRun.MaxDepth + 10; i++)
            sb.Append("<n>");
        for (int i = 0; i < XsdValidationRun.MaxDepth + 10; i++)
            sb.Append("</n>");
        sb.Append("<x/></r>");
        IXdmNode? r = XsdNodes.RootElement(TestXml.Parse(false, sb.ToString()));
        Assert.AreEqual(XsdValidationRun.MaxDepth + 11, XsdInstanceValidator.ElementDepthForStack(r!));
        Assert.AreEqual(1, XsdInstanceValidator.ElementDepthForStack(r!.GetChildAtIndex(1)));
        Assert.AreEqual(XsdValidationRun.MaxDepth + 10, XsdInstanceValidator.ElementDepthForStack(r.GetChildAtIndex(0)));

        // A tree without document node
        IXdmNode root = IXdmNode.CreateElement(new XdmQName("n"));
        root.AppendChild(IXdmNode.CreateElement(new XdmQName("n")));
        Assert.AreEqual(2, XsdInstanceValidator.ElementDepthForStack(root));
    }

    [TestMethod]

    public void TestSchemaLocationHint()
    {
        string dir = this.tempFolder.NewFolder();
        File.WriteAllText(dir.Resolve("hint.xsd"), "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"h\" type=\"xs:int\"/></xs:schema>");
        File.WriteAllText(dir.Resolve("ok.xml"), "<h xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:noNamespaceSchemaLocation=\"hint.xsd\">5</h>");
        File.WriteAllText(dir.Resolve("bad.xml"), "<h xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:noNamespaceSchemaLocation=\"hint.xsd\">x</h>");
        File.WriteAllText(dir.Resolve("broken.xml"), "<h xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:noNamespaceSchemaLocation=\"missing.xsd\">5</h>");
        List<XsdSchemaSource> none = new();
        XsdSchema schema;
        try
        {
            schema = XsdSchema.Compile(none, XsdVersion.V10, null);
        }
        catch (XsdUnsupportedException)
        {
            return;
        }
        // The empty schema set is governed by the hints of the instance, found
        // next to the instance, if they are followed
        XsdValidationOptions hints = new XsdValidationOptions().SetFollowSchemaLocationHints(true);
        try
        {
            Assert.IsTrue(schema.Validate(dir.Resolve("ok.xml"), hints).Valid);
            Assert.IsFalse(schema.Validate(dir.Resolve("bad.xml"), hints).Valid);
            // A hint that cannot be read is ignored: the element is then undeclared
            Assert.IsFalse(schema.Validate(dir.Resolve("broken.xml"), hints).Valid);
            // By default no hint is followed: the element is undeclared
            Assert.IsFalse(schema.Validate(dir.Resolve("ok.xml")).Valid);
        }
        catch (XsdUnsupportedException)
        {
            // simple types of a later phase
        }
    }

    /// <summary>
    /// Hints that name only documents of the compiled set cause no second
    /// compile: a document the compile read is not read again, so a change of the
    /// file since then has no effect (go-xslt e37835e). A hint that names a
    /// further document still adds its components.
    /// </summary>
    [TestMethod]
    public void TestSchemaLocationHintOfCompiledSet()
    {
        string dir = this.tempFolder.NewFolder();
        string main = dir.Resolve("main.xsd");
        File.WriteAllText(main, "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:include schemaLocation=\"sub.xsd\"/>" +
            "<xs:element name=\"r\"><xs:complexType><xs:sequence><xs:any processContents=\"strict\"/></xs:sequence></xs:complexType></xs:element></xs:schema>");
        File.WriteAllText(dir.Resolve("sub.xsd"), "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"a\" type=\"xs:int\"/></xs:schema>");
        File.WriteAllText(dir.Resolve("more.xsd"), "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"c\" type=\"xs:int\"/></xs:schema>");
        // A string is an Iterable of its names: add it, do not pass it to the constructor
        List<string> files = new();
        files.Add(main);
        XsdSchema schema = XsdSchema.CompileFiles(files, XsdVersion.V10, null);
        // sub.xsd now declares b too, which the compiled set does not
        File.WriteAllText(dir.Resolve("sub.xsd"), "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"a\" type=\"xs:int\"/>" +
            "<xs:element name=\"b\" type=\"xs:int\"/></xs:schema>");
        XsdValidationOptions hints = new XsdValidationOptions().SetFollowSchemaLocationHints(true);
        string xsi = "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"";
        Assert.IsTrue(schema.ValidateText("<r " + xsi + " xsi:noNamespaceSchemaLocation=\"sub.xsd\"><a>1</a></r>", hints).Valid);
        Assert.IsFalse(schema.ValidateText("<r " + xsi + " xsi:noNamespaceSchemaLocation=\"sub.xsd\"><b>1</b></r>", hints).Valid);
        Assert.IsTrue(schema.ValidateText("<r " + xsi + " xsi:noNamespaceSchemaLocation=\"main.xsd\"><a>1</a></r>", hints).Valid);
        // A further document adds its components
        Assert.IsTrue(schema.ValidateText("<r " + xsi + " xsi:noNamespaceSchemaLocation=\"more.xsd\"><c>1</c></r>", hints).Valid);
    }

    /// <summary>XSD 1.0 section 4.3.2: a hint after an element or attribute of its namespace is an error.</summary>
    [TestMethod]
    public void TestLateSchemaLocationHint()
    {
        string schema = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="r"><xs:complexType><xs:sequence><xs:any processContents="skip"/></xs:sequence></xs:complexType></xs:element>
            </xs:schema>
            """;
        string instance = "<r xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"><c xsi:noNamespaceSchemaLocation=\"x.xsd\"/></r>";
        Compiled a10 = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
        if (a10.Verdict != Verdict.Unsupported)
        {
            XsdValidationResult result = a10.Schema!.ValidateText(instance);
            Assert.IsFalse(result.Valid);
            Assert.IsTrue(result.Errors[0].Message.Contains("4.3.2"), result.Errors[0].Message);
            Assert.AreEqual("/r[1]/c[1]", result.Errors[0].Path);
        }
        Compiled a11 = XsdTestSupport.Compile(schema, null, XsdVersion.V11);
        if (a11.Verdict != Verdict.Unsupported)
        {
            Verdict verdict = XsdTestSupport.Validate(a11.Schema!, instance);
            Assert.IsTrue(verdict != Verdict.Invalid);
        }
    }

    /// <summary>
    /// A hint on the validation root is never late, also when the parser recorded that no xsi
    /// attribute is below the document element (the walk is skipped then); a tree built without the
    /// parser is still walked.
    /// </summary>
    [TestMethod]
    public void TestSchemaLocationHintOnRootOnly()
    {
        string schema = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="r"><xs:complexType><xs:sequence><xs:any processContents="skip"/></xs:sequence></xs:complexType></xs:element>
            </xs:schema>
            """;
        Compiled a10 = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
        if (a10.Verdict == Verdict.Unsupported)
            return;
        string rootHint = "<r xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:noNamespaceSchemaLocation=\"x.xsd\"><c a=\"1\"/></r>";
        Assert.IsTrue(a10.Schema!.ValidateText(rootHint).Valid);
        IXdmNode parsed = TestXml.Parse(false, rootHint);
        Assert.IsNull(XsdInstanceValidator.CheckLateHints(a10.Schema, parsed.GetChildAtIndex(0)));

        // The same late hint as above, in a tree that was changed after parsing (nothing recorded)
        IXdmNode changed = TestXml.Parse(false, "<r xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"><c/></r>");
        IXdmNode c = changed.GetChildAtIndex(0).GetChildAtIndex(0);
        c.AddAttribute(IXdmNode.CreateAttribute(new XdmQName(XsdConstants.NsXsi, "noNamespaceSchemaLocation", "xsi"), "x.xsd"));
        changed.AssignDocumentOrder();
        Assert.IsNotNull(XsdInstanceValidator.CheckLateHints(a10.Schema, changed.GetChildAtIndex(0)));
    }

    private static string ParticleSchema(string model, string namespaceAttrs)
    {
        return "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"" +
            namespaceAttrs +
            "><xs:element name=\"r\"><xs:complexType>" +
            model +
            "</xs:complexType></xs:element></xs:schema>";
    }

    private static string Seq(params string[] parts)
    {
        return "<xs:sequence>" + string.Join("", parts) + "</xs:sequence>";
    }

    private static RuleCase ParticleCase(string name, int ver, string model, string body, bool valid)
    {
        return new RuleCase(name, ver, ParticleSchema(model, ""), "<r xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" + body + "</r>", valid ? "" : XsdTestSupport.AnyRule);
    }

    /// <summary>
    /// A content model may declare one name in several particles: a child is
    /// validated against the declaration of the particle it matched (1.0 section
    /// 3.9.4 clause 2.3, 1.1 section 3.8.6.4), not against the last one of its
    /// name (go-xslt <code>TestChildGovernedByItsParticle</code>).
    /// </summary>
    [TestMethod]
    public void TestChildGovernedByItsParticle()
    {
        string el = "<xs:element name=\"a\" type=\"xs:string\"";
        string nilA = "<a xsi:nil=\"true\"/>";
        string b = "<xs:element name=\"b\" minOccurs=\"0\"/>";
        string c = "<xs:element name=\"c\"/>";
        string big = " minOccurs=\"0\" maxOccurs=\"200\"/>";
        string nilFirst = Seq(el + " nillable=\"true\"/>", b, c, el + "/>");
        string nilLast = Seq(el + "/>", c, el + " nillable=\"true\"/>");
        string choice = "<xs:choice>" +
            Seq("<xs:element name=\"L\" type=\"xs:string\"/>", el + " nillable=\"true\"/>") +
            Seq("<xs:element name=\"R\" type=\"xs:string\"/>", el + "/>") +
            "</xs:choice>";
        string @fixed = Seq(el + " fixed=\"1\"/>", c, el + " fixed=\"2\"/>");
        string fixedFree = Seq(el + " fixed=\"1\"/>", c, el + "/>");
        // Counters a greedy run splits wrongly, so that the automaton decides
        string group = Seq("<xs:sequence minOccurs=\"2\" maxOccurs=\"3\"><xs:element name=\"e\" maxOccurs=\"2\"/></xs:sequence>", el + " nillable=\"true\"/>", c, el + "/>");
        string large = Seq("<xs:sequence minOccurs=\"2\" maxOccurs=\"300\"><xs:element name=\"e\" maxOccurs=\"2\"/></xs:sequence>", el + " nillable=\"true\"" + big, c, el + "/>");
        XsdTestSupport.AssertRuleCases("child governed by its particle", ParticleCase("nillable-first", XsdTestSupport.VerBoth, nilFirst, nilA + "<c/><a/>", true), ParticleCase("nil-on-last", XsdTestSupport.VerBoth, nilFirst, "<a/><c/>" + nilA, false), ParticleCase("nillable-last", XsdTestSupport.VerBoth, nilLast, "<a/><c/>" + nilA, true), ParticleCase("nil-on-first", XsdTestSupport.VerBoth, nilLast, nilA + "<c/><a/>", false), ParticleCase("choice", XsdTestSupport.VerBoth, choice, "<L/>" + nilA, true), ParticleCase("choice-other", XsdTestSupport.VerBoth, choice, "<R/>" + nilA, false), ParticleCase("fixed-first", XsdTestSupport.VerBoth, @fixed, "<a>1</a><c/><a>2</a>", true), ParticleCase("fixed-swapped", XsdTestSupport.VerBoth, @fixed, "<a>2</a><c/><a>1</a>", false), ParticleCase("fixed-then-free", XsdTestSupport.VerBoth, fixedFree, "<a>1</a><c/><a>x</a>", true), ParticleCase("fixed-then-free-bad", XsdTestSupport.VerBoth, fixedFree, "<a>x</a><c/><a>x</a>", false), ParticleCase("automaton", XsdTestSupport.VerBoth, group, "<e/><e/>" + nilA + "<c/><a/>", true), ParticleCase("automaton-bad", XsdTestSupport.VerBoth, group, "<e/><e/><a/><c/>" + nilA, false), ParticleCase("large-bounds", XsdTestSupport.VerBoth, large, "<e/><e/>" + nilA + nilA + "<c/><a/>", true), ParticleCase("prohibited", XsdTestSupport.VerBoth, Seq(el + " nillable=\"true\"/>", c, el + " minOccurs=\"0\" maxOccurs=\"0\"/>"), nilA + "<c/>", true), ParticleCase("prohibited-all", XsdTestSupport.VerBoth, "<xs:all>" + el + " nillable=\"true\"/>" + el + " maxOccurs=\"0\" minOccurs=\"0\"/></xs:all>", nilA, true), ParticleCase("same", XsdTestSupport.VerBoth, Seq(el + " nillable=\"true\"/>", c, el + " nillable=\"true\"/>"), nilA + "<c/>" + nilA, true));
    }

    /// <summary>
    /// Under 1.1 an element particle may compete with a wildcard and open content
    /// may stand between the children; both leave the match to the automaton
    /// (go-xslt <code>TestChildGovernedByItsParticle11</code>).
    /// </summary>
    [TestMethod]
    public void TestChildGovernedByItsParticle11()
    {
        string nilA = "<a xsi:nil=\"true\"/>";
        string a = "<xs:element name=\"a\" type=\"xs:string\"/>";
        string an = "<xs:element name=\"a\" type=\"xs:string\" nillable=\"true\"/>";
        string c = "<xs:element name=\"c\"/>";
        string open = "<xs:openContent mode=\"interleave\"><xs:any namespace=\"##any\" processContents=\"lax\"/></xs:openContent>";
        string wild = "<xs:any minOccurs=\"0\" processContents=\"lax\"/>";
        XsdTestSupport.AssertRuleCases("child governed by its particle (1.1)", ParticleCase("wildcard", XsdTestSupport.Ver11, Seq(an, wild, c, a), nilA + "<c/><a/>", true), ParticleCase("wildcard-bad", XsdTestSupport.Ver11, Seq(an, wild, c, a), "<a/><c/>" + nilA, false), ParticleCase("open", XsdTestSupport.Ver11, open + Seq(an, c, a), "<x/>" + nilA + "<x/><c/><a/>", true), ParticleCase("open-bad", XsdTestSupport.Ver11, open + Seq(an, c, a), "<x/><a/><x/><c/>" + nilA, false));
    }

    /// <summary>
    /// A member of a substitution group is governed by its own declaration, also
    /// where a local element beside the head has the same name (go-xslt
    /// <code>TestSubstitutionMemberBesideLocalOfItsName</code>).
    /// </summary>
    [TestMethod]
    public void TestSubstitutionMemberBesideLocalOfItsName()
    {
        string schema = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="u" xmlns="u" elementFormDefault="qualified">
            <xs:element name="h" type="xs:string"/><xs:element name="m" type="xs:string" substitutionGroup="h" nillable="true"/>
            <xs:element name="r"><xs:complexType><xs:sequence><xs:element ref="h"/><xs:element name="c"/><xs:element name="m" type="xs:string"/></xs:sequence></xs:complexType></xs:element>
            </xs:schema>
            """;
        string open = "<r xmlns=\"u\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">";
        XsdTestSupport.AssertRuleCases("substitution member beside a local of its name", new RuleCase("member", XsdTestSupport.VerBoth, schema, open + "<m xsi:nil=\"true\"/><c/><m/></r>", ""), new RuleCase("local-not-nillable", XsdTestSupport.VerBoth, schema, open + "<m/><c/><m xsi:nil=\"true\"/></r>", XsdTestSupport.AnyRule));
    }

    private static readonly string NilledElementSchema = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
        <xs:complexType name="Abs" abstract="true"><xs:sequence><xs:element name="c"/></xs:sequence></xs:complexType>
        <xs:complexType name="Conc"><xs:complexContent><xs:extension base="Abs"/></xs:complexContent></xs:complexType>
        <xs:element name="abs" type="Abs" nillable="true"/>

        <xs:complexType name="K"><xs:simpleContent><xs:extension base="xs:int">
        <xs:attribute name="k" type="xs:int"/><xs:attribute name="r" type="xs:int"/>
        </xs:extension></xs:simpleContent></xs:complexType>
        <xs:element name="key" type="K" nillable="true">
        <xs:key name="k1"><xs:selector xpath="."/><xs:field xpath="@k"/></xs:key></xs:element>
        <xs:element name="unique" type="K" nillable="true">
        <xs:unique name="u1"><xs:selector xpath="."/><xs:field xpath="@k"/></xs:unique></xs:element>
        <xs:element name="ref" type="K" nillable="true">
        <xs:key name="k2"><xs:selector xpath="."/><xs:field xpath="@k"/></xs:key>
        <xs:keyref name="r2" refer="k2"><xs:selector xpath="."/><xs:field xpath="@r"/></xs:keyref></xs:element>
        <xs:element name="selfkey" type="K" nillable="true">
        <xs:key name="k3"><xs:selector xpath="."/><xs:field xpath="."/></xs:key></xs:element>
        <xs:element name="selfref" type="K" nillable="true">
        <xs:key name="k4"><xs:selector xpath="."/><xs:field xpath="@k"/></xs:key>
        <xs:keyref name="r4" refer="k4"><xs:selector xpath="."/><xs:field xpath="."/></xs:keyref></xs:element>

        <xs:element name="list"><xs:complexType><xs:sequence>
        <xs:element name="s" type="xs:string" nillable="true" maxOccurs="unbounded"/></xs:sequence></xs:complexType>
        <xs:unique name="u5"><xs:selector xpath="s"/><xs:field xpath="."/></xs:unique></xs:element>
        </xs:schema>
        """;

    /// <summary>
    /// What else survives xsi:nil="true", in 1.0 and 1.1 alike: cvc-type clause 2
    /// (the type must not be abstract) and cvc-elt clause 6 (the element's own
    /// identity constraints). A nilled field has no value: a key fails and a
    /// unique leaves the node out; so does a keyref in 1.1, while in 1.0 the node
    /// stays in the qualified node set and no key equals it (go-xslt
    /// <code>TestNilledElementTypeAndIdentity</code>).
    /// </summary>
    [TestMethod]
    public void TestNilledElementTypeAndIdentity()
    {
        string xsi = " xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"";
        string nilled = xsi + " xsi:nil=\"true\"";
        XsdTestSupport.AssertValidityBothPaths("nilled element type and identity", NilledElementSchema, XsdTestSupport.VerBoth, new DocCheck("<abs" + nilled + "/>", false), new DocCheck("<abs" + nilled + " xsi:type=\"Conc\"/>", true), new DocCheck("<key" + nilled + "/>", false), new DocCheck("<key" + nilled + " k=\"1\"/>", true), new DocCheck("<unique" + nilled + "/>", true), new DocCheck("<ref" + nilled + " k=\"1\" r=\"01\"/>", true), new DocCheck("<ref" + nilled + " k=\"1\" r=\"2\"/>", false), new DocCheck("<ref" + nilled + " k=\"1\"/>", true), new DocCheck("<selfkey" + nilled + "/>", false), new DocCheck("<selfref k=\"1\">2</selfref>", false), new DocCheck("<list" + xsi + "><s xsi:nil=\"true\"/><s xsi:nil=\"1\"/></list>", true), new DocCheck("<list" + xsi + "><s xsi:nil=\"true\"/><s/></list>", true), new DocCheck("<list" + xsi + "><s xsi:nil=\"false\"/><s/></list>", false));
        // A nilled keyref field: no value in 1.1 (not checked), a value no key
        // equals in 1.0 (see XsdIdentityValidator)
        string selfRef = "<selfref" + nilled + " k=\"1\"/>";
        XsdTestSupport.AssertValidityBothPaths("nilled keyref field 1.1", NilledElementSchema, XsdTestSupport.Ver11, new DocCheck(selfRef, true));
        XsdTestSupport.AssertValidityBothPaths("nilled keyref field 1.0", NilledElementSchema, XsdTestSupport.Ver10, new DocCheck(selfRef, false));
    }

    /// <summary>The schema body of go-xslt's instance rules: the root element r with the content model.</summary>
    private static string InstanceRulesModel(string model)
    {
        return "<xs:element name=\"r\"><xs:complexType>" + model + "</xs:complexType></xs:element>";
    }

    /// <summary>The schema body of go-xslt's enumeration rules: r of type E, which restricts the base by the values.</summary>
    private static string InstanceRulesEnum(string @base, string values)
    {
        return "<xs:element name=\"r\" type=\"E\"/><xs:simpleType name=\"U\"><xs:union memberTypes=\"xs:int xs:hexBinary xs:string\"/></xs:simpleType>" +
            "<xs:simpleType name=\"E\"><xs:restriction base=\"" +
            @base +
                      "\">" +
                          values +
                          "</xs:restriction></xs:simpleType>";
    }

    /// <summary>An attribute group with one attribute and a reference to another group.</summary>
    private static string InstanceRulesGroup(string name, string attr, string @ref)
    {
        return "<xs:attributeGroup name=\"" +
            name +
            "\"><xs:attribute name=\"" +
            attr +
            "\"/><xs:attributeGroup ref=\"" +
            @ref +
                      "\"/></xs:attributeGroup>";
    }

    /// <summary>A complex type that extends another one without adding anything.</summary>
    private static string InstanceRulesExtends(string name, string @base)
    {
        return "<xs:complexType name=\"" +
            name +
            "\"><xs:complexContent><xs:extension base=\"" +
            @base +
                      "\"/></xs:complexContent></xs:complexType>";
    }

    /// <summary>
    /// Rules for instances that no case of the W3C suite covers (go-xslt 0.5.2
    /// <code>TestInstanceRules</code>, by Tim Riep, Apache License 2.0): the
    /// validation-path, xsi:type on an element without a declaration and on a
    /// union, enumerations of QNames in unions and lists, and a choice with a
    /// branch of maxOccurs="0".
    /// </summary>
    [TestMethod]
    public void TestInstanceRules()
    {
        string head = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns=\"t\" targetNamespace=\"t\" xmlns:u=\"u\">";
        string xsi = "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"";
        string anyOpt = "<xs:any processContents=\"skip\" minOccurs=\"0\"/>";
        string elA = "<xs:element name=\"a\" type=\"xs:string\"/>";
        string elB = "<xs:element name=\"b\" type=\"xs:string\"/>";
        string union = "<xs:element name=\"r\" type=\"U\"/><xs:simpleType name=\"U\"><xs:union memberTypes=\"xs:negativeInteger\">" +
            "<xs:simpleType><xs:restriction base=\"xs:decimal\"><xs:minExclusive value=\"3\"/></xs:restriction></xs:simpleType>" +
            "</xs:union></xs:simpleType>";
        string bounded = "<xs:element name=\"r\"><xs:simpleType><xs:restriction base=\"xs:decimal\"><xs:minExclusive value=\"3\"/>" +
            "</xs:restriction></xs:simpleType></xs:element>";
        string qNames = "<xs:element name=\"r\" type=\"E\"/><xs:simpleType name=\"Q\"><xs:union><xs:simpleType>" +
            "<xs:union memberTypes=\"xs:QName xs:gYear\"/></xs:simpleType></xs:union></xs:simpleType>" +
            "<xs:simpleType name=\"E\"><xs:restriction base=\"Q\"><xs:enumeration value=\"u:a\"/></xs:restriction></xs:simpleType>";
        string qNameList = "<xs:element name=\"r\" type=\"E\"/><xs:simpleType name=\"Q\"><xs:list itemType=\"xs:QName\"/></xs:simpleType>" +
            "<xs:simpleType name=\"E\"><xs:restriction base=\"Q\"><xs:enumeration value=\"u:a u:b\"/></xs:restriction></xs:simpleType>";
        string lax = InstanceRulesModel("<xs:sequence><xs:any processContents=\"lax\"/></xs:sequence>");
        string strict = InstanceRulesModel("<xs:sequence><xs:any processContents=\"strict\"/></xs:sequence>");
        string choice = InstanceRulesModel("<xs:choice><xs:element name=\"b\" minOccurs=\"0\" maxOccurs=\"0\"/>" + elA + "</xs:choice>");
        string open = "<xs:sequence>" + elA + elB + "</xs:sequence>";
        string nillable = "<xs:element name=\"r\" type=\"xs:int\" nillable=\"true\"/>";
        string fixedQName = "<xs:element name=\"r\" fixed=\"u:a\"><xs:complexType><xs:simpleContent><xs:extension base=\"xs:QName\">" +
            "<xs:attribute name=\"a\" type=\"xs:QName\" fixed=\"u:a\"/></xs:extension></xs:simpleContent>" +
            "</xs:complexType></xs:element>";
        string circle = InstanceRulesGroup("ga", "p", "gb") +
            InstanceRulesGroup("gb", "q", "gc") +
            InstanceRulesGroup("gc", "w", "ga") +
            InstanceRulesModel("<xs:attributeGroup ref=\"gc\"/>");
        string selected = "<xs:complexType name=\"A\"><xs:attribute name=\"k\"/></xs:complexType>" +
            InstanceRulesExtends("B", "A") +
            InstanceRulesExtends("B2", "B") +
            InstanceRulesExtends("C", "A") +
            "<xs:element name=\"r\" type=\"A\"><xs:alternative test=\"@k\" type=\"B\"/></xs:element>";
        object[][] cases = [ [ "any-then-element",
            (XsdTestSupport.Ver11),
            InstanceRulesModel("<xs:sequence>" + anyOpt + elA + "</xs:sequence>"),
            "<t:r xmlns:t=\"t\"><b/><a/></t:r>",
            true ],
                                                                    [ "any-then-element-twice",
                                                                        (XsdTestSupport.Ver11),
                                                                        InstanceRulesModel("<xs:sequence>" + anyOpt + elA + "</xs:sequence>"),
                                                                        "<t:r xmlns:t=\"t\"><a/><a/></t:r>",
                                                                        false ],
                                                                    [ "all-any-element",
                                                                        (XsdTestSupport.Ver11),
                                                                        InstanceRulesModel("<xs:all>" + anyOpt + elA + "</xs:all>"),
                                                                        "<t:r xmlns:t=\"t\"><a/><a/></t:r>",
                                                                        true ],
                                                                    [ "open-interleave",
                                                                        (XsdTestSupport.Ver11),
                                                                        InstanceRulesModel("<xs:openContent><xs:any namespace=\"##local\" processContents=\"skip\"/></xs:openContent>" +
                                                                        open),
                                                                        "<t:r xmlns:t=\"t\"><x/><a/><a/><b/></t:r>",
                                                                        true ],
                                                                    [ "open-suffix-early",
                                                                        (XsdTestSupport.Ver11),
                                                                        InstanceRulesModel("<xs:openContent mode=\"suffix\"><xs:any namespace=\"##local\" processContents=\"skip\"/></xs:openContent>" +
                                                                        open),
                                                                        "<t:r xmlns:t=\"t\"><a/><x/><b/></t:r>",
                                                                        false ],
                                                                    [ "open-suffix",
                                                                        (XsdTestSupport.Ver11),
                                                                        InstanceRulesModel("<xs:openContent mode=\"suffix\"><xs:any namespace=\"##local\" processContents=\"skip\"/></xs:openContent>" +
                                                                        open),
                                                                        "<t:r xmlns:t=\"t\"><a/><b/><a/></t:r>",
                                                                        true ],
                                                                    [ "lax-xsi-type",
                                                                        (XsdTestSupport.VerBoth),
                                                                        lax,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + "><x xsi:type=\"xs:int\">1</x></t:r>",
                                                                        true ],
                                                                    [ "lax-xsi-type-bad",
                                                                        (XsdTestSupport.VerBoth),
                                                                        lax,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + "><x xsi:type=\"xs:int\">a</x></t:r>",
                                                                        false ],
                                                                    [ "strict-xsi-type",
                                                                        (XsdTestSupport.VerBoth),
                                                                        strict,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + "><x xsi:type=\"xs:int\">1</x></t:r>",
                                                                        true ],
                                                                    [ "strict-xsi-type-bad",
                                                                        (XsdTestSupport.VerBoth),
                                                                        strict,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + "><x xsi:type=\"xs:int\">a</x></t:r>",
                                                                        false ],
                                                                    [ "strict-nothing",
                                                                        (XsdTestSupport.VerBoth),
                                                                        strict,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + "><x>1</x></t:r>",
                                                                        false ],
                                                                    [ "union-member",
                                                                        (XsdTestSupport.VerBoth),
                                                                        union,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + " xsi:type=\"xs:negativeInteger\">-5</t:r>",
                                                                        true ],
                                                                    [ "union-not-member",
                                                                        (XsdTestSupport.VerBoth),
                                                                        union,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + " xsi:type=\"xs:int\">-5</t:r>",
                                                                        false ],
                                                                    [ "anonymous-base",
                                                                        (XsdTestSupport.VerBoth),
                                                                        bounded,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + " xsi:type=\"xs:decimal\">4</t:r>",
                                                                        false ],
                                                                    [ "enum-union-qname",
                                                                        (XsdTestSupport.VerBoth),
                                                                        qNames,
                                                                        "<t:r xmlns:t=\"t\" xmlns:p=\"u\">p:a</t:r>",
                                                                        true ],
                                                                    [ "enum-union-qname-other",
                                                                        (XsdTestSupport.VerBoth),
                                                                        qNames,
                                                                        "<t:r xmlns:t=\"t\" xmlns:u=\"v\">u:a</t:r>",
                                                                        false ],
                                                                    [ "enum-list-qname",
                                                                        (XsdTestSupport.VerBoth),
                                                                        qNameList,
                                                                        "<t:r xmlns:t=\"t\" xmlns:p=\"u\">p:a p:b</t:r>",
                                                                        true ],
                                                                    [ "enum-list-qname-other",
                                                                        (XsdTestSupport.VerBoth),
                                                                        qNameList,
                                                                        "<t:r xmlns:t=\"t\" xmlns:u=\"v\">u:a u:b</t:r>",
                                                                        false ],
                                                                    [ "choice-branch-gone",
                                                                        (XsdTestSupport.VerBoth),
                                                                        choice,
                                                                        "<t:r xmlns:t=\"t\"/>",
                                                                        false ],
                                                                    [ "choice-branch-left",
                                                                        (XsdTestSupport.VerBoth),
                                                                        choice,
                                                                        "<t:r xmlns:t=\"t\"><a/></t:r>",
                                                                        true ],
                                                                    [ "enum-union-integer",
                                                                        (XsdTestSupport.VerBoth),
                                                                        InstanceRulesEnum("U", "<xs:enumeration value=\"1\"/>"),
                                                                        "<t:r xmlns:t=\"t\">01</t:r>",
                                                                        true ],
                                                                    [ "enum-union-string",
                                                                        (XsdTestSupport.VerBoth),
                                                                        InstanceRulesEnum("U", "<xs:enumeration value=\"x1\"/>"),
                                                                        "<t:r xmlns:t=\"t\">x01</t:r>",
                                                                        false ],
                                                                    [ "enum-hexBinary",
                                                                        (XsdTestSupport.VerBoth),
                                                                        InstanceRulesEnum("xs:hexBinary", "<xs:enumeration value=\"0a\"/>"),
                                                                        "<t:r xmlns:t=\"t\">0A</t:r>",
                                                                        true ],
                                                                    [ "enum-no-timezone",
                                                                        (XsdTestSupport.VerBoth),
                                                                        InstanceRulesEnum("xs:date", "<xs:enumeration value=\"2024-01-01\"/>"),
                                                                        "<t:r xmlns:t=\"t\">2024-01-01Z</t:r>",
                                                                        false ],
                                                                    [ "nil-space",
                                                                        (XsdTestSupport.VerBoth),
                                                                        nillable,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + " xsi:nil=\" true \"/>",
                                                                        true ],
                                                                    [ "nil-content",
                                                                        (XsdTestSupport.VerBoth),
                                                                        nillable,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + " xsi:nil=\" 1 \">1</t:r>",
                                                                        false ],
                                                                    [ "nil-no-boolean",
                                                                        (XsdTestSupport.VerBoth),
                                                                        nillable,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + " xsi:nil=\"yes\">1</t:r>",
                                                                        false ],
                                                                    [ "group-circle",
                                                                        (XsdTestSupport.Ver11),
                                                                        circle,
                                                                        "<t:r xmlns:t=\"t\" p=\"1\" q=\"1\" w=\"1\"/>",
                                                                        true ],
                                                                    [ "group-circle-other",
                                                                        (XsdTestSupport.Ver11),
                                                                        circle,
                                                                        "<t:r xmlns:t=\"t\" p=\"1\" x=\"1\"/>",
                                                                        false ],
                                                                    [ "alternative-xsi-type",
                                                                        (XsdTestSupport.Ver11),
                                                                        selected,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + " k=\"1\" xsi:type=\"t:B2\"/>",
                                                                        true ],
                                                                    [ "alternative-xsi-type-declared",
                                                                        (XsdTestSupport.Ver11),
                                                                        selected,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + " xsi:type=\"t:C\"/>",
                                                                        true ],
                                                                    [ "alternative-xsi-type-other",
                                                                        (XsdTestSupport.Ver11),
                                                                        selected,
                                                                        "<t:r xmlns:t=\"t\" " + xsi + " k=\"1\" xsi:type=\"t:C\"/>",
                                                                        false ],
                                                                    [ "fixed-qname",
                                                                        (XsdTestSupport.VerBoth),
                                                                        fixedQName,
                                                                        "<t:r xmlns:t=\"t\" xmlns:p=\"u\" a=\"p:a\">p:a</t:r>",
                                                                        true ],
                                                                    [ "fixed-qname-element-other",
                                                                        (XsdTestSupport.VerBoth),
                                                                        fixedQName,
                                                                        "<t:r xmlns:t=\"t\" xmlns:p=\"u\" xmlns:u=\"v\" a=\"p:a\">u:a</t:r>",
                                                                        false ],
                                                                    [ "fixed-qname-attribute-other",
                                                                        (XsdTestSupport.VerBoth),
                                                                        fixedQName,
                                                                        "<t:r xmlns:t=\"t\" xmlns:p=\"u\" xmlns:u=\"v\" a=\"u:a\">p:a</t:r>",
                                                                        false ],
                                                                    [ "fixed-qname-empty",
                                                                        (XsdTestSupport.VerBoth),
                                                                        fixedQName,
                                                                        "<t:r xmlns:t=\"t\" xmlns:u=\"v\"/>",
                                                                        true ] ];
        List<RuleCase> ruleCases = new();
        foreach (object[] @case in cases)
            ruleCases.Add(new RuleCase((string)@case[0], ((int?) @case[1]).Value, head + @case[2] + "</xs:schema>", (string)@case[3], ((bool?) @case[4]).Value ? "" : XsdTestSupport.AnyRule));
        XsdTestSupport.AssertRuleCases("instance rules", ruleCases.ToArray());
    }
}
