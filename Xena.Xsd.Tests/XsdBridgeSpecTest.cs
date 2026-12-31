// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Xdm;
using Xena.XPath.Xdm.Schema;

namespace Xena.Xsd.Tests;

/// <summary>
/// Validation of an existing tree in place must reach the same verdict as validating the text, and
/// both must agree with the specification (go-xslt <code>bridge_spec_test.go</code>). The instance
/// table of the composite prelude runs through both paths as whole documents.
/// </summary>
[TestClass]
public sealed class XsdBridgeSpecTest
{
    private const string Xsi = " xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"";

    private sealed record Inst(string Instance, bool Valid)
    {}

    private static readonly Inst[] Cases = { new Inst("<eBase><a>x</a></eBase>", true),
        new Inst("<eBase><b>x</b></eBase>", false),
        new Inst("<eBase" + Xsi + " xsi:type=\"Ext\"><a>x</a><b>1</b></eBase>", true),
        new Inst("<eBlocked" + Xsi + " xsi:type=\"Ext\"><a>x</a><b>1</b></eBlocked>", false),
        new Inst("<eAbsType" + Xsi + " xsi:type=\"Conc\"/>", true),
        new Inst("<eAbs><a>x</a></eAbs>", false),
        new Inst("<eNil" + Xsi + " xsi:nil=\"true\"/>", true),
        new Inst("<eNil" + Xsi + " xsi:nil=\"true\">3</eNil>", false),
        new Inst("<eDef/>", true),
        new Inst("<eFix>y</eFix>", false),
        new Inst("<eMixed>t<a>x</a></eMixed>", true),
        new Inst("<eEmpty>x</eEmpty>", false),
        new Inst("<eSC u=\"1\">5</eSC>", true),
        new Inst("<eAttrs req=\"1\"/>", true),
        new Inst("<eAttrs/>", false),
        new Inst("<eStrict><eDef>7</eDef></eStrict>", true),
        new Inst("<eStrict><zz/></eStrict>", false),
        new Inst("<eLax><zz/></eLax>", true),
        new Inst("<eIDs><item id=\"a\"/><item ref=\"a\"/></eIDs>", true),
        new Inst("<eIDs><item id=\"a\"/><item id=\"a\"/></eIDs>", false),
        new Inst("<eIDs><item ref=\"b\"/></eIDs>", false),
        new Inst("<eHold><m><a>x</a><b>1</b></m></eHold>", true),
        new Inst("<eHold><mb><a>x</a></mb></eHold>", false),
        new Inst("<eChoice><p/><q/></eChoice>", true),
        new Inst("<eAll><q/></eAll>", false),
        new Inst("<eUnion>2020-01-01</eUnion>", true) };

