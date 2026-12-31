// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Xdm;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for the public entry points of XsdSchema:
/// robustness of XsdSchema.compile and
/// XsdValidationOptions) against mutated
/// schema and instance documents (only the documented outcomes, never a runtime
/// exception of the implementation), and the stability of the node positions of
/// XsdValidationOptions), which XMLPerm
/// relies on. The tree entry points
/// XsdValidationOptions) and
/// XsdValidationOptions) must give the
/// results of the text.
/// </summary>
[TestClass]
public sealed class XsdSchemaPropertyTest
{
    private static readonly string OrderSchema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
        "<xs:element name=\"order\"><xs:complexType><xs:sequence>" +
        "<xs:element name=\"id\" type=\"code\"/>" +
        "<xs:element name=\"line\" maxOccurs=\"unbounded\"><xs:complexType>" +
        "<xs:simpleContent><xs:extension base=\"xs:decimal\">" +
        "<xs:attribute name=\"qty\" type=\"xs:positiveInteger\" use=\"required\"/>" +
        "</xs:extension></xs:simpleContent></xs:complexType></xs:element>" +
        "<xs:choice minOccurs=\"0\"><xs:element name=\"note\" type=\"xs:string\"/>" +
        "<xs:element name=\"tags\" type=\"tagList\"/></xs:choice>" +
        "<xs:any namespace=\"##other\" processContents=\"lax\" minOccurs=\"0\"/>" +
        "</xs:sequence>" +
        "<xs:attribute name=\"date\" type=\"xs:date\"/>" +
        "<xs:attribute name=\"kind\" type=\"kind\" default=\"std\"/>" +
        "</xs:complexType>" +
        "<xs:key name=\"k\"><xs:selector xpath=\"line\"/><xs:field xpath=\"@qty\"/></xs:key>" +
        "</xs:element>" +
        "<xs:simpleType name=\"code\"><xs:restriction base=\"xs:token\">" +
        "<xs:pattern value=\"[A-Z]{2}-\\d{3}\"/></xs:restriction></xs:simpleType>" +
        "<xs:simpleType name=\"tagList\"><xs:list itemType=\"xs:NCName\"/></xs:simpleType>" +
        "<xs:simpleType name=\"kind\"><xs:union memberTypes=\"xs:int\"><xs:simpleType>" +
        "<xs:restriction base=\"xs:string\"><xs:enumeration value=\"std\"/>" +
        "<xs:enumeration value=\"exp\"/></xs:restriction></xs:simpleType></xs:union>" +
        "</xs:simpleType>" +
        "</xs:schema>";

    /// <summary>An XSD 1.1 schema with an assertion, a type alternative and open content.</summary>
    private static readonly string AssertSchema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
        "<xs:element name=\"order\"><xs:complexType>" +
        "<xs:openContent mode=\"interleave\"><xs:any namespace=\"##other\" processContents=\"skip\"/></xs:openContent>" +
        "<xs:sequence><xs:element name=\"line\" type=\"xs:int\" maxOccurs=\"3\"/>" +
        "<xs:element name=\"id\" minOccurs=\"0\" type=\"xs:anySimpleType\">" +
        "<xs:alternative test=\"@kind = 'n'\" type=\"xs:int\"/></xs:element>" +
        "</xs:sequence><xs:attribute name=\"max\" type=\"xs:int\"/>" +
        "<xs:assert test=\"every $l in line satisfies $l le (@max, 100)[1]\"/>" +
        "</xs:complexType></xs:element></xs:schema>";

    private static readonly string[] OrderInstances = { "<order date=\"2024-02-29\" kind=\"exp\"><id>AB-123</id>" +
        "<line qty=\"2\">1.50</line><line qty=\"3\">7</line>" +
        "<note>Hello</note></order>",
        "<order kind=\"42\"><!-- c --><id> XY-999 </id>" +
        "<line qty=\"1\">-0.5</line><tags>a b c</tags>" +
        "<x:foo xmlns:x=\"urn:x\" a=\"1\"><x:bar/></x:foo></order>",
        "<order><id>AB-12</id><line qty=\"0\">x</line><line qty=\"0\">1</line></order>" };

