// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE).
using Xena.XPath;
using Xena.XPath.Xdm.Schema;

namespace Xena.Xsd.Tests;

/// <summary>The examples of README.md: change both together.</summary>
[TestClass]
public sealed class ReadmeTest
{
    private const string OrderXsd = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
          <xs:element name="order">
            <xs:complexType>
              <xs:sequence>
                <xs:element name="item" maxOccurs="unbounded">
                  <xs:complexType>
                    <xs:attribute name="price" type="xs:decimal" use="required"/>
                  </xs:complexType>
                </xs:element>
              </xs:sequence>
              <xs:attribute name="total" type="xs:decimal" use="required"/>
              <xs:assert test="@total = sum(item/@price)"/>
            </xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private const string GoodOrder = "<order total='30.5'><item price='10'/><item price='20.5'/></order>";

    private const string BadOrder = "<order total='31'><item price='10'/><item price='abc'/></order>";

    [TestMethod]
    public void TheQuickStartWorks()
    {
        var schema = XsdSchema.Compile([XsdSchemaSource.OfText(OrderXsd, null)], XsdVersion.V11, null);

        Assert.IsTrue(schema.ValidateText(GoodOrder).Valid);

        var result = schema.ValidateText(BadOrder);
        Assert.IsFalse(result.Valid);
        List<string> lines = [];
        foreach (var error in result.Errors)
            lines.Add($"{error.Line}:{error.Column} {error.Code}: {error.Message}");
        Assert.HasCount(2, lines, string.Join("\n", lines));
        Assert.AreEqual("1:2 cvc-assertion: assertion failed on order", lines[0]);
        Assert.AreEqual("1:38 cvc-datatype-valid: \"abc\" is not a valid xs:decimal", lines[1]);
    }

    [TestMethod]
    public void XsdVersion10RefusesAnAssertion()
    {
        Assert.ThrowsExactly<XsdInvalidException>(() => XsdSchema.Compile([XsdSchemaSource.OfText(OrderXsd, null)], XsdVersion.V10, null));
    }

    [TestMethod]
    public void ConditionalTypeAssignmentPicksTheType()
    {
        const string Xsd = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
              <xs:complexType name="amount">
                <xs:simpleContent>
                  <xs:extension base="xs:decimal">
                    <xs:attribute name="unit" type="xs:string"/>
                  </xs:extension>
                </xs:simpleContent>
              </xs:complexType>
              <xs:complexType name="pieces">
                <xs:simpleContent>
                  <xs:restriction base="amount">
                    <xs:fractionDigits value="0"/>
                  </xs:restriction>
                </xs:simpleContent>
              </xs:complexType>
              <xs:element name="amount" type="amount">
                <xs:alternative test="@unit = 'pieces'" type="pieces"/>
              </xs:element>
            </xs:schema>
            """;
        var schema = XsdSchema.Compile([XsdSchemaSource.OfText(Xsd, null)], XsdVersion.V11, null);

        Assert.IsTrue(schema.ValidateText("<amount unit='kg'>2.5</amount>").Valid);
        Assert.IsFalse(schema.ValidateText("<amount unit='pieces'>2.5</amount>").Valid);
    }

    [TestMethod]
    public void FilesAreReadOnlyFromTheFoldersAllowed()
    {
        var dir = Directory.CreateTempSubdirectory("xena-readme-").FullName;
        try
        {
            var schemas = Directory.CreateDirectory(Path.Combine(dir, "schemas")).FullName;
            File.WriteAllText(Path.Combine(schemas, "order.xsd"), OrderXsd);
            File.WriteAllText(Path.Combine(dir, "order.xml"), BadOrder);

            var options = new XsdCompileOptions().SetFileAccess(XsdFileAccess.ConfinedTo(schemas));
            var schema = XsdSchema.CompileFiles([Path.Combine(schemas, "order.xsd")], XsdVersion.V11, options);
            var result = schema.Validate(Path.Combine(dir, "order.xml"), new XsdValidationOptions().SetMaxErrors(1));

            Assert.IsFalse(result.Valid);
            Assert.HasCount(1, result.Errors);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [TestMethod]
    public void SchemaAwareXPathSeesTheTypes()
    {
        var schema = XsdSchema.Compile([XsdSchemaSource.OfText(OrderXsd, null)], XsdVersion.V11, null);
        IXdmSchemaSet set = XsdSchemaProvider.CreateSchemaSet(schema);

        var document = Xena.XPath.Xdm.XdmParser.Parse(GoodOrder);
        set.ValidateDocument(document);

        var xpath = XPathCompiler.Compile("sum(//item/@price) instance of xs:decimal", new StaticContext().SetSchemaSet(set));
        Assert.IsTrue(xpath.EvaluateEffectiveBooleanValue(xpath.CreateDynamicContext().WithFocus(document, 1, 1)));

        Assert.ThrowsExactly<XdmValidationException>(() => set.ValidateDocument(Xena.XPath.Xdm.XdmParser.Parse(BadOrder)));
    }

    [TestMethod]
    public void TheComponentModelIsRead()
    {
        var schema = XsdSchema.Compile([XsdSchemaSource.OfText(OrderXsd, null)], XsdVersion.V11, null);
        var order = schema.View.GetElement(new XsdName("", "order"))!;

        Assert.AreEqual("order", order.Name.Local);
        Assert.IsFalse(order.Type.IsSimple);
        Assert.AreEqual("order", string.Join(", ", schema.View.AllGlobalElements.Select(e => e.Name.Local)));
    }
}
