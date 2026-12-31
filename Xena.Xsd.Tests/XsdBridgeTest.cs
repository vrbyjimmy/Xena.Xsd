// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Xdm;
using Xena.XPath.Xdm.Schema;

namespace Xena.Xsd.Tests;

/// <summary>
/// The bridge (go-xslt <code>bridge_test.go</code>): component lookup, derivation queries and
/// validation of an existing tree in place. A validation leaves the tree alone if it fails.
/// </summary>
[TestClass]
public sealed class XsdBridgeTest
{
    private const string Ns = "urn:t";

    private static readonly string Schema = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"
        xmlns:t="urn:t" targetNamespace="urn:t" elementFormDefault="qualified">
        <xs:simpleType name="Zip">
        <xs:restriction base="xs:string"><xs:pattern value="[0-9]{5}"/></xs:restriction>
        </xs:simpleType>
        <xs:simpleType name="Zip5"><xs:restriction base="t:Zip"/></xs:simpleType>
        <xs:complexType name="Addr">
        <xs:sequence>
        <xs:element name="zip" type="t:Zip"/>
        <xs:element name="n" type="xs:int" minOccurs="0"/>
        </xs:sequence>
        <xs:attribute name="kind" type="t:Zip"/>
        </xs:complexType>
        <xs:complexType name="FullAddr">
        <xs:complexContent>
        <xs:extension base="t:Addr">
        <xs:sequence><xs:element name="c" type="xs:string"/></xs:sequence>
        </xs:extension>
        </xs:complexContent>
        </xs:complexType>
        <xs:element name="head" type="t:Addr"/>
        <xs:element name="sub" type="t:FullAddr" substitutionGroup="t:head"/>
        <xs:element name="anon"><xs:complexType><xs:sequence/></xs:complexType></xs:element>
        <xs:attribute name="gkind" type="t:Zip"/>
        </xs:schema>
        """;

    public readonly TemporaryFolder tempDir = new TemporaryFolder();

    private static IXdmSchemaSet CompileImpl(string schema)
    {
        return XsdSchemaProvider.CreateSchemaSet(XsdSchema.Compile([XsdSchemaSource.OfText(schema, null)], XsdVersion.V10, null));
    }

    private static IXdmNode ParseElement(string xml)
    {
        try
        {
            IXdmNode? root = XsdNodes.RootElement(TestXml.Parse(false, xml));
            Assert.IsNotNull(root);
            return root;
        }
        catch (System.Xml.XmlException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }
    }

    private static XdmQName Qn(string @namespace, string local)
    {
        return new XdmQName(@namespace, local);
    }

    private static IXdmTypeDefinition TypeImpl(IXdmSchemaSet set, string @namespace, string local)
    {
        IXdmTypeDefinition? ret = set.GetTypeDefinition(Qn(@namespace, local));
        Assert.IsNotNull(ret, local);
        return ret;
    }

    private const string UnionsXsd = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:my="urn:my" targetNamespace="urn:my">
        <xs:element name="n" type="xs:int"/>
        <xs:simpleType name="U"><xs:union memberTypes="xs:int xs:date"/></xs:simpleType>
        <xs:simpleType name="UR"><xs:restriction base="my:U"><xs:pattern value="\d"/></xs:restriction></xs:simpleType>
        <xs:simpleType name="UR2"><xs:restriction base="my:UR"/></xs:simpleType>
        <xs:simpleType name="I"><xs:restriction base="xs:int"><xs:maxInclusive value="9"/></xs:restriction></xs:simpleType>
        </xs:schema>
        """;

