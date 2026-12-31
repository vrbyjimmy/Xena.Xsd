// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Xdm;

namespace Xena.Xsd.Tests;

/// <summary>
/// Tests for XsdValidationOptions) and
/// XsdValidationOptions): a parsed document gives the result
/// of its text.
/// </summary>
[TestClass]
public sealed class XsdValidateNodeTest
{
    private static readonly string Schema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
        "<xs:element name=\"order\"><xs:complexType><xs:sequence>" +
        "<xs:element ref=\"line\" maxOccurs=\"unbounded\"/>" +
        "</xs:sequence><xs:attribute name=\"date\" type=\"xs:date\"/></xs:complexType>" +
        "<xs:key name=\"k\"><xs:selector xpath=\"line\"/><xs:field xpath=\"@no\"/></xs:key>" +
        "</xs:element>" +
        "<xs:element name=\"line\"><xs:complexType><xs:simpleContent>" +
        "<xs:extension base=\"xs:decimal\"><xs:attribute name=\"no\" type=\"xs:int\" use=\"required\"/>" +
        "</xs:extension></xs:simpleContent></xs:complexType></xs:element>" +
        "</xs:schema>";

    /// <summary>Invalid three times: a date, a decimal and an int.</summary>
    private static readonly string Invalid = "<order date=\"2024-02-30\">\n" +
        "  <line no=\"1\">1.5</line>\n" +
        "  <line no=\"2\">x</line>\n" +
        "  <line no=\"y\">2</line>\n" +
        "</order>";

    private const string Valid = "<order date=\"2024-02-29\"><line no=\"1\">1.5</line><line no=\"2\">2</line></order>";

    private static XsdSchema CompileImpl(string schema)
    {
        return XsdSchema.Compile([XsdSchemaSource.OfText(schema, null)], XsdVersion.V11, new XsdCompileOptions().SetFileAccess(XsdFileAccess.None));
    }

    private static IXdmNode ParseImpl(string xml, bool locations)
    {
        return TestXml.Parse(locations, xml);
    }


    internal static List<string> GetUnlocated(XsdValidationResult result)
    {
        List<string> ret = new();
        foreach (var error in result.Errors)
            ret.Add(error.Code +
                "|" +
                error.Message +
                "|" +
                error.Rule +
                "|" +
                error.Path +
                "|" +
                error.Kind +
                "|" +
                error.Particle);
        ret.Sort(StringComparer.Ordinal);
        return ret;
    }


    internal static List<string> GetNodeTypes(XsdAssessment assessment)
    {
        List<string> ret = new();
        foreach (var nodeType in assessment.NodeTypes)
            ret.Add(JavaExtensions.JavaString(nodeType.ElementPath) +
                (nodeType.IsAttribute ? "@" + nodeType.Attribute : "") +
                " " +
                nodeType.Type.Name +
                " " +
                (nodeType.Declaration == null ? "-" : nodeType.Declaration.Name));
        return ret;
    }

    [TestMethod]

    public void TestLocatedTreeGivesResultOfText()
    {
        XsdSchema schema = CompileImpl(Schema);
        XsdValidationOptions options = new XsdValidationOptions();
        XsdValidationResult text = schema.ValidateText(Invalid, options);
        Assert.IsFalse(text.Valid);
        Assert.AreEqual(3, text.Errors.Count, text.Errors.ToString());
        XsdValidationResult node = schema.ValidateNode(ParseImpl(Invalid, true), options);
        Assert.AreEqual(text, node);
        Assert.IsTrue(node.Errors.FirstOrNull()!.Line > 0);
        Assert.IsTrue(schema.ValidateNode(ParseImpl(Valid, true)).Valid);
    }

    [TestMethod]

    public void TestTreeWithoutLocationsHasNoPositions()
    {
        XsdSchema schema = CompileImpl(Schema);
        XsdValidationOptions options = new XsdValidationOptions();
        XsdValidationResult text = schema.ValidateText(Invalid, options);
        XsdValidationResult node = schema.ValidateNode(ParseImpl(Invalid, false), options);
        Assert.IsFalse(node.Valid);
        foreach (var error in node.Errors)
        {
            Assert.AreEqual(0, error.Line);
            Assert.AreEqual(0, error.Column);
        }
        Assert.AreSequenceEqual(GetUnlocated(text), GetUnlocated(node));
    }

