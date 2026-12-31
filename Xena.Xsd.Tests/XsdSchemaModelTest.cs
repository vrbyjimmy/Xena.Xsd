// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// The read-only component model. The first tests are ported from go-xslt's
/// public <code>xsd/xsd_test.go</code>; the last tests use schemas the loader
/// alone decides.
/// </summary>
[TestClass]
public sealed class XsdSchemaModelTest
{
    private static readonly string MainXsd = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"\n" +
        "    xmlns:t=\"urn:t\" xmlns:c=\"urn:common\" targetNamespace=\"urn:t\" elementFormDefault=\"qualified\">\n" +
        "  <xs:import namespace=\"urn:common\" schemaLocation=\"common.xsd\"/>\n" +
        "  <xs:simpleType name=\"Money\"><xs:restriction base=\"c:Amount\"><xs:minInclusive value=\"0\"/></xs:restriction></xs:simpleType>\n" +
        "  <xs:simpleType name=\"Codes\"><xs:list itemType=\"xs:NMTOKEN\"/></xs:simpleType>\n" +
        "  <xs:simpleType name=\"IdOrNum\"><xs:union memberTypes=\"xs:ID xs:integer\"/></xs:simpleType>\n" +
        "  <xs:simpleType name=\"Kind\"><xs:restriction base=\"xs:string\"><xs:enumeration value=\"a\"/><xs:enumeration value=\"b\"/></xs:restriction></xs:simpleType>\n" +
        "  <xs:complexType name=\"Line\">\n" +
        "    <xs:sequence>\n" +
        "      <xs:element name=\"Desc\" type=\"xs:string\"/>\n" +
        "      <xs:element name=\"Price\" type=\"t:Money\" minOccurs=\"0\"/>\n" +
        "      <xs:choice maxOccurs=\"unbounded\">\n" +
        "        <xs:element name=\"Note\" type=\"xs:string\"/>\n" +
        "        <xs:element ref=\"t:Tag\"/>\n" +
        "      </xs:choice>\n" +
        "    </xs:sequence>\n" +
        "    <xs:attribute name=\"no\" type=\"xs:positiveInteger\" use=\"required\"/>\n" +
        "    <xs:attribute name=\"kind\" type=\"t:Kind\" default=\"a\"/>\n" +
        "    <xs:attribute name=\"old\" type=\"xs:string\" use=\"prohibited\"/>\n" +
        "  </xs:complexType>\n" +
        "  <xs:complexType name=\"SpecialLine\"><xs:complexContent><xs:extension base=\"t:Line\">\n" +
        "    <xs:sequence><xs:element name=\"Extra\" type=\"xs:date\"/></xs:sequence>\n" +
        "  </xs:extension></xs:complexContent></xs:complexType>\n" +
        "  <xs:complexType name=\"WithText\"><xs:simpleContent><xs:extension base=\"t:Money\"><xs:attribute name=\"cur\" type=\"xs:string\"/></xs:extension></xs:simpleContent></xs:complexType>\n" +
        "  <xs:complexType name=\"Mix\" mixed=\"true\"><xs:sequence><xs:any namespace=\"##other\" processContents=\"lax\" minOccurs=\"0\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType>\n" +
        "  <xs:element name=\"Invoice\">\n" +
        "    <xs:complexType><xs:sequence>\n" +
        "      <xs:element name=\"Line\" type=\"t:Line\" maxOccurs=\"unbounded\"/>\n" +
        "      <xs:element name=\"Total\" type=\"t:WithText\"/>\n" +
        "      <xs:element name=\"Opt\" type=\"t:Mix\" minOccurs=\"0\" nillable=\"true\"/>\n" +
        "    </xs:sequence></xs:complexType>\n" +
        "  </xs:element>\n" +
        "  <xs:element name=\"Tag\" type=\"xs:string\" abstract=\"true\"/>\n" +
        "  <xs:element name=\"RedTag\" type=\"xs:string\" substitutionGroup=\"t:Tag\"/>\n" +
        "  <xs:element name=\"DarkRedTag\" type=\"xs:string\" substitutionGroup=\"t:RedTag\"/>\n" +
        "</xs:schema>";

