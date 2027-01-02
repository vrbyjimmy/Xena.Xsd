// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>
/// Local file access only, optionally confined to directories (go-xslt's
/// <code>fsaccess.Guard</code> idea).
/// </summary>
[TestClass]
public sealed class XsdFileAccessTest
{
    public readonly TemporaryFolder tempFolder = new TemporaryFolder();

    [TestMethod]

    public void TestResolveLocation()
    {
        // On Windows a path from the root is on the current drive, with backslashes
        string @base = Path.GetFullPath("/base/dir");
        Assert.AreEqual(Path.GetFullPath("/base/dir/a.xsd"), XsdFileAccess.ResolveLocation(@base, "a.xsd"));
        Assert.AreEqual(Path.GetFullPath("/base/b.xsd"), XsdFileAccess.ResolveLocation(@base, "../b.xsd"));
        Assert.AreEqual(Path.GetFullPath("/abs/c.xsd"), XsdFileAccess.ResolveLocation(@base, "/abs/c.xsd"));
        Assert.AreEqual(Path.GetFullPath("/abs/d.xsd"), XsdFileAccess.ResolveLocation(@base, "file:///abs/d.xsd"));
        if (OperatingSystem.IsWindows())
        {
            // A drive letter is no URI scheme
            Assert.AreEqual(@"Q:\abs\e.xsd", XsdFileAccess.ResolveLocation(@base, "Q:/abs/e.xsd"));
            Assert.AreEqual(@"Q:\abs\e.xsd", XsdFileAccess.ResolveLocation(null, @"Q:\abs\e.xsd"));
            Assert.AreEqual(@"Q:\abs\f.xsd", XsdFileAccess.ResolveLocation(@base, "file:///Q:/abs/f.xsd"));
        }
        // Never the network
        Assert.IsNull(XsdFileAccess.ResolveLocation(@base, "http://www.w3.org/2001/XMLSchema.xsd"));
        Assert.IsNull(XsdFileAccess.ResolveLocation(@base, "https://example.org/x.xsd"));
        Assert.IsNull(XsdFileAccess.ResolveLocation(@base, "urn:x:y"));
        // Without a base only absolute locations resolve
        Assert.IsNull(XsdFileAccess.ResolveLocation(null, "a.xsd"));
    }

    [TestMethod]

    public void TestConfinement()
    {
        string allowed = this.tempFolder.NewFolder("allowed");
        string other = this.tempFolder.NewFolder("other");
        string inside = allowed.Resolve("in.xsd");
        string outside = other.Resolve("out.xsd");
        File.WriteAllText(inside, "in");
        File.WriteAllText(outside, "out");
        XsdFileAccess confined = XsdFileAccess.ConfinedTo(allowed);
        Assert.IsFalse(confined.IsUnrestricted);
        CollectionAssert.AreEqual(System.Text.Encoding.UTF8.GetBytes("in"), confined.ReadFile(inside));
        Assert.IsNull(confined.ReadFile(outside));
        // Escaping through ".." is resolved before the check
        Assert.IsNull(confined.ReadFile(allowed.Resolve("../other/out.xsd")));
        Assert.IsTrue(XsdFileAccess.LocalFiles.IsUnrestricted);
        CollectionAssert.AreEqual(System.Text.Encoding.UTF8.GetBytes("out"), XsdFileAccess.LocalFiles.ReadFile(outside));
        Assert.IsNull(XsdFileAccess.LocalFiles.ReadFile(other.Resolve("missing.xsd")));
    }

    [TestMethod]
    public void TestConfinementThroughLinksOfLinks()
    {
        if (OperatingSystem.IsWindows())
            return; // symbolic links need a privilege there

        string allowed = this.tempFolder.NewFolder("safe");
        string other = this.tempFolder.NewFolder("outside");
        File.WriteAllText(other.Resolve("f.xsd"), "out");
        File.WriteAllText(allowed.Resolve("in.xsd"), "in");
        // safe/k -> outside (a link to a directory), safe/l.xsd -> k/f.xsd (a link through it), safe/m.xsd -> in.xsd
        File.CreateSymbolicLink(allowed.Resolve("k"), other);
        File.CreateSymbolicLink(allowed.Resolve("l.xsd"), "k/f.xsd");
        File.CreateSymbolicLink(allowed.Resolve("m.xsd"), "in.xsd");
        XsdFileAccess confined = XsdFileAccess.ConfinedTo(allowed);
        Assert.IsFalse(confined.IsAllowed(allowed.Resolve("k/f.xsd")));
        Assert.IsFalse(confined.IsAllowed(allowed.Resolve("l.xsd")));
        Assert.IsNull(confined.ReadFile(allowed.Resolve("l.xsd")));
        CollectionAssert.AreEqual(System.Text.Encoding.UTF8.GetBytes("in"), confined.ReadFile(allowed.Resolve("m.xsd")));
    }

    [TestMethod]

    public void TestConfinedCompile()
    {
        string allowed = this.tempFolder.NewFolder("schema");
        string other = this.tempFolder.NewFolder("elsewhere");
        File.WriteAllText(other.Resolve("inc.xsd"), "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"inc\" type=\"xs:string\"/></xs:schema>");
        string main = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:include schemaLocation=\"../elsewhere/inc.xsd\"/>" +
            "<xs:element name=\"main\" type=\"xs:string\"/></xs:schema>";
        // Unrestricted: the include contributes its element
        XsdSchema open = XsdSchema.Compile([XsdSchemaSource.OfText(main, allowed)], XsdVersion.V10, null);
        Assert.AreEqual(2, open.View.AllGlobalElements.Count);
        // Confined: the include outside the directory is unavailable, like a
        // missing file
        XsdSchema confined = XsdSchema.Compile([XsdSchemaSource.OfText(main, allowed)], XsdVersion.V10, new XsdCompileOptions().SetFileAccess(XsdFileAccess.ConfinedTo(allowed)));
        Assert.AreEqual(1, confined.View.AllGlobalElements.Count);
        var access = confined.FileAccess;
        Assert.AreSame(access, confined.FileAccess);
    }
}