    /// <summary>
    /// A union type with facets of its own or of the union it restricts is no pure union type (XPath 3.1 section 2.5.6.1, phoxtrot
    /// 03b5ae8d): <see cref="IXdmTypeDefinition.HasUnionFacets"/>.
    /// </summary>
    [TestMethod]
    public void TestUnionFacets()
    {
        IXdmSchemaSet set = CompileImpl(UnionsXsd);
        Assert.IsFalse(TypeImpl(set, "urn:my", "U").HasUnionFacets);
        Assert.IsTrue(TypeImpl(set, "urn:my", "UR").HasUnionFacets);
        Assert.IsTrue(TypeImpl(set, "urn:my", "UR2").HasUnionFacets);
        // facets of an atomic type make no union
        Assert.IsFalse(TypeImpl(set, "urn:my", "I").HasUnionFacets);
    }

    /// <summary>A member type derives from a pure union type only, for element(*, T) (phoxtrot SchemaAwareTest.testUnionWithFacetsIsNoPureUnion).</summary>
    [TestMethod]
    public void TestUnionWithFacetsIsNoPureUnion()
    {
        IXdmSchemaSet set = CompileImpl(UnionsXsd);
        IXdmNode document = Xena.XPath.Xdm.XdmParser.Parse("<my:n xmlns:my='urn:my'>5</my:n>");
        set.ValidateDocument(document);
        var context = new StaticContext().SetSchemaSet(set).DeclareNamespace("my", "urn:my");
        string[] expected = ["U true", "UR false", "UR2 false"];
        foreach (var line in expected)
        {
            var parts = line.Split(' ');
            var xpath = Xena.XPath.XPathCompiler.Compile("/* instance of element(*, my:" + parts[0] + ")", context);
            Assert.AreEqual(bool.Parse(parts[1]), xpath.EvaluateEffectiveBooleanValue(xpath.CreateDynamicContext().WithFocus(document, 1, 1)), parts[0]);
        }
    }

    [TestMethod]

    public void TestLookup()
    {
        IXdmSchemaSet set = CompileImpl(Schema);

        IXdmTypeDefinition zip = TypeImpl(set, Ns, "Zip");
        Assert.IsFalse(zip.IsComplex);
        Assert.AreEqual(Qn(Ns, "Zip"), zip.Name);
        Assert.IsTrue(TypeImpl(set, Ns, "Addr").IsComplex);
        IXdmTypeDefinition @string = TypeImpl(set, XdmConstants.NsXs, "string");
        Assert.IsFalse(@string.IsComplex);
        Assert.AreEqual(Qn(XdmConstants.NsXs, "string"), @string.Name);
        Assert.IsNull(set.GetTypeDefinition(Qn(Ns, "Nope")));
        // XDM-only names are not schema types, nor are the names of XSD 1.1
        Assert.IsNull(set.GetTypeDefinition(Qn(XdmConstants.NsXs, "untypedAtomic")));
        Assert.IsNull(set.GetTypeDefinition(Qn(XdmConstants.NsXs, "untyped")));
        Assert.IsNull(set.GetTypeDefinition(Qn(XdmConstants.NsXs, "numeric")));

        IXdmElementDeclaration? head = set.GetElementDeclaration(Qn(Ns, "head"));
        Assert.IsNotNull(head);
        Assert.AreEqual(Qn(Ns, "Addr"), head.TypeDefinition.Name);
        Assert.IsTrue(head.TypeDefinition.IsComplex);
        // Only globals count
        Assert.IsNull(set.GetElementDeclaration(Qn(Ns, "zip")));
        Assert.IsNull(set.GetAttributeDeclaration(Qn(Ns, "kind")));
        Assert.AreEqual(Qn(Ns, "Zip"), set.GetAttributeDeclaration(Qn(Ns, "gkind"))!.TypeDefinition.Name);
    }

