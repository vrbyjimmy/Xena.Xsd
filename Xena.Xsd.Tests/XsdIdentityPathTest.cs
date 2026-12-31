// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;
using Xena.XPath.Context;
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd.Tests;

/// <summary>
/// XsdIdentityPath selects exactly the nodes of the equivalent XPath
/// expression, in the same order.
/// </summary>
[TestClass]
public sealed class XsdIdentityPathTest
{
    private static readonly string Doc = "<r xmlns:p=\"urn:p\" xmlns:q=\"urn:q\" x=\"1\" p:x=\"2\">" +
        "<a id=\"1\"><b>t</b><!--c--><a id=\"2\"><b x=\"3\"/><c/><a id=\"3\"><b/></a></a><b/></a>" +
        "<p:a id=\"4\" p:y=\"5\"><p:b/><b/></p:a>" +
        "text<?pi d?>" +
        "<c><a id=\"5\"><b/><b/></a></c>" +
        "<q:a xmlns=\"urn:d\"><b/></q:a>" +
        "</r>";

    private static readonly string[] Expressions = { ".",
        "a",
        "a/b",
        "./a/./b",
        "*",
        "*/*",
        "p:a",
        "p:*",
        "p:a/p:b",
        "p:*/b",
        "child::a/child::b",
        ".//a",
        ".//b",
        ".//a/b",
        ".//a/a/b",
        ".//.",
        ".//./b",
        ".//*",
        ".//p:*",
        "a | a",
        "c/a | a",
        ".//b | a/b | .",
        ".//a | .//p:a",
        " a / b ",
        "@x",
        "@*",
        "@p:x",
        "@p:*",
        "attribute::x",
        "a/@id",
        ".//a/@id",
        ".//@id",
        ".//b/@x | @x",
        ".//@*",
        "p:a/@p:y",
        "a/b/@x | .//b/@x",
        "nothing",
        ".//nothing" };

    private static CompiledXPath CompileImpl(string expr, IXdmNode host, string defaultNS)
    {
        StaticContext sc = new StaticContext();
        foreach (var entry in XsdNodes.InScopeNamespaces(host))
            if (entry.Key.Length != 0)
                sc.DeclareNamespace(entry.Key, entry.Value);
        sc.SetDefaultElementNamespace(defaultNS);
        return XPathCompiler.Compile(expr, sc);
    }

    private static List<IXdmNode> EvalXPath(CompiledXPath xPath, IXdmNode context)
    {
        XdmSequence seq = xPath.Evaluate(xPath.CreateDynamicContext().WithFocus(context, 1, 1));
        List<IXdmNode> ret = new();
        foreach (var item in seq)
            ret.Add((IXdmNode)item);
        return ret;
    }

    private static void AssertSameImpl(string expr, IXdmNode host, string defaultNS, IXdmNode context)
    {
        XsdIdentityPath? path = XsdIdentityPath.Parse(expr, host, defaultNS);
        Assert.IsNotNull(path, expr);
        List<IXdmNode> expected = EvalXPath(CompileImpl(expr, host, defaultNS), context);
        List<IXdmNode> actual = path.Evaluate(context);
        Assert.AreEqual(expected.Count, actual.Count, expr + " from " + context);
        for (int i = 0; i < expected.Count; i++)
            Assert.AreSame(expected[i], actual[i], expr + " #" + i);
    }

    [TestMethod]

    public void TestSameAsXPath()
    {
        IXdmNode? host = XsdNodes.RootElement(TestXml.Parse(false, "<x xmlns:p=\"urn:p\"/>"));
        IXdmNode? root = XsdNodes.RootElement(TestXml.Parse(false, Doc));
        IXdmNode inner = root!.GetChildAtIndex(0);
        int nonEmpty = 0;
        foreach (var expr in Expressions)
        {
            foreach (var defaultNS in new string[] { "", "urn:p", "urn:d" })
            {
                AssertSameImpl(expr, host!, defaultNS, root);
                AssertSameImpl(expr, host!, defaultNS, inner);
            }
            if (XsdIdentityPath.Parse(expr, host!, "")!.Evaluate(root).IsNotEmpty)
                nonEmpty++;
        }
        // The cases select something, not only empty sequences
        Assert.IsTrue(nonEmpty >= 30);
    }

    [TestMethod]

    public void TestFromNonElementContext()
    {
        // A selector like .//. also selects text, comment and processing
        // instruction nodes, which then are the context of the fields
        IXdmNode? host = XsdNodes.RootElement(TestXml.Parse(false, "<x/>"));
        IXdmNode? root = XsdNodes.RootElement(TestXml.Parse(false, Doc));
        foreach (var node in XsdIdentityPath.Parse(".//.", host!, "")!.Evaluate(root!))
            foreach (var expr in new string[] { ".", "a", "@x", ".//b", ".//." })
                AssertSameImpl(expr, host!, "", node);
    }

    [TestMethod]

    public void TestUnhandledForms()
    {
        IXdmNode? host = XsdNodes.RootElement(TestXml.Parse(false, "<x xmlns:p=\"urn:p\"/>"));
        // Left to the compiled XPath: forms the subset check rejects anyway
        Assert.IsNull(XsdIdentityPath.Parse("@x/a", host!, ""));
        Assert.IsNull(XsdIdentityPath.Parse("a//b", host!, ""));
        Assert.IsNull(XsdIdentityPath.Parse("q:a", host!, ""));
        Assert.IsNull(XsdIdentityPath.Parse("descendant::a", host!, ""));
        Assert.IsNull(XsdIdentityPath.Parse("a|", host!, ""));
        Assert.IsNull(XsdIdentityPath.Parse("..", host!, ""));
    }
}