    [TestMethod]

    public void TestDomTree()
    {
        XsdSchema schema = CompileImpl(Schema);
        foreach (var xml in new string[] { Invalid, Valid })
        {
            IXdmNode tree = XdmParser.Parse(System.Xml.Linq.XDocument.Parse(xml, System.Xml.Linq.LoadOptions.PreserveWhitespace));
            Assert.IsTrue(tree.IsDocumentOrderAssigned);
            XsdValidationResult text = schema.ValidateText(xml);
            XsdValidationResult node = schema.ValidateNode(tree);
            Assert.IsTrue(text.Valid == node.Valid);
            Assert.AreSequenceEqual(GetUnlocated(text), GetUnlocated(node));
        }
    }

    [TestMethod]

    public void TestUnnumberedTreeIsNotWritten()
    {
        XsdSchema schema = CompileImpl(Schema);
        IXdmNode doc = ParseImpl(Invalid, true);
        // A structural change drops the numbering; the content is unchanged afterwards
        IXdmNode comment = IXdmNode.CreateComment("c");
        doc.AppendChild(comment);
        doc.RemoveChild(comment);
        Assert.IsFalse(doc.IsDocumentOrderAssigned);
        XsdValidationResult node = schema.ValidateNode(doc);
        // The copy keeps the locations
        Assert.AreEqual(schema.ValidateText(Invalid), node);
        Assert.IsFalse(doc.IsDocumentOrderAssigned);
        Assert.AreSequenceEqual(GetNodeTypes(schema.AssessText(Invalid, new XsdValidationOptions())), GetNodeTypes(schema.AssessNode(doc, new XsdValidationOptions())));
        Assert.IsFalse(doc.IsDocumentOrderAssigned);
    }

    [TestMethod]

    public void TestFactoryBuiltTree()
    {
        XsdSchema schema = CompileImpl(Schema);
        IXdmNode order = IXdmNode.CreateElement(new XdmQName("order"));
        for (int i = 0; i < 2; i++)
        {
            IXdmNode line = IXdmNode.CreateElement(new XdmQName("line"));
            line.AddAttribute(IXdmNode.CreateAttribute(new XdmQName("no"), "7"));
            line.AppendChild(IXdmNode.CreateText("1"));
            order.AppendChild(line);
        }
        // A parentless element is the validation root
        XsdValidationResult result = schema.ValidateNode(order);
        Assert.IsFalse(result.Valid);
        Assert.AreEqual(1, result.Errors.Count);
        Assert.AreEqual(0, result.Errors.FirstOrNull()!.Line);
        Assert.IsFalse(order.IsDocumentOrderAssigned);
    }

    [TestMethod]

    public void TestElementAsValidationRoot()
    {
        XsdSchema schema = CompileImpl(Schema);
        IXdmNode doc = ParseImpl(Invalid, true);
        IXdmNode? order = XsdNodes.RootElement(doc);
        // The document element gives the result of the document
        Assert.AreEqual(schema.ValidateNode(doc), schema.ValidateNode(order!));
        // A nested element: only its subtree is assessed, paths are those of the document
        IXdmNode thirdLine = order!.GetChildAtIndex(5);
        Assert.AreEqual("line", thirdLine.Name!.LocalName);
        XsdValidationResult line = schema.ValidateNode(thirdLine);
        Assert.IsFalse(line.Valid);
        Assert.AreEqual(1, line.Errors.Count);
        XsdError error = line.Errors.FirstOrNull()!;
        Assert.AreEqual("/order[1]/line[3]", error.Path);
        Assert.AreEqual(4, error.Line);
        Assert.IsTrue(schema.ValidateNode(order.GetChildAtIndex(1)).Valid);
        // The positions of the assessment are those of the tree
        List<string> types = GetNodeTypes(schema.AssessNode(thirdLine, new XsdValidationOptions()));
        Assert.IsFalse(types.Count == 0);
        Assert.IsTrue(types.FirstOrNull()!.StartsWith("[0, 2] ", StringComparison.Ordinal), types.FirstOrNull());
    }