    /// <summary>
    /// A declaration with an anonymous type gets a synthetic identity, which is what lets
    /// schema-element(N) work for the inline complexType most real schemas use.
    /// </summary>
    [TestMethod]
    public void TestAnonymousType()
    {
        IXdmSchemaSet set = CompileImpl(Schema);
        IXdmTypeDefinition anon = set.GetElementDeclaration(Qn(Ns, "anon"))!.TypeDefinition;
        Assert.IsTrue(anon.IsAnonymous);
        Assert.IsNull(anon.Name);
        Assert.IsTrue(anon.IsComplex);
        XdmQName name = anon.AnnotationName;
        Assert.IsTrue(name.LocalName.StartsWith("#", StringComparison.Ordinal), name.LocalName);
        // Stable, and it resolves back to the same component
        IXdmTypeDefinition again = set.GetElementDeclaration(Qn(Ns, "anon"))!.TypeDefinition;
        Assert.AreEqual(name, again.AnnotationName);
        Assert.AreEqual(anon, again);
        Assert.IsTrue(anon.IsDerivedFrom(again));
        Assert.IsTrue(anon.IsDerivedFrom(name));
        // An empty sequence is an empty content type (XSD 1.1 section 3.4.2.3.3)
        Assert.AreEqual(XdmContentType.Empty, anon.ContentType);
        // An anonymous type is not the anonymous type of another declaration
        IXdmSchemaSet other = CompileImpl(Schema);
        Assert.IsFalse(anon.IsDerivedFrom(other.GetElementDeclaration(Qn(Ns, "anon"))!.TypeDefinition));
        Assert.IsFalse(TypeImpl(set, Ns, "Zip").IsDerivedFrom(anon));
    }

    private static void CheckDerives(IXdmTypeDefinition got, IXdmTypeDefinition want, bool expected, string why)
    {
        if (expected)
        {
            Assert.IsTrue(got.IsDerivedFrom(want), why);
            Assert.IsTrue(got.IsDerivedFrom(want.Name!), why + " (by name)");
        }
        else
        {
            Assert.IsFalse(got.IsDerivedFrom(want), why);
            Assert.IsFalse(got.IsDerivedFrom(want.Name!), why + " (by name)");
        }
    }

    [TestMethod]

    public void TestDerivation()
    {
        IXdmSchemaSet set = CompileImpl(Schema);
        IXdmTypeDefinition zip = TypeImpl(set, Ns, "Zip");
        IXdmTypeDefinition zip5 = TypeImpl(set, Ns, "Zip5");
        IXdmTypeDefinition addr = TypeImpl(set, Ns, "Addr");
        IXdmTypeDefinition full = TypeImpl(set, Ns, "FullAddr");
        IXdmTypeDefinition @int = TypeImpl(set, XdmConstants.NsXs, "int");
        IXdmTypeDefinition integer = TypeImpl(set, XdmConstants.NsXs, "integer");
        IXdmTypeDefinition @string = TypeImpl(set, XdmConstants.NsXs, "string");
        IXdmTypeDefinition anyType = TypeImpl(set, XdmConstants.NsXs, "anyType");
        IXdmTypeDefinition anySimple = TypeImpl(set, XdmConstants.NsXs, "anySimpleType");

        CheckDerives(zip, zip, true, "identity");
        CheckDerives(zip5, zip, true, "restriction of a named simple type");
        CheckDerives(zip, zip5, false, "derivation is not symmetric");
        CheckDerives(full, addr, true, "complex extension");
        CheckDerives(addr, full, false, "complex extension, reversed");
        CheckDerives(zip, addr, false, "unrelated types");
        CheckDerives(@int, integer, true, "the built-in atomic hierarchy");
        CheckDerives(integer, @int, false, "the built-in hierarchy, reversed");
        CheckDerives(zip, @string, true, "a user type restricting a built-in");
        CheckDerives(zip, anyType, true, "everything derives from xs:anyType");
        CheckDerives(addr, anyType, true, "a complex type derives from xs:anyType");
        CheckDerives(zip, anySimple, true, "a simple type derives from xs:anySimpleType");
        CheckDerives(addr, anySimple, false, "element-only content does not derive from xs:anySimpleType");
        CheckDerives(@int, zip, false, "a built-in does not derive from a user type");
        Assert.IsFalse(zip.IsDerivedFrom(Qn(Ns, "Nope")));
        Assert.IsFalse(zip.IsDerivedFrom(Qn("", "Nope")));

        Assert.AreEqual(@string, zip.BaseType);
        Assert.AreEqual(zip, zip5.BaseType);
        Assert.AreEqual(addr, full.BaseType);
        Assert.IsNull(anyType.BaseType);
        Assert.AreEqual(Qn(XdmConstants.NsXs, "string"), zip5.BuiltinAtomicType);
        Assert.AreEqual(XdmSimpleVariety.Atomic, zip.Variety);
        Assert.IsNull(addr.Variety);
        Assert.IsNull(anySimple.Variety);
    }