    private static readonly string CommonXsd = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"urn:common\">\n" +
        "  <xs:simpleType name=\"Amount\"><xs:restriction base=\"xs:decimal\"><xs:fractionDigits value=\"2\"/></xs:restriction></xs:simpleType>\n" +
        "</xs:schema>";

    private static readonly string DocsSchema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:t=\"urn:t\" targetNamespace=\"urn:t\" elementFormDefault=\"qualified\">\n" +
        " <xs:element name=\"Doc\" type=\"t:DocType\">\n" +
        "  <xs:annotation><xs:documentation xml:lang=\"en\" source=\"urn:src\">The <b>root</b>\n" +
        "    element.</xs:documentation><xs:documentation xml:lang=\"de\">Das Wurzelelement.</xs:documentation></xs:annotation>\n" +
        " </xs:element>\n" +
        " <xs:element name=\"Global\"><xs:annotation><xs:documentation>Declared globally.</xs:documentation></xs:annotation></xs:element>\n" +
        " <xs:attribute name=\"lang\" type=\"xs:string\"><xs:annotation><xs:documentation>Language of the declaration.</xs:documentation></xs:annotation></xs:attribute>\n" +
        " <xs:complexType name=\"DocType\">\n" +
        "  <xs:annotation><xs:documentation>The document type.</xs:documentation></xs:annotation>\n" +
        "  <xs:sequence>\n" +
        "   <xs:element name=\"Code\" type=\"t:Code\"><xs:annotation><xs:documentation>A local element.</xs:documentation></xs:annotation></xs:element>\n" +
        "   <xs:element ref=\"t:Global\"><xs:annotation><xs:documentation>Used by reference.</xs:documentation></xs:annotation></xs:element>\n" +
        "  </xs:sequence>\n" +
        "  <xs:attribute name=\"id\" type=\"xs:string\"><xs:annotation><xs:documentation>The id.</xs:documentation></xs:annotation></xs:attribute>\n" +
        "  <xs:attribute ref=\"t:lang\"><xs:annotation><xs:documentation>Reference to lang.</xs:documentation></xs:annotation></xs:attribute>\n" +
        " </xs:complexType>\n" +
        " <xs:simpleType name=\"Base\"><xs:annotation><xs:documentation>Base code.</xs:documentation></xs:annotation>\n" +
        "  <xs:restriction base=\"xs:string\"><xs:minLength value=\"2\"/><xs:maxLength value=\"10\"/><xs:pattern value=\"[A-Z]+\"/><xs:pattern value=\"[A-Z]+X\"/></xs:restriction></xs:simpleType>\n" +
        " <xs:simpleType name=\"Code\"><xs:restriction base=\"t:Base\"><xs:maxLength value=\"5\"/><xs:pattern value=\"A.*\"/><xs:whiteSpace value=\"collapse\"/></xs:restriction></xs:simpleType>\n" +
        " <xs:simpleType name=\"Amount\"><xs:restriction base=\"xs:decimal\"><xs:totalDigits value=\"8\"/><xs:fractionDigits value=\"2\"/><xs:minInclusive value=\"0\"/><xs:maxExclusive value=\"1000\"/></xs:restriction></xs:simpleType>\n" +
        "</xs:schema>";

    public readonly TemporaryFolder tempFolder = new TemporaryFolder();

    private static XsdName T(string local)
    {
        return new XsdName("urn:t", local);
    }

    private static XsdName Xs(string local)
    {
        return new XsdName(XsdConstants.NsXs, local);
    }

    private XsdSchemaView CompileMain()
    {
        string dir = this.tempFolder.NewFolder();
        File.WriteAllText(dir.Resolve("common.xsd"), CommonXsd);
        Compiled compiled = XsdTestSupport.Compile(MainXsd, dir, XsdVersion.V10);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        return compiled.Schema!.View;
    }

    private static List<string> Locals(List<XsdElementView> elements)
    {
        List<string> ret = new();
        foreach (var element in elements)
            ret.Add(element.Name.Local);
        return ret;
    }

    private static string TextImpl(List<XsdDocumentation> docs)
    {
        List<string> ret = new();
        foreach (var d in docs)
            ret.Add(d.Lang + "|" + d.Source + "|" + d.Text);
        return string.Join(" // ", ret);
    }

    [TestMethod]

