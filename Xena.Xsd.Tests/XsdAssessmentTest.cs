// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>Test class for XsdValidationOptions).</summary>
[TestClass]
public sealed class XsdAssessmentTest
{
    private const string Ns = "urn:test";
    private static readonly string Schema = "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' xmlns:t='" +
        Ns +
        "' targetNamespace='" +
        Ns +
        "' elementFormDefault='qualified'>" +
        "<xs:simpleType name='Amount'><xs:restriction base='xs:decimal'>" +
        "<xs:minInclusive value='0'/><xs:fractionDigits value='2'/>" +
        "</xs:restriction></xs:simpleType>" +
        "<xs:complexType name='Base'><xs:simpleContent><xs:extension base='xs:string'/>" +
        "</xs:simpleContent></xs:complexType>" +
        "<xs:complexType name='Derived'><xs:simpleContent><xs:restriction base='t:Base'>" +
        "<xs:maxLength value='3'/></xs:restriction></xs:simpleContent></xs:complexType>" +
        "<xs:element name='doc'><xs:complexType><xs:sequence>" +
        "<xs:element name='amount' type='t:Amount'/>" +
        "<xs:element name='item'><xs:complexType>" +
        "<xs:attribute name='qty' type='xs:positiveInteger'/>" +
        "</xs:complexType></xs:element>" +
        "<xs:element name='val' type='t:Base'/>" +
        "</xs:sequence></xs:complexType></xs:element>" +
        "</xs:schema>";

    private static XsdSchema SchemaImpl()
    {
        return XsdSchema.Compile([XsdSchemaSource.OfText(Schema, null)], XsdVersion.V10, null);
    }

    private static List<int> Path(params int[] indices)
    {
        List<int> ret = new();
        foreach (var n in indices)
            ret.Add((n));
        return ret;
    }

    [TestMethod]

    public void TestValid()
    {
        string instance = "<doc xmlns='" +
            Ns +
            "' xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance'>\n" +
            "  <!-- text, comments and PIs do not count -->\n" +
            "  <amount>12.50</amount><?pi x?>\n" +
            "  <item qty='3'/>\n" +
            "  <val xsi:type='Derived'>abc</val>\n" +
            "</doc>";
        XsdAssessment assessment = SchemaImpl().AssessText(instance, new XsdValidationOptions());
        Assert.IsTrue(assessment.Result.Valid, assessment.Result.Errors.ToString());

        List<XsdNodeType> types = assessment.NodeTypes;
        Assert.AreEqual(5, types.Count, types.ToString());

        // The document element with its anonymous type
        Assert.AreSequenceEqual(Path(0), types[0].ElementPath);
        Assert.IsFalse(types[0].IsAttribute);
        Assert.IsFalse(types[0].Type.IsSimple);

        // The facets of the named simple type
        XsdNodeType amount = types[1];
        Assert.AreSequenceEqual(Path(0, 0), amount.ElementPath);
        XsdSimpleTypeView amountType = (XsdSimpleTypeView)amount.Type;
        Assert.AreEqual(new XsdName(Ns, "Amount"), amountType.Name);
        Assert.AreEqual("0", amountType.Facets.MinInclusive);
        Assert.AreEqual((2), amountType.Facets.FractionDigits);
        // The local element declaration it was assessed against
        Assert.AreEqual(new XsdName(Ns, "amount"), amount.Declaration!.Name);
        Assert.IsFalse(amount.Declaration.IsNillable);

        // An attribute follows its element
        Assert.AreSequenceEqual(Path(0, 1), types[2].ElementPath);
        Assert.IsNull(types[2].Attribute);
        XsdNodeType qty = types[3];
        Assert.AreSequenceEqual(Path(0, 1), qty.ElementPath);
        Assert.AreEqual(new XsdName("", "qty"), qty.Attribute);
        Assert.IsNull(qty.Declaration);
        Assert.AreEqual(new XsdName(XsdConstants.NsXs, "positiveInteger"), ((XsdSimpleTypeView)qty.Type).Name);

        // xsi:type is resolved: the derived type governs, not the declared one
        XsdNodeType val = types[4];
        Assert.AreSequenceEqual(Path(0, 2), val.ElementPath);
        Assert.AreEqual(new XsdName(Ns, "Derived"), ((XsdComplexTypeView)val.Type).Name);
    }

    [TestMethod]