    [TestMethod]

    public void TestSubstitutionGroup()
    {
        IXdmSchemaSet set = CompileImpl(Schema);
        IXdmElementDeclaration? head = set.GetElementDeclaration(Qn(Ns, "head"));
        IXdmElementDeclaration? sub = set.GetElementDeclaration(Qn(Ns, "sub"));
        Assert.AreEqual(head!.Name, head.GetSubstitutionMember(Qn(Ns, "head"))!.Name);
        Assert.AreEqual(Qn(Ns, "sub"), head.GetSubstitutionMember(Qn(Ns, "sub"))!.Name);
        Assert.IsNull(sub!.GetSubstitutionMember(Qn(Ns, "head")));
        Assert.IsNull(head.GetSubstitutionMember(Qn(Ns, "anon")));
    }

    [TestMethod]

    public void TestValidateAnnotates()
    {
        IXdmSchemaSet set = CompileImpl(Schema);
        IXdmNode el = ParseElement("<t:head xmlns:t=\"urn:t\" kind=\"99999\"><t:zip>12345</t:zip><t:n>7</t:n></t:head>");
        set.ValidateElement(el, null, false);
        // The root is complex: its type is exact, and it has no typed value
        XdmSchemaType? type = el.SchemaType;
        Assert.IsNotNull(type);
        Assert.AreEqual(Qn(Ns, "Addr"), type.Name);
        Assert.IsFalse(type.IsSimple);
        IXdmNode zip = el.GetChildAtIndex(0);
        type = zip.SchemaType!;
        Assert.AreEqual(Qn(Ns, "Zip"), type!.Name);
        Assert.IsTrue(type.IsSimple);
        Assert.IsTrue(type.HasAtomicBase("string"));
        // A built-in type is named too: schema-element(N) and element(*, xs:int)
        // ask whether the type of the node is T or derived from it
        IXdmNode n = el.GetChildAtIndex(1);
        type = n.SchemaType!;
        Assert.AreEqual(Qn(XdmConstants.NsXs, "int"), type!.Name);
        Assert.IsTrue(type.HasAtomicBase("int"));
        Assert.AreEqual(1, el.AttributeCount);
        type = el.GetAttributeAtIndex(0).SchemaType!;
        Assert.AreEqual(Qn(Ns, "Zip"), type!.Name);
        Assert.IsTrue(type.IsDerivedFrom(XdmConstants.NsXs, "string"));
    }

    [TestMethod]

    public void TestInvalidTreeIsLeftAlone()
    {
        IXdmSchemaSet set = CompileImpl(Schema);
        IXdmNode el = ParseElement("<t:head xmlns:t=\"urn:t\"><t:zip>nope</t:zip></t:head>");
        try
        {
            set.ValidateElement(el, null, false);
            Assert.Fail("a zip that fails its pattern facet is invalid");
        }
        catch (XdmValidationException ex)
        {
            Assert.IsFalse(ex.IsDocumentConstraint);
        }
        Assert.IsNull(el.SchemaType);
        Assert.IsNull(el.TypeAnnotation);
        Assert.IsNull(el.GetChildAtIndex(0).SchemaType);
    }

    [TestMethod]