    /// <summary>
    /// The schema of .testAssessmentPositionsReferToNodes(): recursive mixed elements with an
    /// optional xs:int attribute.
    /// </summary>
    private static readonly string ItemSchema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
        "<xs:element name=\"item\" type=\"T\"/>" +
        "<xs:complexType name=\"T\" mixed=\"true\"><xs:sequence>" +
        "<xs:element ref=\"item\" minOccurs=\"0\" maxOccurs=\"unbounded\"/>" +
        "</xs:sequence><xs:attribute name=\"n\" type=\"xs:int\"/></xs:complexType>" +
        "</xs:schema>";

    /// <summary>Bytes that are meaningful in XML markup, for mutations that keep the document text-like.</summary>
    private static readonly byte[] XmlBytes = System.Text.Encoding.ASCII.GetBytes("<>/=\"' :&;!-?[]axn01#");

    /// <summary>A generated instance of .ITEM_SCHEMA with the positions it must report.</summary>
    private sealed record ItemInstance(string Xml, List<string> Expected, bool Valid)
    {}

    /// <summary>An element of an ItemInstance while it is built.</summary>
    private sealed class OpenElement
    {
        internal readonly List<int> path;
        internal int childElements;
        internal bool startTagOpen = true;
        internal bool hasAttribute;

        internal OpenElement(List<int> path)
        {
            this.path = path;
        }
    }

    private static XsdSchema CompileImpl(string schema, XsdVersion version)
    {
        return XsdSchema.Compile([XsdSchemaSource.OfText(schema, null)], version, new XsdCompileOptions().SetFileAccess(XsdFileAccess.None));
    }

    private static Generator<string> Mutated(params string[] seeds)
    {
        byte[] [] seedBytes = new byte[seeds.Length] [];
        for (int i = 0; i < seeds.Length; i++)
            seedBytes[i] = System.Text.Encoding.UTF8.GetBytes(seeds[i]);
        Generator<byte[]> valid = Generators.Of(seedBytes);
        sbyte[] xmlBytes = new sbyte[XmlBytes.Length];
        for (int i = 0; i < XmlBytes.Length; i++)
            xmlBytes[i] = (sbyte)XmlBytes[i];
        return Generators.OneOf(Generators.MutatedByteArrays(valid, Generators.Of(xmlBytes), 4), Generators.MutatedByteArrays(valid))
                                          .Map(bytes => System.Text.Encoding.UTF8.GetString(bytes));
    }


    private static IXdmNode? ResolveElement(IXdmNode document, List<int> path)
    {
        IXdmNode cur = document;
        foreach (var index in path)
        {
            IXdmNode? found = null;
            int element = 0;
            int count = cur.ChildCount;
            for (int i = 0; i < count && found == null; i++)
            {
                IXdmNode child = cur.GetChildAtIndex(i);
                if (child.Kind == XdmNodeKind.Element)
                {
                    if (element == index)
                        found = child;
                    element++;
                }
            }
            if (found == null)
                return null;
            cur = found;
        }
        return cur;
    }

