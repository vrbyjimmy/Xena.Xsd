// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Xdm;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// The compile-time half of identity constraints: the selector/field XPath
/// subset of XSD Part 1 section 3.11.6 (go-xslt
/// <code>TestIdentityXPathSubset</code>) and the constraint cross-checks.
/// </summary>
[TestClass]
public sealed class XsdIdentityCompilerTest
{
    private static readonly string[][] Cases = [ [ "a", ".", "true" ],
                                                                                            [ "a/b", "@x", "true" ],
                                                                                            [ ".//a", "c/@x", "true" ],
                                                                                            [ "a | .//b", "@x | c", "true" ],
                                                                                            [ "p:a/p:*", "@p:x", "true" ],
                                                                                            [ "child::a", "attribute::x", "true" ],
                                                                                            [ " a ", " @x ", "true" ],
                                                                                            [ "*", "@*", "true" ],
                                                                                            [ "/a", ".", "false" ],
                                                                                            [ "//a", ".", "false" ],
                                                                                            [ "a[1]", ".", "false" ],
                                                                                            [ "a/..", ".", "false" ],
                                                                                            [ "@x", ".", "false" ],
                                                                                            [ "a/@x", ".", "false" ],
                                                                                            [ "a", "@x/b", "false" ],
                                                                                            [ "a", "text()", "false" ],
                                                                                            [ "a", "q:x", "false" ],
                                                                                            [ "a", "", "false" ],
                                                                                            [ "descendant::a", ".", "false" ],
                                                                                            [ "a", "./@x/.", "false" ],
                                                                                            [ "a|", ".", "false" ] ];

    private static string SchemaImpl(string selector, string field)
    {
        return "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:p=\"urn:p\">\n" +
            "  <xs:element name=\"r\"><xs:complexType><xs:sequence><xs:any processContents=\"skip\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType>\n" +
            "  <xs:unique name=\"u\"><xs:selector xpath=\"" +
            selector +
            "\"/><xs:field xpath=\"" +
            field +
            "\"/></xs:unique></xs:element></xs:schema>";
    }

    private static bool IsValidXPath(string expr, bool field, IXdmNode node)
    {
        try
        {
            XsdIdentityCompiler.ValidateIdentityXPath(expr, field, node);
            return true;
        }
        catch (XsdInvalidException)
        {
            return false;
        }
    }

    [TestMethod]

    public void TestXPathSubsetGrammar()
    {
        IXdmNode doc = TestXml.Parse(false, "<x xmlns:p=\"urn:p\"/>");
        IXdmNode? node = XsdNodes.RootElement(doc);
        foreach (string[] @case in Cases)
        {
            bool expected = bool.Parse(@case[2]);
            bool valid = IsValidXPath(@case[0], false, node!) && IsValidXPath(@case[1], true, node!);
            Assert.AreEqual((expected), (valid), @case[0] + " ; " + @case[1]);
        }
    }

    [TestMethod]

    public void TestXPathSubsetInSchema()
    {
        int decided = 0;
        foreach (string[] @case in Cases)
            foreach (var version in new XsdVersion[] { XsdVersion.V10, XsdVersion.V11 })
            {
                Compiled compiled = XsdTestSupport.Compile(SchemaImpl(@case[0], @case[1]), null, version);
                if (compiled.Verdict == Verdict.Unsupported)
                    continue;
                decided++;
                bool expected = bool.Parse(@case[2]);
                Assert.AreEqual((expected), (compiled.Verdict == Verdict.Valid), @case[0] + " ; " + @case[1] + "/" + version.ID + ": " + compiled.Message);
            }
        // Every invalid form is rejected by the loader itself
        Assert.IsTrue(decided >= 26);
    }

    [TestMethod]

    public void TestCompiledConstraints()
    {
        // No complex type: the loader alone decides this schema
        string schema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:t=\"urn:t\" targetNamespace=\"urn:t\">\n" +
            "  <xs:element name=\"e\">\n" +
            "    <xs:key name=\"k\"><xs:selector xpath=\"t:a\"/><xs:field xpath=\"@id\"/></xs:key>\n" +
            "    <xs:keyref name=\"r\" refer=\"t:k\"><xs:selector xpath=\".//t:b\"/><xs:field xpath=\"@ref\"/></xs:keyref>\n" +
            "  </xs:element>\n" +
            "</xs:schema>";
        Compiled compiled = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        XsdElementDecl? decl = compiled.Schema!.elements.Get(new XsdName("urn:t", "e"));
        Assert.AreEqual(2, decl!.constraints.Count);
        XsdIdentityConstraint key = decl.constraints[0];
        Assert.AreEqual("key", key.kind);
        Assert.AreEqual(new XsdName("urn:t", "k"), key.name);
        Assert.AreEqual("t:a", key.selectorSrc);
        Assert.AreEqual("[@id]", JavaExtensions.JavaString(key.fieldRaw));
        XsdIdentityConstraint @ref = decl.constraints[1];
        Assert.AreEqual(new XsdName("urn:t", "k"), @ref.refer);
        Assert.AreNotSame(key.selector, @ref.selector);
        // A keyref must refer to a key or unique with as many fields
        Compiled bad = XsdTestSupport.Compile(schema.Replace("refer=\"t:k\"", "refer=\"t:r\""), null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Invalid, bad.Verdict);
        // The XSD 1.1 @ref form is a 1.0 schema error
        Compiled refForm = XsdTestSupport.Compile(schema.Replace("<xs:keyref name=\"r\" refer=\"t:k\"><xs:selector xpath=\".//t:b\"/><xs:field xpath=\"@ref\"/></xs:keyref>", "<xs:key ref=\"t:k\"/>"), null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Invalid, refForm.Verdict);
        // Identity-constraint names are unique across the schema, also in a
        // declaration no global element reaches: under 1.0 by the property table
        // of section 3.11.1 (c-props-correct.1; clause 2 of sch-props-correct does
        // not list identity-constraint definitions), under 1.1 by
        // sch-props-correct.2
        Compiled dup = XsdTestSupport.Compile(schema.Replace("</xs:schema>", "<xs:complexType name=\"unused\"><xs:sequence><xs:element name=\"x\">" +
            "<xs:unique name=\"k\"><xs:selector xpath=\".\"/><xs:field xpath=\"@id\"/>" +
            "</xs:unique></xs:element></xs:sequence></xs:complexType></xs:schema>"), null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Invalid, dup.Verdict);
        Assert.IsTrue(dup.Message!.Contains("c-props-correct.1"), dup.Message);
    }
}
