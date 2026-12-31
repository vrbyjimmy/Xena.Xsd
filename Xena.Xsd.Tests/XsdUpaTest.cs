// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Unique Particle Attribution (XsdUpa): schema verdicts of the loader's
/// <code>checkAllUPA</code> step on content models whose determinism is known from XSD Structures
/// section 3.8.6 (Schema Component Constraint: Unique Particle Attribution), plus the helper
/// predicates.
/// </summary>
[TestClass]
public sealed class XsdUpaTest
{
    private const string Xs = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";
    private const string A = "<xs:element name=\"a\"/>";
    private const string B = "<xs:element name=\"b\"/>";
    private const string C = "<xs:element name=\"c\"/>";

    private static void Check(string name, XsdVersion version, string model, string extra, bool valid)
    {
        string schema = Xs +
            "<xs:element name=\"doc\"><xs:complexType>" +
            model +
            "</xs:complexType></xs:element>" +
            extra +
            "</xs:schema>";
        Compiled compiled = XsdTestSupport.Compile(schema, null, version);
        Assert.IsFalse(compiled.Verdict == Verdict.Unsupported, name + "/" + version + " unsupported: " + compiled.Message);
        Assert.IsTrue(valid == (compiled.Verdict == Verdict.Valid), name + "/" + version + " " + compiled.Message);
    }

    private static void Both(string name, string model, string extra, bool valid)
    {
        Check(name, XsdVersion.V10, model, extra, valid);
        Check(name, XsdVersion.V11, model, extra, valid);
    }

    [TestMethod]

    public void TestDeterministicModels()
    {
        Both("sequence", "<xs:sequence>" + A + B + "</xs:sequence>", "", true);
        Both("star-then-other", "<xs:sequence><xs:element name=\"a\" minOccurs=\"0\" maxOccurs=\"unbounded\"/>" + B + "</xs:sequence>", "", true);
        Both("choice-star", "<xs:choice minOccurs=\"0\" maxOccurs=\"unbounded\">" + A + B + "</xs:choice>", "", true);
        Both("counted-then-same", "<xs:sequence><xs:element name=\"a\" minOccurs=\"2\" maxOccurs=\"2\"/>" + A + "</xs:sequence>", "", true);
        Both("different-namespaces", "<xs:sequence><xs:element name=\"a\"/><xs:element name=\"a\" form=\"qualified\"/></xs:sequence>", "", true);
        Both("optional-then-other", "<xs:sequence><xs:element name=\"a\" minOccurs=\"0\"/>" + B + C + "</xs:sequence>", "", true);
        Both("all-distinct", "<xs:all>" + A + B + "</xs:all>", "", true);
        Both("substitution-sequence", "<xs:sequence><xs:element ref=\"h\"/><xs:element ref=\"m\"/></xs:sequence>", "<xs:element name=\"h\"/><xs:element name=\"m\" substitutionGroup=\"h\"/>", true);
        // One named group reached twice contributes two distinct sets of positions
        Both("shared-group-twice", "<xs:sequence><xs:group ref=\"g\"/>" + C + "<xs:group ref=\"g\"/></xs:sequence>", "<xs:group name=\"g\"><xs:sequence>" +
            A +
            "<xs:element name=\"b\" minOccurs=\"0\"/></xs:sequence></xs:group>", true);
        Both("empty", "", "", true);
        Both("removed-particle-does-not-count", "<xs:sequence><xs:element name=\"a\" minOccurs=\"0\" maxOccurs=\"0\"/>" + A + "</xs:sequence>", "", true);
    }

    [TestMethod]

    public void TestNondeterministicModels()
    {
        Both("choice-same-name", "<xs:choice>" + A + A + "</xs:choice>", "", false);
        Both("optional-then-same", "<xs:sequence><xs:element name=\"a\" minOccurs=\"0\"/>" + A + "</xs:sequence>", "", false);
        Both("star-then-same", "<xs:sequence><xs:element name=\"a\" minOccurs=\"0\" maxOccurs=\"unbounded\"/>" + A + "</xs:sequence>", "", false);
        Both("counter-ambiguity", "<xs:sequence><xs:element name=\"a\" maxOccurs=\"2\"/>" + A + "</xs:sequence>", "", false);
        Both("sequences-with-common-start", "<xs:choice><xs:sequence>" + A + B + "</xs:sequence><xs:sequence>" + A + C + "</xs:sequence></xs:choice>", "", false);
        Both("choice-star-repeat", "<xs:choice maxOccurs=\"unbounded\">" + A + "<xs:sequence>" + A + B + "</xs:sequence></xs:choice>", "", false);
        Both("substitution-overlap", "<xs:choice><xs:element ref=\"h\"/><xs:element ref=\"m\"/></xs:choice>", "<xs:element name=\"h\"/><xs:element name=\"m\" substitutionGroup=\"h\"/>", false);
        Both("overlapping-wildcards", "<xs:sequence><xs:any namespace=\"##other\" minOccurs=\"0\"/><xs:any namespace=\"##any\"/></xs:sequence>", "", false);
    }

    [TestMethod]

    public void TestElementAgainstWildcard()
    {
        string model = "<xs:sequence><xs:element name=\"a\" minOccurs=\"0\"/><xs:any namespace=\"##local\"/></xs:sequence>";
        // Version-dependent: invalid in 1.0, the element wins in 1.1
        Check("element-vs-wildcard", XsdVersion.V10, model, "", false);
        Check("element-vs-wildcard", XsdVersion.V11, model, "", true);
        // A wildcard in another namespace does not compete
        Both("element-vs-other-wildcard", "<xs:sequence><xs:element name=\"a\" minOccurs=\"0\"/><xs:any namespace=\"urn:x\"/></xs:sequence>", "", true);
    }

