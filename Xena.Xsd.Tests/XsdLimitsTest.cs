// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Xdm;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Input-controlled nesting and cycles never overflow the stack: they end in a
/// verdict or in "unsupported" (go-xslt bounds every recursive walk the same
/// way).
/// </summary>
[TestClass]
public sealed class XsdLimitsTest
{
    private const string Xs = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";

    public readonly TemporaryFolder tempFolder = new TemporaryFolder();

    /// <summary>
    /// Run a check on a new thread with the given stack size and rethrow what it
    /// failed with: how deep the compiler gets before the stack overflows
    /// depends on the JVM and the platform, so the stack of the test thread
    /// cannot decide which limit is hit.
    /// </summary>
    private static void RunWithStack(Action check, long stackSize)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                check();
            }
            catch (Exception t)
            {
                error = t;
            }
        }, (int)stackSize) { Name = "xsd-limits-stack" };
        thread.Start();
        thread.Join();
        if (error != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
    }

    private static string NestedParticles(int depth)
    {
        StringBuilder sb = new StringBuilder(Xs + "<xs:element name=\"e\"><xs:complexType>");
        for (int i = 0; i < depth; i++)
            sb.Append("<xs:sequence>");
        for (int i = 0; i < depth; i++)
            sb.Append("</xs:sequence>");
        sb.Append("</xs:complexType></xs:element></xs:schema>");
        return sb.ToString();
    }

    private static string NestedLocalElements(int depth)
    {
        StringBuilder sb = new StringBuilder(Xs);
        for (int i = 0; i < depth; i++)
            sb.Append("<xs:element name=\"e").Append(i).Append("\"><xs:complexType><xs:sequence>");
        for (int i = 0; i < depth; i++)
            sb.Append("</xs:sequence></xs:complexType></xs:element>");
        sb.Append("</xs:schema>");
        return sb.ToString();
    }

    /// <summary>On a stack large enough for it, the nesting limit of the compiler is hit.</summary>
    [TestMethod]
    public void TestDeeplyNestedParticles()
    {
        string schema = NestedParticles(3000);
        RunWithStack(() => {
            Compiled compiled = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
            Assert.AreEqual(Verdict.Unsupported, compiled.Verdict, compiled.Message);
            Assert.IsTrue(compiled.Message!.Contains("nested deeper than " + XsdCompiler.MaxNesting), compiled.Message);
        }, 64L * 1024 * 1024);
    }

    /// <summary>On a stack large enough for it, the nesting limit of the compiler is hit.</summary>
    [TestMethod]
    public void TestDeeplyNestedLocalElements()
    {
        string schema = NestedLocalElements(2000);
        RunWithStack(() => {
            Compiled compiled = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
            Assert.AreEqual(Verdict.Unsupported, compiled.Verdict, compiled.Message);
            Assert.IsTrue(compiled.Message!.Contains("nested deeper than " + XsdCompiler.MaxNesting), compiled.Message);
        }, 64L * 1024 * 1024);
    }

    /// <summary>
    /// On a small stack the compiler overflows before its nesting limit; that is
    /// "unsupported" as well, never a StackOverflowError.
    /// </summary>
    [TestMethod]
    public void TestDeepNestingOnSmallStack()
    {
        // Classes initialised on this thread, only the deep compilations run on
        // the small stack
        Assert.AreEqual(Verdict.Valid, XsdTestSupport.Compile(NestedLocalElements(2), null, XsdVersion.V10).Verdict);
        string particles = NestedParticles(3000);
        string elements = NestedLocalElements(2000);
        RunWithStack(() => {
            foreach (var schema in new string[] { particles, elements })
            {
                Compiled compiled = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
                Assert.AreEqual(Verdict.Unsupported, compiled.Verdict, compiled.Message);
                Assert.IsTrue(compiled.Message!.Contains("stack of the calling thread"), compiled.Message);
            }
        }, 128L * 1024);
    }

    [TestMethod]

    public void TestLongSimpleTypeChain()
    {
        // Each type restricts the next one: a dependency chain longer than the
        // nesting bound
        int length = 3000;
        StringBuilder sb = new StringBuilder(Xs);
        for (int i = 0; i < length; i++)
            sb.Append("<xs:simpleType name=\"t")
                  .Append(i)
                  .Append("\"><xs:restriction base=\"")
                  .Append(i + 1 < length ? "t" + (i + 1) : "xs:string")
                  .Append("\"/></xs:simpleType>");
        sb.Append("</xs:schema>");
        Compiled compiled = XsdTestSupport.Compile(sb.ToString(), null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Unsupported, compiled.Verdict, compiled.Message);
    }

    [TestMethod]

    public void TestCycles()
    {
        // Circular type derivation, group and attribute group references, and
        // substitution groups are schema errors, found without recursion trouble
        foreach (var body in new string[] { "<xs:complexType name=\"a\"><xs:complexContent><xs:extension base=\"b\"/></xs:complexContent></xs:complexType>" +
            "<xs:complexType name=\"b\"><xs:complexContent><xs:extension base=\"a\"/></xs:complexContent></xs:complexType>", "<xs:group name=\"g\"><xs:sequence><xs:group ref=\"h\"/></xs:sequence></xs:group>" +
            "<xs:group name=\"h\"><xs:sequence><xs:group ref=\"g\"/></xs:sequence></xs:group>", "<xs:attributeGroup name=\"g\"><xs:attributeGroup ref=\"h\"/></xs:attributeGroup>" +
            "<xs:attributeGroup name=\"h\"><xs:attributeGroup ref=\"g\"/></xs:attributeGroup>", "<xs:element name=\"a\" substitutionGroup=\"b\"/><xs:element name=\"b\" substitutionGroup=\"a\"/>", "<xs:simpleType name=\"s\"><xs:restriction base=\"u\"/></xs:simpleType><xs:simpleType name=\"u\"><xs:list itemType=\"s\"/></xs:simpleType>" })
        {
            Compiled compiled = XsdTestSupport.Compile(Xs + body + "</xs:schema>", null, XsdVersion.V10);
            Assert.AreEqual(Verdict.Invalid, compiled.Verdict, body + ": " + compiled.Message);
        }
    }

    /// <summary>
    /// A union that names itself as a member is a tolerated pure-union cycle in
    /// XSD 1.0; walking its members must stay bounded (go-xslt 2168ab5 overflows
    /// its stack in checkNotationUsable here).
    /// </summary>
    [TestMethod]
    public void TestSelfReferencingUnion()
    {
        foreach (var body in new string[] { "<xs:simpleType name=\"u\"><xs:union memberTypes=\"u xs:string\"/></xs:simpleType><xs:element name=\"e\" type=\"u\"/>", "<xs:simpleType name=\"u\"><xs:union memberTypes=\"u xs:string\"/></xs:simpleType><xs:simpleType name=\"v\"><xs:restriction base=\"u\"/></xs:simpleType>" })
        {
            Compiled compiled = XsdTestSupport.Compile(Xs + body + "</xs:schema>", null, XsdVersion.V10);
            Assert.IsTrue(compiled.Verdict != Verdict.Invalid, body + ": " + compiled.Message);
        }
    }

    /// <summary>
    /// A wide self-referencing union used as an element type must not be walked
    /// exponentially by the NOTATION usability check.
    /// </summary>
    public void TestWideSelfReferencingUnion()
    {
        int members = 40;
        StringBuilder sb = new StringBuilder(Xs + "<xs:simpleType name=\"u\"><xs:union memberTypes=\"");
        for (int i = 0; i < members; i++)
            sb.Append("u ");
        sb.Append("xs:string\"/></xs:simpleType><xs:element name=\"e\" type=\"u\"/></xs:schema>");
        Compiled compiled = XsdTestSupport.Compile(sb.ToString(), null, XsdVersion.V10);
        Assert.IsTrue(compiled.Verdict != Verdict.Invalid, compiled.Message);
    }

    /// <summary>
    /// go-xslt TestNoStackOverflow, issue 12: a union listing itself compiles in
    /// XSD 1.0 with the members that do not lead back as its value space.
    /// </summary>
    [TestMethod]
    public void TestSelfMemberUnionValidates()
    {
        string schema = Xs +
            "<xs:simpleType name=\"u\"><xs:union memberTypes=\"u xs:int\"/></xs:simpleType>" +
            "<xs:simpleType name=\"v\"><xs:restriction base=\"u\"/></xs:simpleType>" +
            "<xs:element name=\"e\" type=\"v\"/></xs:schema>";
        Compiled compiled = XsdTestSupport.Compile(schema, null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        Assert.AreEqual(Verdict.Valid, XsdTestSupport.Validate(compiled.Schema!, "<e>7</e>"));
        Assert.AreEqual(Verdict.Invalid, XsdTestSupport.Validate(compiled.Schema!, "<e>x</e>"));
    }

    [TestMethod]

    public void TestCyclicIncludesTerminate()
    {
        string dir = this.tempFolder.NewFolder();
        File.WriteAllText(dir.Resolve("a.xsd"), Xs + "<xs:include schemaLocation=\"b.xsd\"/><xs:element name=\"a\" type=\"xs:string\"/></xs:schema>");
        File.WriteAllText(dir.Resolve("b.xsd"), Xs + "<xs:include schemaLocation=\"a.xsd\"/><xs:element name=\"b\" type=\"xs:string\"/></xs:schema>");
        // Not the collection constructor: a string is itself Iterable
        List<string> files = new();
        files.Add(dir.Resolve("a.xsd"));
        XsdSchema schema = XsdSchema.CompileFiles(files, XsdVersion.V10, null);
        Assert.AreEqual(2, schema.View.AllGlobalElements.Count);
    }

    [TestMethod]

    public void TestDeepOverrideSignature()
    {
        // The dedup key of an xs:override walks its children's subtrees, which
        // xs:appinfo content can nest arbitrarily deep
        IXdmNode @override = IXdmNode.CreateElement(new XdmQName(XsdConstants.NsXs, "override"));
        IXdmNode cur = @override;
        for (int i = 0; i < 100_000; i++)
        {
            IXdmNode child = IXdmNode.CreateElement(new XdmQName("urn:x", "n"));
            cur.AppendChild(child);
            cur = child;
        }
        try
        {
            XsdOverride.Signature(@override);
            Assert.Fail("expected XsdUnsupportedException");
        }
        catch (XsdUnsupportedException ex)
        {
            Assert.IsTrue(ex.Message.Contains("nested deeper"), ex.Message);
        }
    }
}
