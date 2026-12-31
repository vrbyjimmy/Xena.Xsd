// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Schema and instance rules checked against the clauses of XSD 1.0 and 1.1
/// where go-xslt's reading differs: value constraints and whitespace, xsi:nil
/// whitespace, bound lexicals, the complete attribute wildcard, conditional
/// inclusion, occurrence whitespace, the XPath default namespace and the
/// identity-constraint and regular expression grammars.
/// </summary>
[TestClass]
public sealed class XsdSpecClauseTest
{
    private static readonly string Xs = "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'" +
        " xmlns:vc='http://www.w3.org/2007/XMLSchema-versioning'>";
    private const string Xsi = " xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance'";

    public readonly TemporaryFolder tmp = new TemporaryFolder();

    private static Compiled CompileImpl(string schema, string? @base, XsdVersion version)
    {
        return XsdTestSupport.Compile(schema, @base, version);
    }

    private static void AssertInstance(string schema, string instance, Verdict expected)
    {
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            Compiled compiled = CompileImpl(schema, null, version);
            Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
            Assert.AreEqual(expected, XsdTestSupport.Validate(compiled.Schema!, instance), version + " " + instance);
        }
    }

    private static void AssertSchema(string schema, Verdict expected)
    {
        foreach (var version in Enum.GetValues<XsdVersion>())
            Assert.AreEqual(expected, CompileImpl(schema, null, version).Verdict, version.ToString());
    }

    [TestMethod]

    public void TestNilWhitespace()
    {
        // xsi:nil is an xs:boolean, so its value is whitespace-collapsed
        AssertInstance(Xs + "<xs:element name='e' type='xs:int' nillable='true'/></xs:schema>", "<e" + Xsi + " xsi:nil=' true '/>", Verdict.Valid);
    }

    [TestMethod]

    public void TestValueConstraintWhitespace()
    {
        // Whitespace is character content (cvc-elt.5.2): it is compared with the
        // fixed value and replaces a default
        string @fixed = Xs + "<xs:element name='e' type='xs:string' fixed='abc'/></xs:schema>";
        AssertInstance(@fixed, "<e> </e>", Verdict.Invalid);
        AssertInstance(@fixed, "<e/>", Verdict.Valid);
        AssertInstance(@fixed, "<e>abc</e>", Verdict.Valid);
        string @default = Xs + "<xs:element name='e' type='xs:int' default='5'/></xs:schema>";
        AssertInstance(@default, "<e> </e>", Verdict.Invalid);
        AssertInstance(@default, "<e/>", Verdict.Valid);
        AssertInstance(@default, "<e><!-- c --></e>", Verdict.Valid);
    }

    [TestMethod]

    public void TestBoundWhitespace()
    {
        // The bound has no timezone once collapsed: against a timezoned value the
        // order depends on the imputed offset, so the pair is incomparable
        AssertInstance(Xs +
            "<xs:element name='e'><xs:simpleType><xs:restriction base='xs:dateTime'>" +
            "<xs:maxInclusive value='2000-01-01T00:00:00 '/></xs:restriction></xs:simpleType></xs:element></xs:schema>", "<e>2000-01-01T10:00:00+14:00</e>", Verdict.Invalid);
    }

    [TestMethod]

    public void TestCompleteWildcardProcessContents()
    {
        // The local xs:anyAttribute's processContents wins over the group's
        AssertInstance(Xs +
            "<xs:attributeGroup name='g'><xs:anyAttribute processContents='strict'/></xs:attributeGroup>" +
            "<xs:element name='e'><xs:complexType><xs:attributeGroup ref='g'/>" +
            "<xs:anyAttribute processContents='skip'/></xs:complexType></xs:element></xs:schema>", "<e xmlns:f='urn:f' f:x='1'/>", Verdict.Valid);
        // Without a local one, the first group wildcard's
        AssertInstance(Xs +
            "<xs:attributeGroup name='g1'><xs:anyAttribute processContents='skip'/></xs:attributeGroup>" +
            "<xs:attributeGroup name='g2'><xs:anyAttribute processContents='strict'/></xs:attributeGroup>" +
            "<xs:element name='e'><xs:complexType><xs:attributeGroup ref='g1'/><xs:attributeGroup ref='g2'/>" +
            "</xs:complexType></xs:element></xs:schema>", "<e xmlns:f='urn:f' f:x='1'/>", Verdict.Valid);
    }

    [TestMethod]

    public void TestIntersectTwoOther()
    {
        string dir = this.tmp.Root ;
        File.WriteAllText(dir.Resolve("b.xsd"), "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' targetNamespace='urn:b'>" +
            "<xs:attributeGroup name='g'><xs:anyAttribute namespace='##other' processContents='lax'/>" +
            "</xs:attributeGroup></xs:schema>");
        string schema = "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' targetNamespace='urn:a' xmlns:b='urn:b'>" +
            "<xs:import namespace='urn:b' schemaLocation='b.xsd'/>" +
            "<xs:element name='e'><xs:complexType><xs:attributeGroup ref='b:g'/>" +
            "<xs:anyAttribute namespace='##other' processContents='lax'/></xs:complexType></xs:element></xs:schema>";
        // 1.0: not(a) and not(b) have no expressible intersection
        Assert.AreEqual(Verdict.Invalid, CompileImpl(schema, dir, XsdVersion.V10).Verdict);
        // 1.1: not {a, b, absent}
        Compiled compiled = CompileImpl(schema, dir, XsdVersion.V11);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        Assert.AreEqual(Verdict.Valid, XsdTestSupport.Validate(compiled.Schema!, "<a:e xmlns:a='urn:a' xmlns:c='urn:c' c:x='1'/>"));
        Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Validate(compiled.Schema!, "<a:e xmlns:a='urn:a' xmlns:b='urn:b' b:x='1'/>"));
        Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Validate(compiled.Schema!, "<a:e xmlns:a='urn:a' a:x='1'/>"));
    }

    [TestMethod]

    public void TestConditionalInclusionNames()
    {
        // Only expanded names in the XML Schema namespace name built-in types and
        // facets: my:string is unknown, so the xs:int declaration is ignored
        string my = Xs.Replace(">", " xmlns:my='urn:my'>");
        AssertInstance(my +
            "<xs:element name='e' type='xs:int' vc:typeAvailable='my:string'/>" +
            "<xs:element name='e' type='xs:string' vc:typeUnavailable='my:string'/></xs:schema>", "<e>abc</e>", Verdict.Valid);
        AssertInstance(my +
            "<xs:element name='e' type='xs:int' vc:facetAvailable='my:pattern'/>" +
            "<xs:element name='e' type='xs:string' vc:facetUnavailable='my:pattern'/></xs:schema>", "<e>abc</e>", Verdict.Valid);
        // xs:anyType and xs:anySimpleType are built-in types
        AssertInstance(Xs +
            "<xs:element name='e' type='xs:int' vc:typeAvailable='xs:anyType xs:anySimpleType'/>" +
            "<xs:element name='e' type='xs:string' vc:typeUnavailable='xs:anyType xs:anySimpleType'/></xs:schema>", "<e>abc</e>", Verdict.Invalid);
    }

    [TestMethod]

    public void TestVersionIsDecimal()
    {
        // vc:minVersion is an xs:decimal: INF is no value of it
        string schema = Xs + "<xs:element name='e' type='xs:int' vc:minVersion='INF'/></xs:schema>";
        Assert.AreEqual(Verdict.Invalid, CompileImpl(schema, null, XsdVersion.V11).Verdict);
        string plus = Xs + "<xs:element name='e' type='xs:int' vc:minVersion='+1.1'/></xs:schema>";
        Assert.AreEqual(Verdict.Valid, CompileImpl(plus, null, XsdVersion.V11).Verdict);
    }

    [TestMethod]

    public void TestOccursWhitespace()
    {
        AssertInstance(Xs +
            "<xs:element name='e'><xs:complexType><xs:sequence>" +
            "<xs:element name='c' maxOccurs=' unbounded '/></xs:sequence></xs:complexType></xs:element></xs:schema>", "<e><c/><c/><c/></e>", Verdict.Valid);
    }

    [TestMethod]

    public void TestXPathDefaultNamespaceOfHost()
    {
        // ##defaultNamespace is the default namespace in scope at the host
        // element (urn:b at the selector), not at xs:schema (urn:a)
        string schema = "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' targetNamespace='urn:b'" +
            " elementFormDefault='qualified' xmlns='urn:a' xpathDefaultNamespace='##defaultNamespace'>" +
            "<xs:element name='e'><xs:complexType><xs:sequence>" +
            "<xs:element name='i' type='xs:string' maxOccurs='unbounded'/></xs:sequence></xs:complexType>" +
            "<xs:unique name='u'><xs:selector xmlns='urn:b' xpath='i'/><xs:field xpath='.'/></xs:unique>" +
            "</xs:element></xs:schema>";
        Compiled compiled = CompileImpl(schema, null, XsdVersion.V11);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Validate(compiled.Schema!, "<e xmlns='urn:b'><i>1</i><i>1</i></e>"));
        Assert.AreEqual(Verdict.Valid, XsdTestSupport.Validate(compiled.Schema!, "<e xmlns='urn:b'><i>1</i><i>2</i></e>"));
    }

    [TestMethod]

    public void TestIdentityXPathAdjacentNames()
    {
        AssertSchema(Xs +
            "<xs:element name='e'><xs:unique name='u'><xs:selector xpath='a b'/><xs:field xpath='.'/>" +
            "</xs:unique></xs:element></xs:schema>", Verdict.Invalid);
        AssertSchema(Xs +
            "<xs:element name='e'><xs:unique name='u'><xs:selector xpath=' a / b | .// c '/><xs:field xpath='@ x'/>" +
            "</xs:unique></xs:element></xs:schema>", Verdict.Valid);
    }

    [TestMethod]

    public void TestRegexUnescapedBrace()
    {
        // '}' is not a NormalChar
        AssertSchema(Xs +
            "<xs:element name='e'><xs:simpleType><xs:restriction base='xs:string'>" +
            "<xs:pattern value='a}'/></xs:restriction></xs:simpleType></xs:element></xs:schema>", Verdict.Invalid);
        AssertSchema(Xs +
            "<xs:element name='e'><xs:simpleType><xs:restriction base='xs:string'>" +
            "<xs:pattern value='a\\}{2}'/></xs:restriction></xs:simpleType></xs:element></xs:schema>", Verdict.Valid);
    }

    [TestMethod]

    public void TestErrorCodes()
    {
        Compiled mixed = CompileImpl(Xs +
            "<xs:complexType name='b'/><xs:complexType name='t' mixed='true'>" +
            "<xs:complexContent mixed='false'><xs:extension base='b'/></xs:complexContent>" +
            "</xs:complexType></xs:schema>", null, XsdVersion.V11);
        Assert.AreEqual(Verdict.Invalid, mixed.Verdict);
        Assert.IsTrue(mixed.Message!.Contains("src-ct.5"), mixed.Message);
        Compiled import = CompileImpl(Xs + "<xs:import/></xs:schema>", null, XsdVersion.V11);
        Assert.AreEqual(Verdict.Invalid, import.Verdict);
        Assert.IsTrue(import.Message!.Contains("src-import.1.2"), import.Message);
    }

    [TestMethod]

    public void TestAlternativeContext()
    {
        // XSD 1.1 Part 1: the default collection is empty (3.13.4.2), the copy of
        // the element keeps its base URI (3.12.4 clause 1.1, appendix D) and the
        // static base URI is the one of the xs:alternative element (3.13.2)
        string dir = this.tmp.NewFolder("cta");
        string schemaText = Xs +
            "<xs:element name='when' type='xs:anySimpleType'>" +
            "<xs:alternative test=\"empty(collection()) and ends-with(base-uri(.), 'when.xml')" +
            " and ends-with(static-base-uri(), 'when.xsd')\" type='xs:date'/>" +
            "<xs:alternative type='xs:error'/>" +
            "</xs:element></xs:schema>";
        string schemaFile = dir.Resolve("when.xsd");
        File.WriteAllText(schemaFile, schemaText);
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfFile(schemaFile)], XsdVersion.V11, null);
        string instance = dir.Resolve("when.xml");
        File.WriteAllText(instance, "<when>2010-10-16</when>");
        XsdValidationResult result = schema.Validate(instance);
        Assert.IsTrue(result.Valid, JavaExtensions.JavaString(result.Errors));
        // Another document name selects the error alternative
        string other = dir.Resolve("other.xml");
        File.WriteAllText(other, "<when>2010-10-16</when>");
        Assert.IsTrue(!schema.Validate(other).Valid);
    }

    /// <summary>The types of the value constraint tests: mixed content and what xsi:type can put in its place.</summary>
    private static readonly string VcTypes = "<xs:complexType name='mixed' mixed='true'><xs:sequence><xs:element name='a' minOccurs='0'/></xs:sequence></xs:complexType>" +
        "<xs:complexType name='only'><xs:complexContent><xs:restriction base='mixed'><xs:sequence><xs:element name='a' minOccurs='0'/></xs:sequence></xs:restriction></xs:complexContent></xs:complexType>" +
        "<xs:complexType name='empty'><xs:complexContent><xs:restriction base='mixed'/></xs:complexContent></xs:complexType>" +
        "<xs:complexType name='same' mixed='true'><xs:complexContent><xs:restriction base='mixed'><xs:sequence><xs:element name='a' minOccurs='0'/></xs:sequence></xs:restriction></xs:complexContent></xs:complexType>" +
        "<xs:complexType name='ext' mixed='true'><xs:complexContent><xs:extension base='mixed'><xs:attribute name='k'/></xs:extension></xs:complexContent></xs:complexType>" +
        "<xs:complexType name='needs' mixed='true'><xs:complexContent><xs:restriction base='mixed'><xs:sequence><xs:element name='a'/></xs:sequence></xs:restriction></xs:complexContent></xs:complexType>" +
        "<xs:complexType name='simple'><xs:simpleContent><xs:restriction base='mixed'><xs:simpleType><xs:restriction base='xs:string'/></xs:simpleType></xs:restriction></xs:simpleContent></xs:complexType>" +
        "<xs:complexType name='number'><xs:simpleContent><xs:restriction base='mixed'><xs:simpleType><xs:restriction base='xs:int'/></xs:simpleType></xs:restriction></xs:simpleContent></xs:complexType>" +
        "<xs:simpleType name='short'><xs:restriction base='xs:string'><xs:maxLength value='2'/></xs:restriction></xs:simpleType>";

    private static CodeCase Cc(string instance, string rule)
    {
        return new CodeCase(instance, rule);
    }

    /// <summary>An element with xsi:type and the given content.</summary>
    private static string Typed(string name, string type, string content)
    {
        return "<" + name + Xsi + " xmlns:xs='http://www.w3.org/2001/XMLSchema' xsi:type='" + type + "'>" + content + "</" + name + ">";
    }

    /// <summary>
    /// A value constraint that supplies the content must be a valid default for a
    /// type given by xsi:type (cvc-elt 5.1.1, Element Default Valid (Immediate):
    /// 1.0 3.3.6, 1.1 3.3.6.2), in both versions (go-xslt
    /// <code>TestValueConstraintInstanceType</code>).
    /// </summary>
    [TestMethod]
    public void TestValueConstraintInstanceType()
    {
        string invalid = "cvc-elt.5.1.1";
        List<CodeCase> cases = new();
        // Nilled: the constraint does not apply
        cases.Add(Cc("<mn" + Xsi + " xsi:type='only' xsi:nil='true'/>", ""));
        cases.Add(Cc(Typed("mn", "only", ""), invalid));
        // Simple types: the value has to be valid for the actual type, and is not
        // normalised for it
        cases.Add(Cc(Typed("s", "short", ""), "cvc-"));
        cases.Add(Cc(Typed("s", "short", "xy"), ""));
        cases.Add(Cc(Typed("s2", "short", ""), ""));
        cases.Add(Cc(Typed("sp", "xs:token", ""), invalid));
        cases.Add(Cc(Typed("sp", "xs:string", ""), ""));
        cases.Add(Cc(Typed("sp", "xs:token", " y "), ""));
        cases.Add(Cc(Typed("dec", "xs:int", ""), ""));
        cases.Add(Cc(Typed("dec", "xs:int", "7"), ""));
        cases.Add(Cc(Typed("any", "xs:int", ""), "cvc-"));
        cases.Add(Cc(Typed("any", "xs:string", ""), ""));
        cases.Add(Cc(Typed("any", "xs:anyType", ""), ""));
        cases.Add(Cc(Typed("any", "only", ""), invalid));
        // fixed, default
        foreach (var name in new string[] { "m", "md" })
        {
            cases.Add(Cc("<" + name + "/>", ""));
            cases.Add(Cc(Typed(name, "mixed", ""), ""));
            cases.Add(Cc(Typed(name, "same", ""), ""));
            cases.Add(Cc(Typed(name, "ext", ""), ""));
            cases.Add(Cc(Typed(name, "only", ""), invalid));
            cases.Add(Cc(Typed(name, "only", "<!-- --><?p ?>"), invalid));
            cases.Add(Cc(Typed(name, "empty", ""), invalid));
            cases.Add(Cc(Typed(name, "simple", ""), ""));
            cases.Add(Cc(Typed(name, "number", ""), "cvc-"));
            // Mixed, but the particle is not emptiable: the content model says so
            cases.Add(Cc(Typed(name, "needs", ""), "cvc-complex-type.2.4"));
        }
        // With children of its own the element is what is validated
        cases.Add(Cc(Typed("md", "only", "<a/>"), ""));
        cases.Add(Cc(Typed("md", "only", " "), ""));
        cases.Add(Cc(Typed("md", "needs", "<a/>"), ""));
        cases.Add(Cc(Typed("md", "number", "5"), ""));
        cases.Add(Cc(Typed("free", "only", ""), ""));
        XsdTestSupport.AssertCodeCases("value constraint and xsi:type", Xs +
            VcTypes +
            "<xs:element name='m' type='mixed' fixed='x'/>" +
            "<xs:element name='md' type='mixed' default='x'/>" +
            "<xs:element name='mn' type='mixed' default='x' nillable='true'/>" +
            "<xs:element name='free' type='mixed'/>" +
            "<xs:element name='s' type='xs:string' default='xyz'/>" +
            "<xs:element name='s2' type='xs:string' default='xy'/>" +
            "<xs:element name='sp' type='xs:string' default=' x '/>" +
            "<xs:element name='dec' type='xs:decimal' default=' 5 '/>" +
            "<xs:element name='any' default='x'/></xs:schema>", XsdTestSupport.VerBoth, false, cases);
    }

    /// <summary>
    /// Under a fixed value constraint an element has no element children,
    /// whatever its type (cvc-elt 5.2.2.1; go-xslt
    /// <code>TestFixedElementChildren</code>).
    /// </summary>
    [TestMethod]
    public void TestFixedElementChildren()
    {
        string invalid = "cvc-elt.5.2.2.1";
        string only = Xsi + " xsi:type='only'>";
        XsdTestSupport.AssertCodeCases("fixed element children", Xs +
            VcTypes +
            "<xs:element name='m' type='mixed' fixed='x'/>" +
            "<xs:element name='md' type='mixed' default='x'/>" +
            "<xs:element name='free' type='mixed'/></xs:schema>", XsdTestSupport.VerBoth, false, [Cc("<m" + only + "<a/></m>", invalid), Cc("<m" + only + " <a/> </m>", invalid), Cc("<m><a/></m>", invalid), Cc("<m>x<a/></m>", invalid), Cc("<m" + only + " </m>", ""), Cc("<m>x</m>", ""), Cc("<md" + only + "<a/></md>", ""), Cc("<md><a/></md>", ""), Cc("<free" + only + "<a/></free>", "")]);
    }

    /// <summary>
    /// A type alternative is no "instance-specified type definition", so cvc-elt
    /// 5.1.1 does not apply to it; 5.2.2.1 does (go-xslt
    /// <code>TestValueConstraintTypeAlternative</code>).
    /// </summary>
    [TestMethod]
    public void TestValueConstraintTypeAlternative()
    {
        XsdTestSupport.AssertCodeCases("value constraint and type alternative", Xs +
            VcTypes +
            "<xs:element name='m' type='mixedk' fixed='x'><xs:alternative test='@k' type='onlyk'/></xs:element>" +
            "<xs:complexType name='mixedk' mixed='true'><xs:sequence><xs:element name='a' minOccurs='0'/></xs:sequence><xs:attribute name='k'/></xs:complexType>" +
            "<xs:complexType name='onlyk'><xs:complexContent><xs:restriction base='mixedk'><xs:sequence><xs:element name='a' minOccurs='0'/></xs:sequence></xs:restriction></xs:complexContent></xs:complexType>" +
            "</xs:schema>", XsdTestSupport.Ver11, true, [Cc("<m/>", ""), Cc("<m k=''/>", ""), Cc("<m k=''><a/></m>", "cvc-elt.5.2.2.1")]);
    }

    /// <summary>An element with simple content of the base type, an attribute k and the assertions.</summary>
    private static string AssertedElement(string name, string constraint, string @base, params string[] tests)
    {
        StringBuilder sb = new StringBuilder("<xs:element name='" +
            name +
            "' " +
            constraint +
            "><xs:complexType><xs:simpleContent><xs:extension base='" +
            @base +
                                                                                                  "'><xs:attribute name='k'/>");
        foreach (var test in tests)
            sb.Append("<xs:assert test=\"").Append(test).Append("\"/>");
        return sb.Append("</xs:extension></xs:simpleContent></xs:complexType></xs:element>").ToString();
    }

    /// <summary>
    /// An element that takes the value of its value constraint has it as
    /// <code>$value</code> (XSD 1.1 3.13.4.1 clause 2.3.1) and, in the data model
    /// an assertion is evaluated against, as a text node (clause 1.3, XDM 6.2.4);
    /// go-xslt <code>TestAssertSuppliedContent</code>.
    /// </summary>
    [TestMethod]
    public void TestAssertSuppliedContent()
    {
        string rule = "cvc-assertion";
        string schema = Xs +
            "<xs:simpleType name='ints'><xs:list itemType='xs:int'/></xs:simpleType>" +
            "<xs:simpleType name='intOrName'><xs:union memberTypes='xs:int xs:NCName'/></xs:simpleType>" +
            AssertedElement("d", "default='5'", "xs:int", "$value = 5", "$value instance of xs:integer") +
            AssertedElement("f", "fixed='5'", "xs:int", "$value = 5") +
            AssertedElement("no", "default='6'", "xs:int", "$value = 5") +
            AssertedElement("ws", "default=' 5 '", "xs:int", "$value = 5", "string(.) = '5'") +
            AssertedElement("list", "default='1 2 3'", "ints", "count($value) = 3", "sum($value) = 6") +
            AssertedElement("union", "default='5'", "intOrName", "$value + 1 = 6") +
            AssertedElement("dot", "default='5'", "xs:int", ". = '5'", "string(.) = '5'", "count(node()) = 1", "text() = '5'", "data(.) instance of xs:untypedAtomic") +
            AssertedElement("none", "", "xs:string", "$value = ''", "empty(node())") +
            AssertedElement("zero", "default=''", "xs:string", "$value = ''", "empty(node())") +
            "<xs:element name='mix' default='x'><xs:complexType mixed='true'><xs:sequence/><xs:assert test='empty($value)'/></xs:complexType></xs:element>" +
            "<xs:element name='p'><xs:complexType><xs:sequence>" +
            "<xs:element name='n' type='xs:int' default='5' maxOccurs='9'/>" +
            "<xs:element name='u' type='intOrName' default='7' minOccurs='0'/>" +
            "<xs:element name='l' type='ints' default='1 2' minOccurs='0'/>" +
            "<xs:element name='z' type='xs:string' nillable='true' default='q' minOccurs='0'/>" +
            "<xs:element name='e' type='xs:string' minOccurs='0'/>" +
            "</xs:sequence><xs:attribute name='sum' type='xs:int'/>" +
            "<xs:assert test='sum(n) = @sum'/>" +
            "<xs:assert test='every $n in n satisfies data($n) instance of xs:integer and count($n/text()) = 1'/>" +
            "<xs:assert test='every $u in u satisfies $u + 1 = 8'/>" +
            "<xs:assert test='every $l in l satisfies count(data($l)) = 2'/>" +
            "<xs:assert test=\"every $z in z satisfies string($z) = (if ($z/@*) then '' else 'q')\"/>" +
            "<xs:assert test='empty(e/node())'/>" +
            "<xs:assert test='every $n in n satisfies $n &lt;&lt; $n/text() and (every $m in $n/following-sibling::* satisfies $n/text() &lt;&lt; $m)'/>" +
            "<xs:assert test='deep-equal(for $x in (.//text() | .//*) return name($x), for $x in .//node() return name($x))'/>" +
            "</xs:complexType></xs:element></xs:schema>";
        XsdTestSupport.AssertCodeCases("assertions on supplied content", schema, XsdTestSupport.Ver11, true, [Cc("<d/>", ""), Cc("<d>5</d>", ""), Cc("<d><!-- --></d>", ""), Cc("<d>6</d>", rule), Cc("<d k='1'/>", ""), Cc("<f/>", ""), Cc("<f>5</f>", ""), Cc("<no/>", rule), Cc("<no>5</no>", ""), Cc("<ws/>", ""), Cc("<list/>", ""), Cc("<list>6 0 0</list>", ""), Cc("<list>1</list>", rule), Cc("<union/>", ""), Cc("<union>5</union>", ""), Cc("<dot/>", ""), Cc("<dot>5</dot>", ""), Cc("<dot k='1'/>", ""), Cc("<none/>", ""), Cc("<zero/>", ""), Cc("<mix/>", ""), Cc("<p sum='5'><n/></p>", ""), Cc("<p sum='0'><n/></p>", rule), Cc("<p sum='13'><n/><n>3</n><n/></p>", ""), Cc("<p sum='13'><n/><n>3</n><n/><u/><l/><z/><e/></p>", ""), Cc("<p sum='5'><n/><u>8</u></p>", rule), Cc("<p sum='5'><n/><z" + Xsi + " xsi:nil='true'/></p>", "")]);
    }

    /// <summary>
    /// A default or fixed value applies only to an element with "neither element
    /// nor character [children]" (cvc-elt 5.1), and white space is character
    /// children. Otherwise the element's own content is validated and, under
    /// fixed, compared: by value for simple content, as written for mixed content
    /// (5.2.2.2); go-xslt <code>TestValueConstraintWhiteSpace</code>.
    /// </summary>
    [TestMethod]
    public void TestValueConstraintWhiteSpaceCases()
    {
        string opt = "<xs:sequence><xs:element name='a' minOccurs='0'/></xs:sequence>";
        string schema = Xs +
            "<xs:element name='f' type='xs:string' fixed='x'/>" +
            "<xs:element name='f0' type='xs:string' fixed=''/>" +
            "<xs:element name='f1' type='xs:string' fixed=' '/>" +
            "<xs:element name='tok' type='xs:token' fixed='x'/>" +
            "<xs:element name='tok0' type='xs:token' fixed=''/>" +
            "<xs:element name='int' type='xs:int' fixed='1'/>" +
            "<xs:element name='dint' type='xs:int' default='1'/>" +
            "<xs:element name='dstr' default='abc'><xs:simpleType><xs:restriction base='xs:string'><xs:minLength value='3'/></xs:restriction></xs:simpleType></xs:element>" +
            "<xs:element name='sc' fixed='x'><xs:complexType><xs:simpleContent><xs:extension base='xs:string'><xs:attribute name='k'/></xs:extension></xs:simpleContent></xs:complexType></xs:element>" +
            "<xs:element name='scd' default='1'><xs:complexType><xs:simpleContent><xs:extension base='xs:int'/></xs:simpleContent></xs:complexType></xs:element>" +
            "<xs:complexType name='mixed' mixed='true'>" +
            opt +
            "</xs:complexType>" +
            "<xs:complexType name='only'><xs:complexContent><xs:restriction base='mixed'>" +
            opt +
            "</xs:restriction></xs:complexContent></xs:complexType>" +
            "<xs:element name='m' type='mixed' fixed='x'/>" +
            "<xs:element name='ms' type='mixed' fixed='a  b'/>" +
            "<xs:element name='md' type='mixed' default='x'/>" +
            "<xs:element name='any' fixed='x'/></xs:schema>";
        string s5222 = "cvc-elt.5.2.2.2";
        XsdTestSupport.AssertCodeCases("value constraints and white space", schema, XsdTestSupport.VerBoth, false, [
                                                                                                                          // No children: the constraint is the value. Comments and
                                                                                                                          // processing instructions are no character children
                                                                                                                          Cc("<f/>", ""), Cc("<f><!-- --></f>", ""), Cc("<f><?p ?></f>", ""), Cc("<int/>", ""), Cc("<dint/>", ""), Cc("<dstr/>", ""), Cc("<sc/>", ""), Cc("<scd/>", ""), Cc("<m/>", ""), Cc("<md/>", ""), Cc("<any/>", ""), Cc("<f>x</f>", ""), Cc("<int> 01 </int>", ""), Cc("<m>x</m>", ""), Cc("<any>x</any>", ""),
                                                                                                                          // White space with xs:string (preserve) is a value of its own
                                                                                                                          Cc("<f> </f>", s5222), Cc("<f>\n\t</f>", s5222), Cc("<f> <!-- --></f>", s5222), Cc("<f><![CDATA[ ]]></f>", s5222), Cc("<f> x</f>", s5222), Cc("<f0> </f0>", s5222), Cc("<f1> </f1>", ""), Cc("<f1/>", ""), Cc("<f1>  </f1>", s5222), Cc("<sc> </sc>", s5222),
                                                                                                                          // Collapsed, it is the empty string
                                                                                                                          Cc("<tok> </tok>", s5222), Cc("<tok> x </tok>", ""), Cc("<tok0> </tok0>", ""), Cc("<int> </int>", "cvc-"), Cc("<dint> </dint>", "cvc-"), Cc("<scd>\n</scd>", "cvc-"), Cc("<dstr> </dstr>", "cvc-"), Cc("<dstr>   </dstr>", ""),
                                                                                                                          // Mixed: the initial value, without normalisation
                                                                                                                          Cc("<m> </m>", s5222), Cc("<m> x </m>", s5222), Cc("<m><!-- -->x</m>", ""), Cc("<any> </any>", s5222), Cc("<ms>a  b</ms>", ""), Cc("<ms>a b</ms>", s5222), Cc("<m> <a/></m>", "cvc-elt.5.2.2.1"), Cc("<md> </md>", ""), Cc("<md> <a/> </md>", ""),
                                                                                                                          // Element-only by xsi:type: neither case of 5.2.2.2 applies
                                                                                                                          Cc("<m" + Xsi + " xsi:type='only'> </m>", "")]);
    }

    /// <summary>
    /// Empty content has "no character or element information item [children]"
    /// (cvc-complex-type 2.1; 1.1: 1.1), nor has a nilled element (cvc-elt
    /// 3.2.1; 1.1: 3.2.3.1), in both versions. Which content is empty is said by
    /// the XML mapping (3.4.2); element-only content admits white space even when
    /// nothing else matches (go-xslt <code>TestEmptyContentWhiteSpace</code>).
    /// </summary>
    [TestMethod]
    public void TestEmptyContentWhiteSpace()
    {
        StringBuilder schema = new StringBuilder(Xs);
        schema.Append("<xs:group name='g'><xs:sequence/></xs:group><xs:element name='n' type='xs:string' nillable='true'/>");
        string[][] types = [ [ "none", "" ],
                                                                    [ "attr", "<xs:attribute name='k'/>" ],
                                                                    [ "seq", "<xs:sequence/>" ],
                                                                    [ "all", "<xs:all/>" ],
                                                                    [ "choice", "<xs:choice minOccurs='0'/>" ],
                                                                    [ "max0", "<xs:sequence minOccurs='0' maxOccurs='0'><xs:element name='a'/></xs:sequence>" ],
                                                                    [ "rest", "<xs:complexContent><xs:restriction base='xs:anyType'/></xs:complexContent>" ],
                                                                    [ "extnone", "<xs:complexContent><xs:extension base='Tnone'><xs:attribute name='k'/></xs:extension></xs:complexContent>" ],
                                                                    [ "extseq", "<xs:complexContent><xs:extension base='Tseq'><xs:sequence/></xs:extension></xs:complexContent>" ],
                                                                    [ "group", "<xs:group ref='g'/>" ],
                                                                    [ "nested", "<xs:sequence><xs:sequence/></xs:sequence>" ],
                                                                    [ "opt", "<xs:sequence><xs:element name='a' minOccurs='0'/></xs:sequence>" ],
                                                                    [ "extopt", "<xs:complexContent><xs:extension base='Topt'><xs:sequence/></xs:extension></xs:complexContent>" ],
                                                                    [ "addopt",
                                                                        "<xs:complexContent><xs:extension base='Tnone'><xs:sequence><xs:element name='a' minOccurs='0'/></xs:sequence></xs:extension></xs:complexContent>" ] ];
        foreach (var type in types)
            schema.Append("<xs:element name='")
                          .Append(type[0])
                          .Append("' type='T")
                          .Append(type[0])
                          .Append("'/><xs:complexType name='T")
                          .Append(type[0])
                          .Append("'>")
                          .Append(type[1])
                          .Append("</xs:complexType>");
        schema.Append("<xs:element name='mix'><xs:complexType mixed='true'/></xs:element></xs:schema>");
        List<CodeCase> cases = new();
        foreach (var name in new string[] { "none", "attr", "seq", "all", "choice", "max0", "rest", "extnone", "extseq" })
        {
            string end = "</" + name + ">";
            cases.Add(Cc("<" + name + "/>", ""));
            cases.Add(Cc("<" + name + "><!-- -->" + end, ""));
            cases.Add(Cc("<" + name + "> " + end, "cvc-complex-type.2.1"));
            cases.Add(Cc("<" + name + ">\n" + end, "cvc-complex-type.2.1"));
            cases.Add(Cc("<" + name + ">x" + end, "cvc-complex-type.2"));
            cases.Add(Cc("<" + name + "> <a/> " + end, "cvc-complex-type.2"));
        }
        foreach (var name in new string[] { "group", "nested", "opt", "extopt", "addopt" })
        {
            string end = "</" + name + ">";
            cases.Add(Cc("<" + name + "/>", ""));
            cases.Add(Cc("<" + name + "> " + end, ""));
            cases.Add(Cc("<" + name + ">x" + end, "cvc-complex-type.2.3"));
        }
        string nil = Xsi + " xsi:nil='true'";
        cases.Add(Cc("<mix> </mix>", ""));
        cases.Add(Cc("<n" + nil + "/>", ""));
        cases.Add(Cc("<n" + nil + "><!-- --></n>", ""));
        cases.Add(Cc("<n" + nil + "> </n>", "cvc-elt.3.2.1"));
        XsdTestSupport.AssertCodeCases("empty content and white space", schema.ToString(), XsdTestSupport.VerBoth, false, cases);
    }
}