    /// <summary>
    /// Check the documented contract of an assessment: the verdict equals that of validateText, an
    /// invalid result has errors, a valid one none, and every reported position path (and attribute)
    /// exists in the instance.
    /// </summary>
    private static void CheckAssessment(XsdSchema schema, string instance)
    {
        XsdValidationOptions options = new XsdValidationOptions();
        XsdValidationResult result;
        XsdAssessment assessment;
        try
        {
            result = schema.ValidateText(instance, options);
            assessment = schema.AssessText(instance, options);
        }
        catch (XsdUnsupportedException)
        {
            // Documented: no verdict
            return;
        }
        Assert.AreEqual((result.Valid), (result.Errors.Count == 0), instance);
        Assert.AreEqual((result.Valid), (assessment.Result.Valid), instance);
        Assert.AreEqual(result.Errors.Count, assessment.Result.Errors.Count, instance);
        if (assessment.NodeTypes.Count == 0)
            return;
        IXdmNode document;
        try
        {
            document = TestXml.Parse(false, instance);
        }
        catch (System.Xml.XmlException ex)
        {
            throw new AssertFailedException("Node types reported for a document that does not parse: " + instance, ex);
        }
        foreach (var nodeType in assessment.NodeTypes)
        {
            Assert.IsFalse(nodeType.ElementPath.Count == 0, instance);
            IXdmNode? element = ResolveElement(document, nodeType.ElementPath);
            Assert.IsNotNull(element, instance + " " + JavaExtensions.JavaString(nodeType.ElementPath));
            if (nodeType.IsAttribute)
                Assert.IsNotNull(element.GetAttribute(nodeType.Attribute!.Space, nodeType.Attribute.Local), instance + " " + JavaExtensions.JavaString(nodeType.ElementPath) + " " + nodeType.Attribute);
        }
    }

    /// <summary>
    /// The result of a validation, or the class name of the
    /// XsdUnsupportedException it threw (no verdict).
    /// </summary>
    private static object ResultOrFailure(Func<object> action)
    {
        try
        {
            return action();
        }
        catch (XsdUnsupportedException ex)
        {
            return ex.GetType().Name;
        }
    }

    /// <summary>
    /// Check that validating the parsed trees of an instance gives the result of
    /// its text: exactly with a located tree (also one whose numbering was
    /// dropped, which must stay unnumbered), without positions for a tree
    /// without locations and for the tree of a JDK DOM.
    /// </summary>
    private static void CheckNodeMatchesText(XsdSchema schema, string instance)
    {
        XsdValidationOptions options = new XsdValidationOptions();
        IXdmNode located;
        IXdmNode unlocated;
        try
        {
            located = TestXml.Parse(true, instance);
            unlocated = TestXml.Parse(false, instance);
        }
        catch (System.Xml.XmlException)
        {
            // Nothing to validate as a tree
            return;
        }
        object text = ResultOrFailure(() => schema.ValidateText(instance, options));
        Assert.AreEqual(text, ResultOrFailure(() => schema.ValidateNode(located, options)), instance);
        if (!(text is XsdValidationResult textResult))
            return;
        XsdAssessment textAssessment = schema.AssessText(instance, options);
        XsdAssessment nodeAssessment = schema.AssessNode(located, options);
        Assert.AreEqual(textAssessment.Result, nodeAssessment.Result, instance);
        Assert.AreSequenceEqual(XsdValidateNodeTest.GetNodeTypes(textAssessment), XsdValidateNodeTest.GetNodeTypes(nodeAssessment), instance);

        List<string> expected = XsdValidateNodeTest.GetUnlocated(textResult);
        XsdValidationResult noLocations = schema.ValidateNode(unlocated, options);
        Assert.AreSequenceEqual(expected, XsdValidateNodeTest.GetUnlocated(noLocations), instance);
        foreach (var error in noLocations.Errors)
            Assert.AreEqual(0, error.Line, instance);

        // A structural change drops the numbering: the validation reads a copy
        IXdmNode comment = IXdmNode.CreateComment("c");
        located.AppendChild(comment);
        located.RemoveChild(comment);
        Assert.AreEqual(textResult, schema.ValidateNode(located, options), instance);
        Assert.IsFalse(located.IsDocumentOrderAssigned, instance);

        IXdmNode fromDom;
        try
        {
            fromDom = XdmParser.Parse(System.Xml.Linq.XDocument.Parse(instance, System.Xml.Linq.LoadOptions.PreserveWhitespace));
        }
        catch (System.Xml.XmlException)
        {
            // The LINQ to XML parser refuses some texts the XdmParser accepts
            return;
        }
        Assert.AreSequenceEqual(expected, XsdValidateNodeTest.GetUnlocated(schema.ValidateNode(fromDom, options)), instance);
    }