    private static IXdmSchemaSet CompileImpl()
    {
        return XsdSchemaProvider.CreateSchemaSet(XsdSchema.Compile([XsdSchemaSource.OfText(XsdInstanceValidationTest.Prelude, null)], XsdVersion.V10, null));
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

    [TestMethod]

    public void TestAgreesWithValidateText()
    {
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(XsdInstanceValidationTest.Prelude, null)], XsdVersion.V10, null);
        IXdmSchemaSet set = XsdSchemaProvider.CreateSchemaSet(schema);
        foreach (var inst in Cases)
        {
            Assert.IsTrue(inst.Valid == schema.ValidateText(inst.Instance).Valid, inst.Instance);
            bool valid = true;
            try
            {
                set.ValidateDocument(TestXml.Parse(false, inst.Instance));
            }
            catch (System.Xml.XmlException ex)
            {
                valid = ex.GetType() != typeof (XdmValidationException);
            }
            Assert.IsTrue(inst.Valid == valid, inst.Instance);
        }
    }

    /*
      * After a successful validation the tree carries the PSVI properties.
      */

    [TestMethod]

    public void TestPSVIProperties()
    {
        IXdmSchemaSet set = CompileImpl();
        IXdmNode el = ParseElement("<eAttrs req=\"1\"/>");
        set.ValidateElement(el, null, false);
        Assert.AreEqual("d", el.GetAttribute("", "opt")!.Value);
        Assert.AreEqual("f", el.GetAttribute("", "fix")!.Value);
        Assert.IsTrue(el.GetAttribute("", "req")!.SchemaType!.HasAtomicBase("int"));
        Assert.IsTrue(el.GetAttribute("", "opt")!.SchemaType!.HasAtomicBase("string"));

        IXdmNode nil = ParseElement("<eNil" + Xsi + " xsi:nil=\"true\"/>");
        set.ValidateElement(nil, null, false);
        Assert.IsTrue(nil.IsNilled);

        IXdmNode iDs = ParseElement("<eIDs><item id=\"a\" refs=\"a a\"/></eIDs>");
        set.ValidateElement(iDs, null, true);
        IXdmNode item = iDs.GetChildAtIndex(0);
        Assert.AreEqual(XdmIdKind.Id, item.GetAttribute("", "id")!.IdKind);
        Assert.AreEqual(XdmIdKind.IdRefs, item.GetAttribute("", "refs")!.IdKind);
        Assert.IsTrue(item.GetAttribute("", "refs")!.SchemaType!.IsList);
    }

    /*
      * ID and IDREF are document-level: an element-rooted episode does not resolve IDREFs to IDs
      * outside it, a document-rooted one does.
      */

    [TestMethod]

    public void TestIDScope()
    {
        IXdmSchemaSet set = CompileImpl();
        string instance = "<eIDs><item ref=\"nowhere\"/></eIDs>";
        set.ValidateElement(ParseElement(instance), null, false);
        try
        {
            set.ValidateElement(ParseElement(instance), null, true);
            Assert.Fail("a document episode accepted a dangling IDREF");
        }
        catch (XdmValidationException ex)
        {
            Assert.IsTrue(ex.IsDocumentConstraint);
        }
    }

    /* Whitespace text is dropped from element-only content, and only there. */

    [TestMethod]

    public void TestStripsElementOnlyWhitespace()
    {
        IXdmSchemaSet set = CompileImpl();
        IXdmNode el = ParseElement("<eBase>\n  <a> x </a>\n</eBase>");
        set.ValidateElement(el, null, false);
        Assert.AreEqual(1, el.ChildCount);
        Assert.IsTrue(el.GetChildAtIndex(0).IsElement);
        Assert.AreEqual(" x ", el.GetChildAtIndex(0).GetChildAtIndex(0).Value);
        IXdmNode mixed = ParseElement("<eMixed>\n  <a>x</a>\n</eMixed>");
        set.ValidateElement(mixed, null, false);
        Assert.AreEqual(3, mixed.ChildCount);
    }

    [TestMethod]

    public void TestNotAssessedBelowSkip()
    {
        IXdmSchemaSet set = CompileImpl();
        IXdmNode el = ParseElement("<eSkip><eDef>x</eDef></eSkip>");
        set.ValidateElement(el, null, false);
        IXdmNode child = el.GetChildAtIndex(0);
        Assert.IsNull(child.SchemaType);
        Assert.AreEqual("anyType", child.TypeAnnotation!.LocalName);
    }

    [TestMethod]

    public void TestDocumentWithoutDocumentElement()
    {
        try
        {
            CompileImpl().ValidateDocument(IXdmNode.CreateDocument());
            Assert.Fail("no document element");
        }
        catch (Exception ex) when (ex is ArgumentException || ex is XdmValidationException)
        {
            Assert.IsTrue(ex is ArgumentException);
        }
    }

    /*
      * An element no declaration governs is laxly assessed, and its attributes with a global
      * declaration are validated: a duplicate xml:id is an error.
      */

    [TestMethod]

    public void TestLaxAssessedAttributes()
    {
        IXdmSchemaSet set = XsdSchemaProvider.CreateSchemaSet(XsdSchema.Compile([XsdSchemaSource.OfText("""
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="http://www.w3.org/XML/1998/namespace">
            <xs:attribute name="id" type="xs:ID"/>
            </xs:schema>
            """, null)], XsdVersion.V10, null));
        string head = "<doc xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xsi:type=\"xs:anyType\">";
        set.ValidateElement(ParseElement(head + "<e xml:id=\"a\"/><f xml:id=\"b\"><g xml:id=\"c\"/></f></doc>"), null, true);
        try
        {
            set.ValidateElement(ParseElement(head + "<e xml:id=\"a\"/><f><g xml:id=\"a\"/></f></doc>"), null, true);
            Assert.Fail("a duplicate xml:id");
        }
        catch (XdmValidationException ex)
        {
            Assert.IsTrue(ex.IsDocumentConstraint);
        }
        IXdmNode valid = ParseElement(head + "<e xml:id=\"a\"/></doc>");
        set.ValidateElement(valid, null, true);
        Assert.AreEqual(XdmIdKind.Id, valid.GetChildAtIndex(0).GetAttribute("http://www.w3.org/XML/1998/namespace", "id")!.IdKind);
    }

    /* The xsi:type of an element no declaration governs supplies its type. */

    [TestMethod]

    public void TestLaxAssessedXsiType()
    {
        IXdmSchemaSet set = XsdSchemaProvider.CreateSchemaSet(XsdSchema.Compile([XsdSchemaSource.OfText("""
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
            <xs:element name="root"><xs:complexType><xs:sequence><xs:any processContents="lax" maxOccurs="unbounded"/></xs:sequence></xs:complexType></xs:element>
            </xs:schema>
            """, null)], XsdVersion.V10, null));
        string head = "<root xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";
        IXdmNode valid = ParseElement(head + "<e xsi:type=\"xs:int\">5</e></root>");
        set.ValidateElement(valid, null, true);
        Assert.AreEqual("int", valid.GetChildAtIndex(0).SchemaType!.Name.LocalName);
        // An xsi:type that resolves to no type gives no type definition: the
        // element is laxly assessed, not invalid (Structures 1.1 section 3.3.4.6,
        // 1.0 section 3.3.4 Schema-Validity Assessment (Element))
        set.ValidateElement(ParseElement(head + "<e xsi:type=\"xs:nope\"/></root>"), null, true);
        foreach (var bad in new string[] { "<e xsi:type=\"xs:int\">x</e>", "<e xsi:type=\"xs:IDREF\">dangling</e>" })
            try
            {
                set.ValidateElement(ParseElement(head + bad + "</root>"), null, true);
                Assert.Fail(bad);
            }
            catch (XdmValidationException)
            {
                // expected
            }
    }
}
