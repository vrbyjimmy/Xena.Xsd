// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Xdm;

namespace Xena.Xsd.Tests;

/// <summary>
/// go-xslt's own XSD conformance cases (<code>test/conformance/localtests/xsd</code>
/// of go-xslt 0.5.1 and 0.5.2, by Tim Riep, Apache License 2.0, copied to the test
/// resources <code>go-xslt-local/xsd</code>): rules of the specification that no
/// case of the W3C suite covers, in the catalog format of the W3C suite. Every
/// case runs under XSD 1.0 and 1.1 unless its test group names the versions,
/// and every case must pass, except the open bugs of .OPEN_BUGS.
/// </summary>
[TestClass]
public sealed class XsdGoXsltLocalCasesTest
{
    private const string Xlink = "http://www.w3.org/1999/xlink";
    /// <summary>Test groups (name/version) of open engine bugs, not run: none at the moment.</summary>
    private static readonly HashSet<string> OpenBugs = new();

    /// <summary>The element children of a node with the local name, in order.</summary>
    private static List<IXdmNode> Children(IXdmNode node, string localName)
    {
        List<IXdmNode> ret = new();
        for (int i = 0; i < node.ChildCount; i++)
        {
            IXdmNode child = node.GetChildAtIndex(i);
            if (child.IsElement && child.Name!.LocalName.Equals(localName))
                ret.Add(child);
        }
        return ret;
    }

    private static string Href(IXdmNode node)
    {
        return node.GetAttribute(Xlink, "href")!.Value!;
    }

    /// <summary>The expected validity of a schema or instance test.</summary>
    private static bool ExpectedValid(IXdmNode test)
    {
        return "valid".Equals(Children(test, "expected").FirstOrNull()!.GetAttribute("", "validity")!.Value);
    }

    /// <summary>Whether a test group applies to a version: without version tokens, to both.</summary>
    private static bool AppliesTo(IXdmNode group, XsdVersion version)
    {
        IXdmNode? attr = group.GetAttribute("", "version");
        if (attr == null)
            return true;
        bool anyVersion = false;
        foreach (var token in attr.Value!.Strip().JavaSplit("\\s+"))
            if ("1.0".Equals(token) || "1.1".Equals(token))
            {
                anyVersion = true;
                if (token.Equals(version.ID))
                    return true;
            }
        return !anyVersion;
    }

    [TestMethod]

    public void TestLocalCases()
    {
        string root = XsdTestSupport.ResourceDir("go-xslt-local/xsd");
        IXdmNode? suite = XsdNodes.RootElement(TestXml.ParseFile(false, root.Resolve("suite.xml")));
        List<string> wrong = new();
        int run = 0;
        foreach (IXdmNode @ref in Children(suite!, "testSetRef"))
        {
            string setFile = root.Resolve(Href(@ref));
            string setDir = System.IO.Path.GetDirectoryName(setFile)!;
            IXdmNode? set = XsdNodes.RootElement(TestXml.ParseFile(false, setFile));
            foreach (var group in Children(set!, "testGroup"))
                foreach (var version in new XsdVersion[] { XsdVersion.V10, XsdVersion.V11 })
                {
                    if (!AppliesTo(group, version))
                        continue;
                    IXdmNode? schemaTest = Children(group, "schemaTest").FirstOrNull();
                    List<string> schemaFiles = new();
                    foreach (var doc in Children(schemaTest!, "schemaDocument"))
                        schemaFiles.Add(setDir.Resolve(Href(doc)));
                    string label = group.GetAttribute("", "name")!.Value + "/" + version.ID;
                    if (OpenBugs.Contains(label))
                        continue;
                    XsdSchema? schema = null;
                    try
                    {
                        schema = XsdSchema.CompileFiles(schemaFiles, version, null);
                    }
                    catch (Exception ex) when (ex is XsdInvalidException || ex is XsdUnsupportedException)
                    {
                        if (ExpectedValid(schemaTest!))
                            wrong.Add(label + ": schema not compiled: " + ex.Message);
                        continue;
                    }
                    run++;
                    if (!ExpectedValid(schemaTest!))
                    {
                        wrong.Add(label + ": invalid schema compiled");
                        continue;
                    }
                    foreach (var instanceTest in Children(group, "instanceTest"))
                    {
                        string? name = instanceTest.GetAttribute("", "name")!.Value;
                        string instance = setDir.Resolve(Href(Children(instanceTest, "instanceDocument").FirstOrNull()!));
                        run++;
                        try
                        {
                            XsdValidationResult result = schema.Validate(instance);
                            if (result.Valid != ExpectedValid(instanceTest))
                                wrong.Add(name + "/" + version.ID + ": valid=" + result.Valid + " " + JavaExtensions.JavaString(result.Errors));
                        }
                        catch (XsdUnsupportedException ex)
                        {
                            wrong.Add(name + "/" + version.ID + ": unsupported: " + ex.Message);
                        }
                    }
                }
        }
        Assert.IsTrue(run > 0, "no case ran");
        Assert.IsTrue(wrong.Count == 0, JavaExtensions.JavaString(wrong));
    }
}