    public void TestGlobalsAndTypes()
    {
        XsdSchemaView s = CompileMain();
        Assert.AreEqual("[DarkRedTag, Invoice, RedTag, Tag]", JavaExtensions.JavaString(Locals(s.AllGlobalElements)));
        // BuiltinBase follows restriction chains, across the imported file
        IXsdTypeDefinitionView? money = s.GetType(T("Money"));
        Assert.IsNotNull(money);
        Assert.IsTrue(money.IsSimple);
        Assert.AreEqual(Xs("decimal"), money.BuiltinBase);
        Assert.AreEqual(T("Money"), money.Name);
        // A reference to a built-in type reports the built-in's own name
        XsdComplexTypeView? line = (XsdComplexTypeView)s.GetType(T("Line"))!;
        XsdElementView desc = (XsdElementView)line!.ContentParticles[0].Term;
        Assert.AreEqual("Desc", desc.Name.Local);
        Assert.AreEqual(Xs("string"), desc.Type.Name);
        XsdSimpleTypeView? codes = (XsdSimpleTypeView)s.GetType(T("Codes"))!;
        Assert.AreEqual(XsdVariety.List, codes!.Variety);
        Assert.IsNotNull(codes.ItemType);
        Assert.AreEqual("NMTOKEN", codes.BuiltinBase.Local);
        XsdSimpleTypeView? union = (XsdSimpleTypeView)s.GetType(T("IdOrNum"))!;
        Assert.AreEqual(XsdVariety.Union, union!.Variety);
        Assert.AreEqual(2, union.MemberTypes.Count);
        Assert.AreEqual("integer", union.MemberTypes[1].BuiltinBase.Local);
        Assert.AreEqual("[a, b]", JavaExtensions.JavaString(((XsdSimpleTypeView)s.GetType(T("Kind"))!).Enumeration));
    }

    /// <summary>
    /// The model names every built-in type of the schema's version: the built-in
    /// lists and xs:anySimpleType too, xs:anyType as the one view of the ur-type,
    /// no xs:untypedAtomic (an XDM type), and no 1.1-only type in a 1.0 schema
    /// (go-xslt 1862fee).
    /// </summary>
    [TestMethod]
    public void TestBuiltinTypes()
    {
        string schema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/>";
        Compiled a10 = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
        Compiled a11 = XsdTestSupport.Compile(schema, null, XsdVersion.V11);
        XsdSchemaView s10 = a10.Schema!.View;
        XsdSchemaView s11 = a11.Schema!.View;
        foreach (var s in new XsdSchemaView[] { s10, s11 })
        {
            XsdSimpleTypeView? tokens = (XsdSimpleTypeView)s.GetType(Xs("NMTOKENS"))!;
            Assert.IsNotNull(tokens);
            Assert.AreEqual(XsdVariety.List, tokens.Variety);
            Assert.AreEqual(Xs("NMTOKEN"), tokens.ItemType!.Name);
            Assert.IsNotNull(s.GetType(Xs("IDREFS")));
            Assert.IsNotNull(s.GetType(Xs("ENTITIES")));
            Assert.IsNotNull(s.GetType(Xs("anySimpleType")));
            Assert.IsNotNull(s.GetType(Xs("duration")));
            Assert.AreSame(s.GetType(Xs("int")), s.GetType(Xs("int")));
            Assert.AreSame(s.GetType(Xs("anyType")), s.GetType(Xs("anyType")));
            Assert.IsNull(s.GetType(Xs("untypedAtomic")));
            Assert.IsNull(s.GetType(Xs("nonesuch")));
        }
        foreach (var local in new string[] { "dateTimeStamp", "dayTimeDuration", "error" })
        {
            Assert.IsNull(s10.GetType(Xs(local)), local);
            Assert.IsNotNull(s11.GetType(Xs(local)), local);
        }
    }

    [TestMethod]