    public void TestUndeclaredElement()
    {
        IXdmSchemaSet set = CompileImpl(Schema);
        try
        {
            set.ValidateElement(ParseElement("<t:other xmlns:t=\"urn:t\"><x/></t:other>"), null, false);
            Assert.Fail("an undeclared element");
        }
        catch (XdmValidationException)
        {
            // expected
        }
    }

    [TestMethod]

    public void TestValidateAgainstType()
    {
        IXdmSchemaSet set = CompileImpl(Schema);
        IXdmTypeDefinition addr = TypeImpl(set, Ns, "Addr");
        IXdmNode el = ParseElement("<anything xmlns:t=\"urn:t\"><t:zip>12345</t:zip></anything>");
        set.ValidateElement(el, addr, false);
        Assert.AreEqual(Qn(Ns, "Addr"), el.SchemaType!.Name);
        try
        {
            set.ValidateElement(ParseElement("<anything xmlns:t=\"urn:t\"><t:zip>nope</t:zip></anything>"), addr, false);
            Assert.Fail("content the named type rejects");
        }
        catch (XdmValidationException)
        {
            // expected
        }
        // An anonymous type can be validated against as well
        IXdmTypeDefinition anon = set.GetElementDeclaration(Qn(Ns, "anon"))!.TypeDefinition;
        set.ValidateElement(ParseElement("<x/>"), anon, false);
        try
        {
            set.ValidateElement(ParseElement("<x><y/></x>"), anon, false);
            Assert.Fail("an empty sequence has no children");
        }
        catch (XdmValidationException)
        {
            // expected
        }
    }

    /// <summary>
    /// XSLT builds element content one instruction at a time, so a constructed element routinely
    /// carries several adjacent text nodes and empty ones, which the parser never produces: the walk
    /// runs on a normalised clone.
    /// </summary>
    [TestMethod]
    public void TestConstructedText()
    {
        IXdmSchemaSet set = CompileImpl(Schema);
        for (int pass = 0; pass < 2; pass++)
        {
            IXdmNode head = IXdmNode.CreateElement(new XdmQName(Ns, "head", "t"));
            head.DeclareNamespace("t", Ns);
            IXdmNode zip = IXdmNode.CreateElement(new XdmQName(Ns, "zip", "t"));
            string[] parts = pass == 0 ? new string[] { "", "12", "", "3", "45", "" }
                                                                                    : new string[] { "12", "34" };
            foreach (var part in parts)
                zip.AppendChild(IXdmNode.CreateText(part));
            head.AppendChild(zip);
            int textNodes = zip.ChildCount;
            try
            {
                set.ValidateElement(head, null, false);
                Assert.AreEqual(0, pass);
                Assert.IsTrue(zip.SchemaType!.HasAtomicBase("string"));
            }
            catch (XdmValidationException)
            {
                Assert.AreEqual(1, pass);
            }
            // Only annotations are written
            Assert.AreEqual(textNodes, zip.ChildCount);
        }
    }

    /// <summary>
    /// A subtree of a larger tree is not the document: an IDREF inside it that resolves somewhere else
    /// is not dangling, while a whole document gets the full check.
    /// </summary>
    [TestMethod]
    public void TestIDScope()
    {
        IXdmSchemaSet set = CompileImpl("""
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="wrap"><xs:complexType><xs:sequence>
            <xs:element ref="a"/></xs:sequence></xs:complexType></xs:element>
            <xs:element name="a"><xs:complexType>
            <xs:attribute name="r" type="xs:IDREF"/></xs:complexType></xs:element>
            </xs:schema>
            """);
        IXdmNode sub = ParseElement("<wrap><a r=\"elsewhere\"/></wrap>").GetChildAtIndex(0);
        set.ValidateElement(sub, null, false);
        try
        {
            set.ValidateElement(ParseElement("<wrap><a r=\"elsewhere\"/></wrap>"), null, true);
            Assert.Fail("a document-scoped episode with a dangling IDREF");
        }
        catch (XdmValidationException ex)
        {
            Assert.IsTrue(ex.IsDocumentConstraint);
        }
        set.ValidateElement(ParseElement("<wrap><a r=\"elsewhere\"/></wrap>"), null, false);
    }

