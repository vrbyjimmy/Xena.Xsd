// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath;
using Xena.XPath.Context;
using Xena.XPath.Ops;
using Xena.XPath.Xdm;
using Xena.XPath.Xdm.Schema;

namespace Xena.Xsd.Tests;

/// <summary>
/// Test the constructor functions of user-defined simple types (XPath 3.1
/// section 3.14.4) with a schema set of XsdSchemaProvider.
/// </summary>
[TestClass]
public sealed class XsdUserTypeConstructorTest
{
    private static readonly string Schema = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:t">
        <xs:simpleType name="small"><xs:restriction base="xs:integer"><xs:maxInclusive value="9"/></xs:restriction></xs:simpleType>
        <xs:simpleType name="intList"><xs:list itemType="xs:integer"/></xs:simpleType>
        </xs:schema>
        """;

    private static readonly IXdmSchemaSet SchemaSet = XsdSchemaProvider.CreateSchemaSet(XsdSchema.Compile([XsdSchemaSource.OfText(Schema, null)], XsdVersion.V10, null));

    private static string Eval(string expr)
    {
        StaticContext @static = new StaticContext();
        @static.DeclareNamespace("t", "urn:t");
        @static.SetSchemaSet(SchemaSet);
        CompiledXPath compiled = XPathCompiler.Compile(expr, @static);
        StringBuilder sb = new StringBuilder();
        foreach (var item in compiled.Evaluate(compiled.CreateDynamicContext()))
        {
            if (sb.Length != 0)
                sb.Append(' ');
            sb.Append(Atomizer.GetStringValue(item));
        }
        return sb.ToString();
    }

    [TestMethod]

    public void TestCallAndReference()
    {
        Assert.AreEqual("7 true", Eval("let $v := t:small('7') return ($v, $v instance of xs:integer)"));
        Assert.AreEqual("7", Eval("t:small#1('7')"));
        Assert.AreEqual("7", Eval("'7' => t:small()"));
    }

    [TestMethod]

    public void TestPartialApplication()
    {
        // A placeholder argument makes a partial application (XPath 3.1 section
        // 3.1.5.1), not a cast of the placeholder
        Assert.AreEqual("7 true", Eval("let $v := t:small(?)('7') return ($v, $v instance of xs:integer)"));
        Assert.AreEqual("1 2 3", Eval("('1', '2', '3') ! t:small(?)(.)"));
        Assert.AreEqual("1 2", Eval("t:intList(?)('1 2')"));
        Assert.AreEqual("1", Eval("function-arity(t:small(?))"));
        try
        {
            Eval("t:small(?)('12')");
            Assert.Fail("12 is above maxInclusive");
        }
        catch (XPathException ex)
        {
            Assert.AreEqual("FORG0001", ex.Code);
        }
    }
}