    public void TestContentModelCardinalityAndAttributes()
    {
        XsdSchemaView s = CompileMain();
        XsdComplexTypeView invoice = (XsdComplexTypeView)s.GetElement(T("Invoice"))!.Type;
        Assert.IsTrue(invoice.Name.IsZero);
        List<XsdParticleView> particles = invoice.ContentParticles;
        Assert.AreEqual(3, particles.Count);
        XsdParticleView lineP = particles[0];
        Assert.AreEqual("Line", ((XsdElementView)lineP.Term).Name.Local);
        Assert.AreEqual(1, lineP.MinOccurs);
        Assert.AreEqual(XsdConstants.Unbounded, lineP.MaxOccurs);
        XsdParticleView opt = particles[2];
        Assert.AreEqual(0, opt.MinOccurs);
        Assert.AreEqual(1, opt.MaxOccurs);
        Assert.IsTrue(((XsdElementView)opt.Term).IsNillable);
        XsdComplexTypeView lt = (XsdComplexTypeView)((XsdElementView)lineP.Term).Type;
        List<XsdParticleView> lp = lt.ContentParticles;
        Assert.AreEqual(3, lp.Count);
        Assert.AreEqual(0, lp[1].MinOccurs);
        XsdModelGroupView choice = (XsdModelGroupView)lp[2].Term;
        Assert.AreEqual(XsdCompositor.Choice, choice.Compositor);
        Assert.AreEqual(XsdConstants.Unbounded, lp[2].MaxOccurs);
        Assert.AreEqual(2, choice.Particles.Count);
        // A referenced element is the very same view as the global declaration
        Assert.AreSame(s.GetElement(T("Tag")), choice.Particles[1].Term);
        XsdAttributeUseView? no = null;
        XsdAttributeUseView? kind = null;
        XsdAttributeUseView? old = null;
        foreach (var a in lt.Attributes)
            switch (a.Name.Local)
            {
                case "no":
                    no = a;
                    break;
                case "kind":
                    kind = a;
                    break;
                case "old":
                    old = a;
                    break;
                default:
                    break;
            }
        Assert.IsNotNull(no);
        Assert.AreEqual(XsdUse.Required, no.Use);
        Assert.AreEqual("positiveInteger", no.Type!.BuiltinBase.Local);
        Assert.IsNotNull(kind);
        Assert.AreEqual(XsdUse.Optional, kind.Use);
        Assert.AreEqual("a", kind.DefaultValue);
        // A prohibited use is reported where the type itself declares it
        Assert.IsNotNull(old);
        Assert.AreEqual(XsdUse.Prohibited, old.Use);
        XsdComplexTypeView? special = (XsdComplexTypeView)s.GetType(T("SpecialLine"))!;
        Assert.AreEqual("extension", special!.Derivation);
        Assert.AreEqual(T("Line"), special.Base!.Name);
        Assert.AreEqual(2, special.ContentParticles.Count);
        Assert.AreEqual(lt.Attributes.Count, special.Attributes.Count);
    }

    [TestMethod]

    public void TestSimpleContentMixedWildcardAndSubstitution()
    {
        XsdSchemaView s = CompileMain();
        XsdComplexTypeView? withText = (XsdComplexTypeView)s.GetType(T("WithText"))!;
        Assert.AreEqual(XsdContentKind.Simple, withText!.ContentKind);
        Assert.IsNotNull(withText.SimpleContent);
        Assert.AreEqual("decimal", withText.BuiltinBase.Local);
        Assert.AreEqual(1, withText.Attributes.Count);
        Assert.AreEqual("cur", withText.Attributes[0].Name.Local);
        XsdComplexTypeView? mix = (XsdComplexTypeView)s.GetType(T("Mix"))!;
        Assert.IsTrue(mix!.IsMixed);
        Assert.AreEqual(XsdContentKind.Mixed, mix.ContentKind);
        XsdWildcardView wc = (XsdWildcardView)mix.ContentParticles[0].Term;
        Assert.AreEqual("other", wc.Mode);
        Assert.AreEqual("lax", wc.ProcessContents);
        Assert.AreEqual("[DarkRedTag, RedTag]", JavaExtensions.JavaString(Locals(s.GetAllSubstitutionMembers(T("Tag")))));
        Assert.AreEqual("[" + T("RedTag") + "]", JavaExtensions.JavaString(s.GetElement(T("DarkRedTag"))!.SubstitutionGroups));
        Assert.IsTrue(s.GetElement(T("Tag"))!.IsAbstract);
    }

    [TestMethod]