    private static ItemInstance BuildItemInstance(List<int> ops, List<string> attrValues)
    {
        StringBuilder sb = new StringBuilder("<item");
        List<string> expected = new();
        List<OpenElement> stack = new();
        OpenElement root = new OpenElement([0]);
        stack.Add(root);
        expected.Add(JavaExtensions.JavaString(root.path));
        int attr = 0;
        bool valid = true;
        foreach (var op in ops)
        {
            int opCount = op;
            OpenElement? cur = stack.LastOrNull();
            if (opCount == 5)
            {
                if (cur!.startTagOpen && !cur.hasAttribute)
                {
                    string value = attrValues[attr % attrValues.Count];
                    attr++;
                    sb.Append(" n=\"").Append(value).Append('"');
                    cur.hasAttribute = true;
                    // The start tag is still open, so the element is the last entry and its attribute
                    // follows it directly
                    expected.Add(JavaExtensions.JavaString(cur.path) + "@n");
                    if (!value.Strip().Matches("[+-]?[0-9]{1,9}"))
                        valid = false;
                }
                continue;
            }
            if (cur!.startTagOpen)
            {
                sb.Append('>');
                cur.startTagOpen = false;
            }
            switch (opCount)
            {
                case 0:
                {
                    List<int> path = cur.path.Clone();
                    path.Add((cur.childElements++));
                    OpenElement child = new OpenElement(path);
                    stack.Add(child);
                    expected.Add(JavaExtensions.JavaString(path));
                    sb.Append("<item");
                    break;
                }
                case 1:
                    if (stack.Count > 1)
                    {
                        stack.RemoveLast();
                        sb.Append("</item>");
                    }
                    break;
                case 2:
                    sb.Append("text");
                    break;
                case 3:
                    sb.Append("<!--c-->");
                    break;
                default:
                    sb.Append("<?pi data?>");
                    break;
            }
        }
        while (stack.Count != 0)
        {
            OpenElement cur = stack.RemoveLast();
            sb.Append(cur.startTagOpen ? "/>" : "</item>");
        }
        return new ItemInstance(sb.ToString(), expected, valid);
    }

    /// <summary>
    /// Robustness property: a compile of a mutated schema document either succeeds or fails with
    /// XsdInvalidException or XsdUnsupportedException, under XSD 1.0 and 1.1; a schema
    /// that compiles validates the seed instances with a consistent result.
    /// </summary>
    [TestMethod]
    public void TestMutatedSchemaOnlyFailsAsDocumented()
    {
        new PropertyChecker().SetTries(400)
                                                    .ForAll(Mutated(OrderSchema, AssertSchema), Generators.Booleans(), (schemaText, v11) => {
                                                        XsdSchema schema;
                                                        try
                                                        {
                                                            schema = CompileImpl(schemaText, v11 ? XsdVersion.V11 : XsdVersion.V10);
                                                        }
                                                        catch (Exception ex) when (ex is XsdInvalidException || ex is XsdUnsupportedException)
                                                        {
                                                            // Documented outcomes
                                                            return;
                                                        }
                                                        foreach (var instance in OrderInstances)
                                                            CheckAssessment(schema, instance);
                                                    });
    }

    /// <summary>
    /// Robustness property: validating and assessing a mutated instance document never throws
    /// anything but XsdUnsupportedException; the verdicts of both entry points agree, an
    /// invalid result has errors and every reported node position exists in the instance.
    /// </summary>
    [TestMethod]
    public void TestMutatedInstanceOnlyFailsAsDocumented()
    {
        XsdSchema schema10 = CompileImpl(OrderSchema, XsdVersion.V10);
        XsdSchema schema11 = CompileImpl(AssertSchema, XsdVersion.V11);
        foreach (var instance in OrderInstances)
            CheckAssessment(schema10, instance);
        new PropertyChecker().SetTries(600)
                                                    .ForAll(Mutated(OrderInstances), Generators.Booleans(), (instance, v11) => {
                                                        CheckAssessment(v11 ? schema11 : schema10, instance);
                                                    });
    }