    /// <summary>The component set of an XSLT host is fixed by xsl:import-schema.</summary>
    [TestMethod]
    public void TestSchemaLocationHintsAreNotFollowed()
    {
        string dir = this.tempDir.Root ;
        File.WriteAllText(dir.Resolve("hint.xsd"), """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="hinted" type="xs:string"/></xs:schema>
            """);
        string @base = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="other" type="xs:string"/></xs:schema>
            """;
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(@base, dir)], XsdVersion.V10, null);
        string instance = "<hinted xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:noNamespaceSchemaLocation=\"hint.xsd\">x</hinted>";
        // The string entry point picks the hint up only if asked to
        Assert.IsFalse(schema.ValidateText(instance).Valid);
        Assert.IsTrue(schema.ValidateText(instance, new XsdValidationOptions().SetFollowSchemaLocationHints(true)).Valid);
        try
        {
            XsdSchemaProvider.CreateSchemaSet(schema).ValidateElement(ParseElement(instance), null, false);
            Assert.Fail("the in-place validation must not load instance-discovered schema documents");
        }
        catch (XdmValidationException)
        {
            // expected
        }
    }

    [TestMethod]

    public void TestProviderCompile()
    {
        string file = this.tempDir.NewFile("t.xsd");
        File.WriteAllText(file, Schema);
        List<XdmSchemaSource> sources = [new XdmSchemaSource(file.ToUri()
                                                                                                                                                                                                              .ToString(), null)];
        XsdSchemaProvider provider = new XsdSchemaProvider();
        Assert.IsNotNull(provider.Compile(sources).GetElementDeclaration(Qn(Ns, "head")));
        // A plain path with a space is a path, not a malformed URI
        string spaced = this.tempDir.NewFolder("with space").Resolve("t.xsd");
        File.WriteAllText(spaced, Schema);
        Assert.IsNotNull(provider.Compile([new XdmSchemaSource(spaced.ToString(), null)])
                                                        .GetElementDeclaration(Qn(Ns, "head")));
        Assert.IsNotNull(provider.Compile([new XdmSchemaSource(null, Schema)])
                                                        .GetElementDeclaration(Qn(Ns, "head")));
        Assert.IsNotNull(provider.Compile([]).GetTypeDefinition(Qn(XdmConstants.NsXs, "int")));
        try
        {
            provider.Compile([new XdmSchemaSource("http://example.org/t.xsd", null)]);
            Assert.Fail("the network is never used");
        }
        catch (XdmSchemaException)
        {
            // expected
        }
        try
        {
            provider.Compile([new XdmSchemaSource(null, "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:element/></xs:schema>")]);
            Assert.Fail("an invalid schema");
        }
        catch (XdmSchemaException)
        {
            // expected
        }
    }

    /// <summary>The typed value of a simple value against a named type (the casting seam).</summary>
    [TestMethod]
    public void TestValidateSimpleValue()
    {
        IXdmSchemaSet set = CompileImpl("""
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:c" xmlns="urn:c">
            <xs:simpleType name="Small"><xs:restriction base="xs:int"><xs:maxInclusive value="9"/></xs:restriction></xs:simpleType>
            <xs:simpleType name="U"><xs:union memberTypes="xs:int xs:date"/></xs:simpleType>
            <xs:simpleType name="L"><xs:list itemType="xs:int"/></xs:simpleType>
            <xs:simpleType name="Q"><xs:restriction base="xs:QName"/></xs:simpleType>
            <xs:complexType name="C"/>
            </xs:schema>
            """);
        IXdmTypeDefinition small = TypeImpl(set, "urn:c", "Small");
        List<XdmTypedToken> tokens = small.Validate(" 7 ", null);
        Assert.AreEqual(1, tokens.Count);
        Assert.AreEqual("7", tokens[0].Lexical);
        Assert.AreEqual(Qn(XdmConstants.NsXs, "int"), tokens[0].BuiltinType);
        Assert.AreEqual(small, tokens[0].Type);
        try
        {
            small.Validate("10", null);
            Assert.Fail("Small accepted 10");
        }
        catch (XdmValidationException)
        {
            // expected
        }

        IXdmTypeDefinition union = TypeImpl(set, "urn:c", "U");
        Assert.AreEqual(XdmSimpleVariety.Union, union.Variety);
        Assert.AreEqual(2, union.MemberTypes.Count);
        Assert.AreEqual(Qn(XdmConstants.NsXs, "date"), union.Validate("2020-01-01", null)[0].BuiltinType);
        XdmTypedToken member = union.Validate("5", null)[0];
        Assert.AreEqual(Qn(XdmConstants.NsXs, "int"), member.BuiltinType);
        Assert.AreEqual(Qn(XdmConstants.NsXs, "int"), member.Type.Name);
        try
        {
            union.Validate("x", null);
            Assert.Fail("U accepted x");
        }
        catch (XdmValidationException)
        {
            // expected
        }

        IXdmTypeDefinition list = TypeImpl(set, "urn:c", "L");
        Assert.AreEqual(XdmSimpleVariety.List, list.Variety);
        Assert.AreEqual(Qn(XdmConstants.NsXs, "int"), list.ItemType!.Name);
        Assert.AreEqual(3, list.Validate(" 1 2  3 ", null).Count);
        try
        {
            list.Validate("1 x", null);
            Assert.Fail("a bad item");
        }
        catch (XdmValidationException)
        {
            // expected
        }

        IXdmTypeDefinition qName = TypeImpl(set, "urn:c", "Q");
        Assert.IsTrue(qName.IsNamespaceSensitive);
        Assert.IsFalse(small.IsNamespaceSensitive);
        Assert.IsTrue(qName.Validate("p:x", p => "p".Equals(p) ? "urn:p" : null!).Count == 1);
        try
        {
            qName.Validate("q:x", p => null!);
            Assert.Fail("an unbound prefix");
        }
        catch (XdmValidationException)
        {
            // expected
        }

        try
        {
            TypeImpl(set, "urn:c", "C").Validate("x", null);
            Assert.Fail("a complex type without simple content");
        }
        catch (XdmValidationException)
        {
            // expected
        }
    }

    [TestMethod]

    public void TestIDKinds()
    {
        IXdmSchemaSet set = CompileImpl("""
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="e"><xs:complexType><xs:sequence>
            <xs:element name="i" type="xs:ID"/><xs:element name="r" type="xs:IDREF"/>
            </xs:sequence><xs:attribute name="id" type="xs:ID"/><xs:attribute name="refs" type="xs:IDREFS"/></xs:complexType></xs:element>
            </xs:schema>
            """);
        IXdmNode el = ParseElement("<e id=\"a\" refs=\" a  a \"><i>b</i><r>a</r></e>");
        set.ValidateElement(el, null, true);
        Assert.AreEqual(XdmIdKind.Id, el.GetAttribute("", "id")!.IdKind);
        Assert.AreEqual(XdmIdKind.IdRefs, el.GetAttribute("", "refs")!.IdKind);
        Assert.AreEqual("a a", el.GetAttribute("", "refs")!.Value);
        Assert.AreEqual(XdmIdKind.Id, el.GetChildAtIndex(0).IdKind);
        Assert.AreEqual(XdmIdKind.IdRef, el.GetChildAtIndex(1).IdKind);
    }

    [TestMethod]

    public void TestValidateNestingWithoutVerdict()
    {
        // Anonymous unions nested deeper than the token walk follows: no verdict
        // is reported as an XdmValidationException, never as a runtime exception
        StringBuilder sb = new StringBuilder("<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' targetNamespace='urn:c'>" +
            "<xs:simpleType name='Deep'>");
        int depth = 100;
        for (int i = 0; i < depth; i++)
            sb.Append("<xs:union><xs:simpleType>");
        sb.Append("<xs:restriction base='xs:int'/>");
        for (int i = 0; i < depth; i++)
            sb.Append("</xs:simpleType></xs:union>");
        sb.Append("</xs:simpleType></xs:schema>");
        IXdmTypeDefinition deep = TypeImpl(CompileImpl(sb.ToString()), "urn:c", "Deep");
        try
        {
            deep.Validate("5", null);
            Assert.Fail("expected XdmValidationException");
        }
        catch (XdmValidationException ex)
        {
            Assert.IsTrue(ex.InnerException is XsdUnsupportedException);
        }
    }

    [TestMethod]

    public void TestDefaultElementContent()
    {
        // XDM 3.1 6.2.4: an element of a simple type or with simple content that
        // takes its default or fixed value gets a text node with the schema
        // normalized value (none if that is empty)
        IXdmSchemaSet set = CompileImpl("""
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="doc"><xs:complexType><xs:sequence>
            <xs:element name="a" type="xs:int" default="5" maxOccurs="2"/>
            <xs:element name="b" type="xs:token" fixed=" x  y "/>
            <xs:element name="c" type="xs:string" default=""/>
            <xs:element name="d" default="7"><xs:complexType><xs:simpleContent>
            <xs:extension base="xs:int"><xs:attribute name="at"/></xs:extension>
            </xs:simpleContent></xs:complexType></xs:element>
            </xs:sequence></xs:complexType></xs:element>
            </xs:schema>
            """);
        IXdmNode doc = TestXml.Parse(false, "<doc><a/><a><!--c--></a><b/><c/><d at='1'/></doc>");
        set.ValidateDocument(doc);
        List<IXdmNode> kids = new();
        foreach (var child in XsdNodes.RootElement(doc)!.GetAllChildren())
            if (child.IsElement)
                kids.Add(child);
        Assert.AreEqual("5", kids[0].StringValue);
        Assert.AreEqual(1, kids[0].ChildCount);
        Assert.AreEqual("5", kids[1].StringValue);
        Assert.AreEqual(2, kids[1].ChildCount);
        Assert.AreEqual("x y", kids[2].StringValue);
        Assert.AreEqual(0, kids[3].ChildCount);
        Assert.AreEqual("7", kids[4].StringValue);
        // The new text nodes are in document order
        Assert.IsTrue(kids[0].GetChildAtIndex(0).Order > kids[0].Order);
        Assert.IsTrue(kids[1].Order > kids[0].GetChildAtIndex(0).Order);
    }

    [TestMethod]

    public void TestReadReferencedFiles()
    {
        string dir = this.tempDir.Root ;
        string xsdStart = "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' targetNamespace='urn:t'>";
        File.WriteAllText(dir.Resolve("inc.xsd"), xsdStart + "<xs:simpleType name='code'><xs:restriction base='xs:string'/></xs:simpleType></xs:schema>");
        List<XdmSchemaSource> sources = [new XdmSchemaSource(dir.Resolve("main.xsd")
                                                                                                                                                                                                            .ToUri()
                                                                                                                                                                                                            .ToString(), xsdStart +
                                                                                                                                                                                                                "<xs:include schemaLocation='inc.xsd'/></xs:schema>")];
        XdmQName code = new XdmQName("urn:t", "code", "");
        XsdSchemaProvider provider = new XsdSchemaProvider();
        // Referenced documents are read from local files by default
        Assert.IsNotNull(provider.Compile(sources).GetTypeDefinition(code));
        Assert.IsNotNull(provider.Compile(sources, true).GetTypeDefinition(code));
        // Without local file access the include contributes nothing
        Assert.IsNull(provider.Compile(sources, false).GetTypeDefinition(code));
    }
}