    public void TestEffectiveFacets()
    {
        string schemaText = "<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:element name='d'><xs:complexType><xs:sequence>" +
            "<xs:element name='b' type='xs:byte'/>" +
            "<xs:element name='p' type='xs:positiveInteger'/>" +
            "<xs:element name='i' type='xs:integer'/>" +
            "<xs:element name='u' type='xs:unsignedLong'/>" +
            "<xs:element name='r'><xs:simpleType><xs:restriction base='xs:int'>" +
            "<xs:maxExclusive value='10'/></xs:restriction></xs:simpleType></xs:element>" +
            "<xs:element name='m'><xs:simpleType><xs:restriction base='xs:decimal'>" +
            "<xs:minInclusive value='0'/></xs:restriction></xs:simpleType></xs:element>" +
            "</xs:sequence></xs:complexType></xs:element></xs:schema>";
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(schemaText, null)], XsdVersion.V10, null);
        List<XsdNodeType> types = schema.AssessText("<d><b>1</b><p>1</p><i>1</i><u>1</u><r>1</r><m>1</m></d>", new XsdValidationOptions())
                                                                                                          .NodeTypes;
        Assert.AreEqual(7, types.Count);

        XsdSimpleTypeView @byte = (XsdSimpleTypeView)types[1].Type;
        // The declared facets do not contain the built-in ones
        Assert.IsNull(@byte.Facets.MinInclusive);
        Assert.AreEqual("-128", @byte.EffectiveFacets.MinInclusive);
        Assert.AreEqual("127", @byte.EffectiveFacets.MaxInclusive);
        Assert.AreEqual((0), @byte.EffectiveFacets.FractionDigits);

        XsdFacetsView positive = ((XsdSimpleTypeView)types[2].Type).EffectiveFacets;
        Assert.AreEqual("1", positive.MinInclusive);
        Assert.IsNull(positive.MaxInclusive);

        XsdFacetsView integer = ((XsdSimpleTypeView)types[3].Type).EffectiveFacets;
        Assert.IsNull(integer.MinInclusive);
        Assert.IsNull(integer.MaxInclusive);
        Assert.AreEqual((0), integer.FractionDigits);

        Assert.AreEqual("18446744073709551615", ((XsdSimpleTypeView)types[4].Type).EffectiveFacets.MaxInclusive);

        // A declared exclusive bound replaces the built-in inclusive one of its side only
        XsdFacetsView restricted = ((XsdSimpleTypeView)types[5].Type).EffectiveFacets;
        Assert.AreEqual("-2147483648", restricted.MinInclusive);
        Assert.IsNull(restricted.MaxInclusive);
        Assert.AreEqual("10", restricted.MaxExclusive);

        // Not an integer type: unchanged
        XsdSimpleTypeView @decimal = (XsdSimpleTypeView)types[6].Type;
        Assert.AreEqual(@decimal.Facets, @decimal.EffectiveFacets);
    }

    [TestMethod]

    public void TestValueCheck()
    {
        XsdSimpleTypeView? amount = (XsdSimpleTypeView)SchemaImpl().View.GetType(new XsdName(Ns, "Amount"))!;
        Assert.IsTrue(amount!.IsValidValue("12.50"));
        // whiteSpace collapse is applied
        Assert.IsTrue(amount.IsValidValue(" 1 "));
        Assert.IsFalse(amount.IsValidValue("-1"));
        Assert.IsFalse(amount.IsValidValue("1.234"));
        Assert.IsFalse(amount.IsValidValue("abc"));
        Assert.AreEqual("cvc-minInclusive-valid", amount.GetValueError("-1")!.Code);
    }

    [TestMethod]

    public void TestInvalid()
    {
        // The amount is invalid, the validation continues and still reports the following nodes
        XsdAssessment assessment = SchemaImpl().AssessText("<doc xmlns='" +
            Ns +
            "'><amount>-1</amount><item qty='3'/><val>x</val></doc>", new XsdValidationOptions());
        Assert.IsFalse(assessment.Result.Valid);
        Assert.AreEqual(1, assessment.Result.Errors.Count);
        Assert.AreEqual(5, assessment.NodeTypes.Count);
        Assert.AreEqual(new XsdName(Ns, "Base"), ((XsdComplexTypeView)assessment.NodeTypes[4].Type).Name);

        // Not well-formed: no types
        XsdAssessment broken = SchemaImpl().AssessText("<doc", new XsdValidationOptions());
        Assert.IsFalse(broken.Result.Valid);
        Assert.IsTrue(broken.NodeTypes.Count == 0);
    }
}