    /// <summary>
    /// Model property for XsdValidationOptions): for a generated
    /// instance of recursive mixed elements, interleaved with text, comments and processing
    /// instructions, the assessment reports exactly one entry per element and per attribute, in
    /// document order (attributes after their element), with the element-only position paths of the
    /// model; the instance is valid exactly when every attribute value is an xs:int. For an invalid
    /// instance every reported position still exists.
    /// </summary>
    [TestMethod]
    public void TestAssessmentPositionsReferToNodes()
    {
        XsdSchema schema = CompileImpl(ItemSchema, XsdVersion.V11);
        Generator<List<string>> attrValues = Generators.Lists(Generators.Of("1", " -7 ", "+42", "x", "2147483648", ""), 1, 4);
        new PropertyChecker().SetTries(500)
                                                    .ForAll(Generators.Lists(Generators.Ints(0, 5), 0, 40), attrValues, (ops, values) => {
                                                        ItemInstance instance = BuildItemInstance(ops, values);
                                                        XsdAssessment assessment = schema.AssessText(instance.Xml, new XsdValidationOptions());
                                                        Assert.AreEqual((instance.Valid), (assessment.Result.Valid), instance.Xml + " " + assessment.Result.Errors);
                                                        List<string> reported = new();
                                                        foreach (var nodeType in assessment.NodeTypes)
                                                        {
                                                            if (nodeType.IsAttribute)
                                                            {
                                                                Assert.AreEqual(new XsdName("", "n"), nodeType.Attribute);
                                                                Assert.IsTrue(nodeType.Type.IsSimple);
                                                            }
                                                            else
                                                                Assert.AreEqual(new XsdName("", "T"), nodeType.Type.Name);
                                                            reported.Add(JavaExtensions.JavaString(nodeType.ElementPath) +
                                                                (nodeType.IsAttribute ? "@n" : ""));
                                                        }
                                                        if (instance.Valid)
                                                            Assert.AreSequenceEqual(instance.Expected, reported, instance.Xml);
                                                        else
                                                            foreach (var reportedText in reported)
                                                                Assert.IsTrue(instance.Expected.Contains(reportedText), instance.Xml + " " + reportedText);
                                                        CheckAssessment(schema, instance.Xml);
                                                    });
    }

    /// <summary>
    /// Differential property for
    /// XsdValidationOptions) and
    /// XsdValidationOptions): a tree
    /// parsed from a (mutated) instance gives the result of the text, see
    /// String).
    /// </summary>
    [TestMethod]
    public void TestValidateNodeMatchesText()
    {
        XsdSchema schema10 = CompileImpl(OrderSchema, XsdVersion.V10);
        XsdSchema schema11 = CompileImpl(AssertSchema, XsdVersion.V11);
        foreach (var instance in OrderInstances)
            CheckNodeMatchesText(schema10, instance);
        new PropertyChecker().SetTries(600)
                                                    .ForAll(Mutated(OrderInstances), Generators.Booleans(), (instance, v11) => {
                                                        CheckNodeMatchesText(v11 ? schema11 : schema10, instance);
                                                    });
    }

    /// <summary>
    /// .testValidateNodeMatchesText() for generated instances of
    /// recursive mixed elements with text, comments and processing instructions.
    /// </summary>
    [TestMethod]
    public void TestValidateNodeMatchesTextOfGeneratedInstances()
    {
        XsdSchema schema = CompileImpl(ItemSchema, XsdVersion.V11);
        Generator<List<string>> attrValues = Generators.Lists(Generators.Of("1", " -7 ", "x", ""), 1, 4);
        new PropertyChecker().SetTries(300)
                                                    .ForAll(Generators.Lists(Generators.Ints(0, 5), 0, 40), attrValues, (ops, values) => {
                                                        CheckNodeMatchesText(schema, BuildItemInstance(ops, values).Xml);
                                                    });
    }
}