    public void TestConcurrentWalks()
    {
        XsdSchemaView s = CompileMain();
        {
            List<Task> futures = new();
            for (int g = 0; g < 8; g++)
                futures.Add(Task.Run(() => {
                    for (int n = 0; n < 50; n++)
                    {
                        XsdComplexTypeView invoice = (XsdComplexTypeView)s.GetElement(T("Invoice"))!.Type;
                        foreach (var p in invoice.ContentParticles)
                            if (p.Term is XsdElementView element)
                            {
                                _ = element.Type.BuiltinBase;
                                if (element.Type is XsdComplexTypeView ct)
                                {
                                    _ = ct.Attributes;
                                    _ = ct.ContentParticles;
                                }
                            }
                        s.GetAllSubstitutionMembers(T("Tag"));
                        _ = s.AllGlobalTypes;
                    }
                }));
            Task.WaitAll(futures);
        }
    }

    [TestMethod]

    public void TestDocumentationAndFacets()
    {
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(DocsSchema, null)], XsdVersion.V10, new XsdCompileOptions().SetKeepDocumentation(true));
        XsdSchemaView s = schema.View;
        XsdElementView? doc = s.GetElement(T("Doc"));
        string docs = TextImpl(doc!.Documentation);
        Assert.IsTrue(docs.StartsWith("en|urn:src|The root", StringComparison.Ordinal), docs);
        Assert.IsTrue(docs.Contains("// de||Das Wurzelelement."), docs);
        XsdComplexTypeView ct = (XsdComplexTypeView)doc.Type;
        Assert.AreEqual("||The document type.", TextImpl(ct.Documentation));
        List<XsdParticleView> parts = ct.ContentParticles;
        Assert.AreEqual("||A local element.", TextImpl(((XsdElementView)parts[0].Term).Documentation));
        // A reference: its own note on the particle, the declaration's on the element
        Assert.AreEqual("||Used by reference.", TextImpl(parts[1].Documentation));
        Assert.AreEqual("||Declared globally.", TextImpl(((XsdElementView)parts[1].Term).Documentation));
        XsdAttributeUseView? id = null;
        XsdAttributeUseView? lang = null;
        foreach (var a in ct.Attributes)
            if ("id".Equals(a.Name.Local))
                id = a;
            else
                lang = a;
        Assert.AreEqual("||The id.", TextImpl(id!.Documentation));
        Assert.AreEqual("||Reference to lang.", TextImpl(lang!.Documentation));
        Assert.AreEqual("||Language of the declaration.", TextImpl(lang.Declaration.Documentation));
        Assert.AreEqual("||Base code.", TextImpl(((XsdSimpleTypeView)s.GetType(T("Base"))!).Documentation));
        // Facets: nearest step wins, inherited ones included, patterns AND across steps
        XsdFacetsView? f = ((XsdSimpleTypeView)s.GetType(T("Code"))!).Facets;
        Assert.AreEqual((5), f.MaxLength);
        Assert.AreEqual((2), f.MinLength);
        Assert.IsNull(f.Length);
        Assert.AreEqual("collapse", f.WhiteSpace);
        Assert.AreEqual("[[A.*], [[A-Z]+, [A-Z]+X]]", JavaExtensions.JavaString(f.Patterns));
        XsdFacetsView? attr = ((XsdSimpleTypeView)s.GetType(T("Amount"))!).Facets;
        Assert.AreEqual((8), attr.TotalDigits);
        Assert.AreEqual((2), attr.FractionDigits);
        Assert.AreEqual("0", attr.MinInclusive);
        Assert.AreEqual("1000", attr.MaxExclusive);
        Assert.IsNull(attr.MaxInclusive);
    }

    [TestMethod]

    public void TestCompileErrors()
    {
        Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Compile("<not-a-schema/>", null, XsdVersion.V10).Verdict);
        Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"a\" type=\"xs:nope\"/></xs:schema>", null, XsdVersion.V10)
                                                            .Verdict);
        // A reference to a type the schema does not define: a usable schema that
        // names the dangling reference
        Compiled dangling = XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"a\" type=\"nope\"/></xs:schema>", null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Valid, dangling.Verdict, dangling.Message);
        Assert.AreEqual("[element a]", JavaExtensions.JavaString(dangling.Schema!.View.AllUnresolved));
    }

    /// <summary>A model without complex types, decided by the loader alone.</summary>
    [TestMethod]
    public void TestSimpleOnlyModel()
    {
        string schemaText = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:t=\"urn:t\" targetNamespace=\"urn:t\">\n" +
            "  <xs:simpleType name=\"Codes\"><xs:annotation><xs:documentation xml:lang=\"en\">Codes.</xs:documentation></xs:annotation><xs:list itemType=\"xs:NMTOKEN\"/></xs:simpleType>\n" +
            "  <xs:simpleType name=\"IdOrNum\"><xs:union memberTypes=\"xs:ID xs:integer\"><xs:simpleType><xs:list itemType=\"xs:date\"/></xs:simpleType></xs:union></xs:simpleType>\n" +
            "  <xs:element name=\"Tag\" type=\"xs:string\" abstract=\"true\"/>\n" +
            "  <xs:element name=\"RedTag\" substitutionGroup=\"t:Tag\"/>\n" +
            "  <xs:element name=\"DarkRedTag\" type=\"xs:token\" substitutionGroup=\"t:RedTag\" nillable=\"1\"/>\n" +
            "  <xs:element name=\"Any\"/>\n" +
            "  <xs:element name=\"Missing\" type=\"t:Nope\"/>\n" +
            "  <xs:attribute name=\"code\" type=\"t:Codes\"/>\n" +
            "</xs:schema>";
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(schemaText, null)], XsdVersion.V10, new XsdCompileOptions().SetKeepDocumentation(true));
        XsdSchemaView s = schema.View;
        Assert.AreEqual("[Any, DarkRedTag, Missing, RedTag, Tag]", JavaExtensions.JavaString(Locals(s.AllGlobalElements)));
        Assert.AreEqual(2, s.AllGlobalTypes.Count);
        // the four implicit xsi attributes plus the declared one
        Assert.AreEqual(5, s.AllGlobalAttributes.Count);
        XsdSimpleTypeView? codes = (XsdSimpleTypeView)s.GetType(T("Codes"))!;
        Assert.AreEqual(XsdVariety.List, codes!.Variety);
        Assert.AreEqual(Xs("NMTOKEN"), codes.ItemType!.Name);
        Assert.AreEqual("NMTOKEN", codes.BuiltinBase.Local);
        Assert.AreEqual("en||Codes.", TextImpl(codes.Documentation));
        Assert.AreEqual("collapse", codes.Facets.WhiteSpace);
        XsdSimpleTypeView? union = (XsdSimpleTypeView)s.GetType(T("IdOrNum"))!;
        Assert.AreEqual(XsdVariety.Union, union!.Variety);
        Assert.AreEqual(3, union.MemberTypes.Count);
        Assert.AreEqual(Xs("anySimpleType"), union.BuiltinBase);
        Assert.IsTrue(union.MemberTypes[2].Name.IsZero);
        // the substitution group head's type is inherited by a member without type
        Assert.AreEqual(Xs("string"), s.GetElement(T("RedTag"))!.Type.Name);
        Assert.AreEqual("[DarkRedTag, RedTag]", JavaExtensions.JavaString(Locals(s.GetAllSubstitutionMembers(T("Tag")))));
        Assert.IsTrue(s.GetElement(T("DarkRedTag"))!.IsNillable);
        Assert.IsFalse(s.GetElement(T("RedTag"))!.IsNillable);
        // an element without type is xs:anyType
        IXsdTypeDefinitionView any = s.GetElement(T("Any"))!.Type;
        Assert.AreEqual(XsdComplexType.AnyTypeName, any.Name);
        Assert.AreEqual(XsdContentKind.Mixed, ((XsdComplexTypeView)any).ContentKind);
        Assert.AreEqual("[element {urn:t}Missing]", JavaExtensions.JavaString(s.AllUnresolved));
        // views are cached
        Assert.AreSame(s.GetElement(T("Tag")), s.GetElement(T("Tag")));
        Assert.IsNull(s.GetElement(T("NoSuch")));
        Assert.AreEqual(Xs("decimal"), s.GetType(Xs("decimal"))!.Name);
        Assert.AreEqual(XsdComplexType.AnyTypeName, s.GetType(Xs("anyType"))!.Name);
    }
}