    [TestMethod]

    public void TestAssessNodeMatchesAssessText()
    {
        XsdSchema schema = CompileImpl(Schema);
        XsdValidationOptions options = new XsdValidationOptions();
        foreach (var xml in new string[] { Invalid, Valid })
        {
            XsdAssessment text = schema.AssessText(xml, options);
            XsdAssessment node = schema.AssessNode(ParseImpl(xml, true), options);
            Assert.AreEqual(text.Result, node.Result);
            Assert.AreSequenceEqual(GetNodeTypes(text), GetNodeTypes(node), xml);
            Assert.IsFalse(GetNodeTypes(node).IsEmpty);
        }
    }

    [TestMethod]

    public void TestOtherNodesAreRefused()
    {
        XsdSchema schema = CompileImpl(Schema);
        IXdmNode doc = ParseImpl(Valid, false);
        IXdmNode attr = XsdNodes.RootElement(doc)!.GetAttributeAtIndex(0);
        try
        {
            schema.ValidateNode(attr);
            Assert.Fail();
        }
        catch (ArgumentException)
        {
            // expected
        }
        XsdValidationResult empty = schema.ValidateNode(IXdmNode.CreateDocument());
        Assert.IsFalse(empty.Valid);
        Assert.AreEqual("no document element", empty.Errors.FirstOrNull()!.Message);
    }

    [TestMethod]

    public void TestSchemaLocationHintsFromBaseUri()
    {
        string dir = TestFiles.CreateTempDirectory("xsd-node");
        try
        {
            string xsd = dir.Resolve("order.xsd");
            File.WriteAllText(xsd, Schema);
            string xml = dir.Resolve("order.xml");
            File.WriteAllText(xml, Valid.Replace("<order ", "<order xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:noNamespaceSchemaLocation=\"order.xsd\" "));
            // The empty schema set: only the hints can supply declarations
            XsdSchema empty = XsdSchema.Compile(new(), XsdVersion.V11, new XsdCompileOptions().SetFileAccess(XsdFileAccess.LocalFiles));
            IXdmNode doc = TestXml.ParseFile(true, xml);
            XsdValidationOptions follow = new XsdValidationOptions().SetFollowSchemaLocationHints(true);
            XsdValidationOptions ignore = new XsdValidationOptions().SetFollowSchemaLocationHints(false);
            Assert.IsTrue(empty.Validate(xml, follow).Valid);
            Assert.AreEqual(empty.Validate(xml, follow), empty.ValidateNode(doc, follow));
            Assert.AreEqual(empty.Validate(xml, ignore), empty.ValidateNode(doc, ignore));
            Assert.IsFalse(empty.ValidateNode(doc, ignore).Valid);
            // Without a document URI the hint cannot be resolved
            IXdmNode noUri = TestXml.Parse(true, File.ReadAllText(xml));
            Assert.IsFalse(empty.ValidateNode(noUri, follow).Valid);
        }
        finally
        {
            foreach (var name in new string[] { "order.xsd", "order.xml" })
                TestFiles.DeleteIfExists(dir.Resolve(name));
            TestFiles.DeleteIfExists(dir);
        }
    }

    [TestMethod]

    public void TestConcurrentValidationsOfOneTree()
    {
        XsdSchema schema = CompileImpl(Schema);
        IXdmNode doc = ParseImpl(Invalid, true);
        XsdValidationResult expected = schema.ValidateText(Invalid);
        {
            List<Task<XsdValidationResult>> futures = new();
            for (int i = 0; i < 32; i++)
                futures.Add(Task.Run(() => schema.ValidateNode(doc)));
            foreach (var future in futures)
            {
                XsdValidationResult result = future.Result;
                Assert.IsNotNull(result);
                Assert.AreEqual(expected, result);
            }
        }
    }
}