    [TestMethod]

    public void TestWildcardsOverlap()
    {
        XsdWildcard any = new XsdWildcard();
        any.nsMode = XsdWildcard.NsAny;
        XsdWildcard other = new XsdWildcard();
        other.nsMode = XsdWildcard.NsOther;
        other.targetNS = "urn:t";
        XsdWildcard listA = new XsdWildcard();
        listA.nsMode = XsdWildcard.NsList;
        listA.namespaces.Add("urn:a");
        XsdWildcard listLocal = new XsdWildcard();
        listLocal.nsMode = XsdWildcard.NsList;
        listLocal.namespaces.Add("");
        XsdWildcard listT = new XsdWildcard();
        listT.nsMode = XsdWildcard.NsList;
        listT.namespaces.Add("urn:t");
        listT.namespaces.Add("");

        Assert.IsTrue(XsdUpa.WildcardsOverlap(any, any));
        Assert.IsTrue(XsdUpa.WildcardsOverlap(any, other));
        Assert.IsTrue(XsdUpa.WildcardsOverlap(other, other));
        Assert.IsTrue(XsdUpa.WildcardsOverlap(other, listA));
        Assert.IsTrue(XsdUpa.WildcardsOverlap(listA, other));
        Assert.IsFalse(XsdUpa.WildcardsOverlap(other, listLocal));
        Assert.IsFalse(XsdUpa.WildcardsOverlap(listT, other));
        Assert.IsFalse(XsdUpa.WildcardsOverlap(listA, listLocal));
        Assert.IsTrue(XsdUpa.WildcardsOverlap(listA, listA));

        // An ##any wildcard excluding a finite list still overlaps everything but
        // a finite list inside the exclusion
        XsdWildcard anyNotA = new XsdWildcard();
        anyNotA.nsMode = XsdWildcard.NsAny;
        anyNotA.notNS.Add("urn:a");
        Assert.IsFalse(XsdUpa.WildcardsOverlap(anyNotA, listA));
        Assert.IsFalse(XsdUpa.WildcardsOverlap(listA, anyNotA));
        Assert.IsTrue(XsdUpa.WildcardsOverlap(anyNotA, listT));
        Assert.IsTrue(XsdUpa.WildcardsOverlap(anyNotA, other));

        // A union counts as overlapping nothing
        XsdWildcard union = new XsdWildcard();
        union.parts.Add(listA);
        union.parts.Add(other);
        Assert.IsFalse(XsdUpa.WildcardsOverlap(union, any));
    }

    [TestMethod]

    public void TestNullable()
    {
        XsdElementDecl decl = new XsdElementDecl(new XsdName("", "a"));
        Assert.IsTrue(XsdUpa.UpaNullable(null));
        Assert.IsFalse(XsdUpa.UpaNullable(new XsdParticle(1, 1, decl)));
        Assert.IsTrue(XsdUpa.UpaNullable(new XsdParticle(0, 1, decl)));

        XsdModelGroup seq = new XsdModelGroup(XsdCompositor.Sequence);
        Assert.IsTrue(XsdUpa.UpaNullable(new XsdParticle(1, 1, seq)));
        seq.particles.Add(new XsdParticle(0, 1, decl));
        Assert.IsTrue(XsdUpa.UpaNullable(new XsdParticle(1, 1, seq)));
        seq.particles.Add(new XsdParticle(1, 1, decl));
        Assert.IsFalse(XsdUpa.UpaNullable(new XsdParticle(1, 1, seq)));

        // An empty choice matches nothing, not even the empty sequence
        XsdModelGroup choice = new XsdModelGroup(XsdCompositor.Choice);
        Assert.IsFalse(XsdUpa.UpaNullable(new XsdParticle(1, 1, choice)));
        choice.particles.Add(new XsdParticle(1, 1, decl));
        choice.particles.Add(new XsdParticle(0, 1, decl));
        Assert.IsTrue(XsdUpa.UpaNullable(new XsdParticle(1, 1, choice)));

        // A cyclic group is not finitely nullable
        XsdModelGroup cycle = new XsdModelGroup(XsdCompositor.Sequence);
        cycle.particles.Add(new XsdParticle(1, 1, cycle));
        Assert.IsFalse(XsdUpa.UpaNullable(new XsdParticle(1, 1, cycle)));
    }

    /// <summary>A deep but legal nesting is checked, a pathologically deep one gives no verdict.</summary>
    [TestMethod]
    public void TestNestingBound()
    {
        StringBuilder open = new StringBuilder();
        StringBuilder close = new StringBuilder();
        for (int i = 0; i < 100; i++)
        {
            open.Append("<xs:sequence>");
            close.Append("</xs:sequence>");
        }
        Both("deep-100", open + A + close, "", true);

        open.Length = 0;
        close.Length = 0;
        for (int i = 0; i < 600; i++)
        {
            open.Append("<xs:sequence>");
            close.Append("</xs:sequence>");
        }
        Compiled compiled = XsdTestSupport.Compile(Xs +
            "<xs:element name=\"doc\"><xs:complexType>" +
            open +
            A +
            close +
            "</xs:complexType></xs:element></xs:schema>", null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Unsupported, compiled.Verdict, compiled.Message);
    }
}
