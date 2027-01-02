// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Xdm;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Tests of the content matcher (<c>XsdContentMatcher</c>) and the linear counting matcher
/// (<c>XsdBigMatch</c>), driven directly on the effective content model of the declaration
/// <code>doc</code>, so they do not depend on the instance validator. The large-model cases are
/// ported from go-xslt <code>content_bigmatch_test.go</code>; they exercise the counting matcher
/// above 600 children.
/// </summary>
[TestClass]
public sealed class XsdContentMatcherTest
{
    private const string Xs = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";

    private sealed record BigCase(string Name, string Model, string Extra, List<string> Kids, bool Valid)
    {}

    private static List<string> Cat(params List<string>[] parts)
    {
        List<string> ret = new();
        foreach (var part in parts)
            ret.AddRange(part);
        return ret;
    }

    private static List<string> Rep(int count, params string[] names)
    {
        List<string> ret = new();
        for (int i = 0; i < count; i++)
            foreach (var name in names)
                ret.Add(name);
        return ret;
    }

    private static List<string> Of(params string[] names)
    {
        return new(names);
    }

    private static List<IXdmNode> KidsImpl(List<string> names)
    {
        List<IXdmNode> ret = new();
        foreach (var name in names)
        {
            int close = name.IndexOf('}');
            XdmQName qName = name.StartsWith("{", StringComparison.Ordinal) ? new XdmQName(name[1..close], name[(close + 1)..])
                                                                                                          : new XdmQName(name);
            ret.Add(IXdmNode.CreateElement(qName));
        }
        return ret;
    }

    private static XsdSchema CompileImpl(string model, string extra, XsdVersion version)
    {
        Compiled compiled = XsdTestSupport.Compile(Xs +
            "<xs:element name=\"doc\"><xs:complexType>" +
            model +
            "</xs:complexType></xs:element>" +
            extra +
            "</xs:schema>", null, version);
        Assert.IsTrue(compiled.Verdict == Verdict.Valid, compiled.Message ?? "null");
        return compiled.Schema!;
    }

    private static XsdComplexType DocType(XsdSchema schema)
    {
        XsdElementDecl? decl = schema.elements.Get(new XsdName("", "doc"));
        Assert.IsNotNull(decl);
        return (XsdComplexType)decl!.type!;
    }

    private static XsdMatchResult Match(XsdSchema schema, List<string> kids)
    {
        return XsdContentMatcher.ContentMatches(schema, schema.EffectiveParticle(DocType(schema)), KidsImpl(kids));
    }

    private static void Check(string label, XsdSchema schema, bool expected, params string[] kids)
    {
        XsdMatchResult result = Match(schema, Of(kids));
        Assert.IsTrue(result.Decided, label + " decided");
        Assert.IsTrue(expected == result.Matched, label);
    }

    [TestMethod]

    public void TestSequence()
    {
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            XsdSchema schema = CompileImpl("<xs:sequence><xs:element name=\"a\"/><xs:element name=\"b\" minOccurs=\"0\"/><xs:element name=\"c\"/></xs:sequence>", "", version);
            Check("a c", schema, true, "a", "c");
            Check("a b c", schema, true, "a", "b", "c");
            Check("c a", schema, false, "c", "a");
            Check("a b", schema, false, "a", "b");
            Check("a b b c", schema, false, "a", "b", "b", "c");
            Check("empty", schema, false);
            Check("namespace", schema, false, "{urn:x}a", "c");
        }
    }

    [TestMethod]

    public void TestEmptyContent()
    {
        XsdSchema schema = CompileImpl("", "", XsdVersion.V10);
        Assert.AreEqual(new XsdMatchResult(true, true), XsdContentMatcher.ContentMatches(schema, null, KidsImpl(Of())));
        Assert.AreEqual(new XsdMatchResult(false, true), XsdContentMatcher.ContentMatches(schema, null, KidsImpl(Of("a"))));
    }

    [TestMethod]

    public void TestRepeatedGroup()
    {
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            XsdSchema schema = CompileImpl("<xs:sequence minOccurs=\"2\" maxOccurs=\"3\"><xs:element name=\"a\"/><xs:element name=\"b\"/></xs:sequence>", "", version);
            Check("one round", schema, false, "a", "b");
            Check("two rounds", schema, true, "a", "b", "a", "b");
            Check("three rounds", schema, true, "a", "b", "a", "b", "a", "b");
            Check("four rounds", schema, false, "a", "b", "a", "b", "a", "b", "a", "b");
            Check("broken", schema, false, "a", "b", "a");
        }
    }

    [TestMethod]

    public void TestSubstitutionGroups()
    {
        string extra = "<xs:element name=\"h\"/><xs:element name=\"m\" substitutionGroup=\"h\"/>" +
            "<xs:element name=\"hh\" abstract=\"true\"/><xs:element name=\"mm\" substitutionGroup=\"hh\"/>";
        XsdSchema schema = CompileImpl("<xs:sequence><xs:element ref=\"h\" maxOccurs=\"unbounded\"/><xs:element ref=\"hh\" minOccurs=\"0\"/></xs:sequence>", extra, XsdVersion.V10);
        Check("head", schema, true, "h");
        Check("member", schema, true, "m", "h", "m");
        Check("abstract head", schema, false, "h", "hh");
        Check("abstract member", schema, true, "h", "mm");
    }

    [TestMethod]

    public void TestAllGroup()
    {
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            XsdSchema schema = CompileImpl("<xs:all><xs:element name=\"a\"/><xs:element name=\"b\" minOccurs=\"0\"/><xs:element name=\"c\"/></xs:all>", "", version);
            Check("c a", schema, true, "c", "a");
            Check("b c a", schema, true, "b", "c", "a");
            Check("a b", schema, false, "a", "b");
            Check("a a c", schema, false, "a", "a", "c");
            Check("empty", schema, false);
        }
    }

    [TestMethod]

    public void TestWildcardWithElementCompetition11()
    {
        // Valid in 1.1 only (the element declaration wins the competition): the
        // counting matcher declines such a model and the position-set matcher decides
        XsdSchema schema = CompileImpl("<xs:sequence><xs:element name=\"a\" minOccurs=\"0\"/><xs:any processContents=\"skip\" minOccurs=\"0\" maxOccurs=\"unbounded\"/></xs:sequence>", "", XsdVersion.V11);
        XsdParticle? model = schema.EffectiveParticle(DocType(schema));
        Assert.IsFalse(XsdBigMatch.ParticleDeterministic(schema, model!));
        Assert.IsFalse(XsdBigMatch.ParticleDeterministic(schema, model!));
        Check("a x y", schema, true, "a", "x", "y");
        Check("empty", schema, true);
        Assert.AreEqual(new XsdMatchResult(false, false), XsdBigMatch.CountMatch(schema, model!, KidsImpl(Rep(700, "x"))));
        XsdMatchResult big = XsdContentMatcher.ContentMatches(schema, model, KidsImpl(Rep(700, "x")));
        Assert.IsFalse(big.Decided);
    }

    [TestMethod]

    public void TestDeterministicMemo()
    {
        XsdSchema schema = CompileImpl("<xs:sequence><xs:element name=\"a\" maxOccurs=\"unbounded\"/></xs:sequence>", "", XsdVersion.V10);
        XsdParticle? model = schema.EffectiveParticle(DocType(schema));
        Assert.AreEqual(0, model!.det.Get());
        Assert.IsTrue(XsdBigMatch.ParticleDeterministic(schema, model));
        Assert.AreEqual(1, model.det.Get());
        Assert.IsTrue(XsdBigMatch.ParticleDeterministic(schema, model));
        XsdSchema all = CompileImpl("<xs:all><xs:element name=\"a\"/></xs:all>", "", XsdVersion.V10);
        XsdParticle? allModel = all.EffectiveParticle(DocType(all));
        Assert.IsFalse(XsdBigMatch.ParticleDeterministic(all, allModel!));
        Assert.AreEqual(2, allModel!.det.Get());
    }

    private static XsdOpenContent Open(string mode, string @namespace)
    {
        XsdWildcard wc = new XsdWildcard();
        wc.nsMode = @namespace;
        wc.process = XsdWildcard.ProcessLax;
        return new XsdOpenContent(mode, wc);
    }

    [TestMethod]

    public void TestOpenContent()
    {
        XsdSchema schema = CompileImpl("<xs:sequence><xs:element name=\"a\"/><xs:element name=\"b\"/></xs:sequence>", "", XsdVersion.V11);
        XsdParticle? model = schema.EffectiveParticle(DocType(schema));
        XsdOpenContent interleave = Open(XsdOpenContent.ModeInterleave, XsdWildcard.NsAny);
        XsdOpenContent suffix = Open(XsdOpenContent.ModeSuffix, XsdWildcard.NsAny);

        Assert.AreEqual(new XsdMatchResult(true, true), XsdContentMatcher.ContentMatchesOpen(schema, model, KidsImpl(Of("a", "x", "b", "y")), interleave));
        Assert.AreEqual(new XsdMatchResult(true, true), XsdContentMatcher.ContentMatchesOpen(schema, model, KidsImpl(Of("x", "a", "b")), interleave));
        Assert.AreEqual(new XsdMatchResult(false, true), XsdContentMatcher.ContentMatchesOpen(schema, model, KidsImpl(Of("a", "x")), interleave));
        Assert.AreEqual(new XsdMatchResult(true, true), XsdContentMatcher.ContentMatchesOpen(schema, model, KidsImpl(Of("a", "b", "x", "y")), suffix));
        Assert.AreEqual(new XsdMatchResult(false, true), XsdContentMatcher.ContentMatchesOpen(schema, model, KidsImpl(Of("a", "x", "b")), suffix));
        // No open content: the plain matcher
        Assert.AreEqual(new XsdMatchResult(false, true), XsdContentMatcher.ContentMatchesOpen(schema, model, KidsImpl(Of("a", "x", "b")), null));
        Assert.AreEqual(new XsdMatchResult(true, true), XsdContentMatcher.ContentMatchesOpen(schema, model, KidsImpl(Of("a", "b")), null));
        // Empty content with open content
        Assert.AreEqual(new XsdMatchResult(true, true), XsdContentMatcher.ContentMatchesOpen(schema, null, KidsImpl(Of("x", "y")), interleave));
        Assert.AreEqual(new XsdMatchResult(true, true), XsdContentMatcher.ContentMatchesOpen(schema, null, KidsImpl(Of("x", "y")), suffix));
        // No limit of 600 children
        Assert.AreEqual(new XsdMatchResult(false, true), XsdContentMatcher.ContentMatchesOpen(schema, model, KidsImpl(Rep(5000, "x")), interleave));
        Assert.AreEqual(new XsdMatchResult(true, true), XsdContentMatcher.ContentMatchesOpen(schema, model, KidsImpl(Cat(Rep(2500, "x"), Of("a"), Rep(2500, "x"), Of("b"))), interleave));
    }

    [TestMethod]

    public void TestGreedyOpenAttribution()
    {
        XsdSchema schema = CompileImpl("<xs:sequence><xs:element name=\"a\"/></xs:sequence>", "", XsdVersion.V11);
        XsdParticle? model = schema.EffectiveParticle(DocType(schema));
        XsdOpenContent interleave = Open(XsdOpenContent.ModeInterleave, XsdWildcard.NsAny);
        // The first a belongs to the model, the second falls to the wildcard
        BitSet? open = XsdContentMatcher.GreedyOpenAttribution(schema, model, KidsImpl(Of("a", "a")), interleave);
        Assert.AreEqual(1, open!.Cardinality());
        Assert.IsTrue(open.Get(1));
        open = XsdContentMatcher.GreedyOpenAttribution(schema, model, KidsImpl(Of("x", "a", "y")), interleave)!;
        Assert.IsTrue(open!.Get(0));
        Assert.IsFalse(open.Get(1));
        Assert.IsTrue(open.Get(2));
        // Not applicable
        Assert.IsNull(XsdContentMatcher.GreedyOpenAttribution(schema, model, KidsImpl(Of("a", "a")), Open(XsdOpenContent.ModeSuffix, XsdWildcard.NsAny)));
        Assert.IsNull(XsdContentMatcher.GreedyOpenAttribution(schema, null, KidsImpl(Of("a")), interleave));

        XsdSchema repeat = CompileImpl("<xs:sequence><xs:element name=\"a\" minOccurs=\"0\" maxOccurs=\"unbounded\"/></xs:sequence>", "", XsdVersion.V11);
        XsdParticle? repeatModel = repeat.EffectiveParticle(DocType(repeat));
        // A repeatable model element takes the repeat (open025)
        Assert.IsTrue(XsdContentMatcher.GreedyOpenAttribution(repeat, repeatModel, KidsImpl(Of("a", "a", "a")), interleave)!.IsEmpty);
    }

    /// <summary>
    /// Large lists with open content: the verdict of each, also of one invalid item anywhere, which the open content must not
    /// excuse.
    /// </summary>
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = false)]
    [DataRow(600)]
    [DataRow(601)]
    [DataRow(5000)]
    public void TestLargeListWithOpenContent(int count)
    {
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(Xs +
            "<xs:element name=\"doc\"><xs:complexType><xs:openContent mode=\"interleave\"><xs:any processContents=\"skip\"/></xs:openContent>" +
            "<xs:sequence><xs:element name=\"a\" type=\"xs:int\" minOccurs=\"0\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType></xs:element></xs:schema>", null)], XsdVersion.V11, null);
        string Document(int invalid) =>
            "<doc>" + string.Concat(Enumerable.Range(0, count).Select(i => i == invalid ? "<a>x</a>" : i % 100 == 50 ? "<other/>" : "<a>1</a>")) + "</doc>";

        Assert.IsTrue(schema.ValidateText(Document(-1)).Valid);
        foreach (var invalid in new[] { 0, count / 2, count - 1 })
            Assert.HasCount(1, schema.ValidateText(Document(invalid)).Errors);
    }

    /// <summary>
    /// Many invalid children of one element: which of them the open content takes is decided once, not for each of them.
    /// </summary>
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = false)]
    [DataRow("1", 1)]
    [DataRow("3", 3)]
    [DataRow("unbounded", 3000)]
    public void TestManyInvalidChildrenWithOpenContent(string maxOccurs, int errors)
    {
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(Xs +
            "<xs:element name=\"doc\"><xs:complexType><xs:openContent mode=\"interleave\"><xs:any processContents=\"skip\"/></xs:openContent>" +
            $"<xs:sequence><xs:element name=\"a\" type=\"xs:int\" maxOccurs=\"{maxOccurs}\"/></xs:sequence></xs:complexType></xs:element></xs:schema>", null)], XsdVersion.V11, null);

        // The model takes the first children, the surplus ones are open content, which is not assessed
        Assert.HasCount(errors, schema.ValidateText("<doc>" + string.Concat(Enumerable.Repeat("<a>x</a>", 3000)) + "</doc>").Errors);
    }

    /// <summary>Large lists with open content have a verdict, soon.</summary>
    [TestMethod]
    [DataRow("##other", "unbounded", 300_000, false)]
    [DataRow("##any", "unbounded", 200_000, true)]
    [DataRow("##any", "4000", 8_000, false)]
    [Timeout(60_000, CooperativeCancellation = false)]
    public void TestVeryLargeListWithOpenContent(string open, string max, int count, bool isLastInvalid)
    {
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(Xs +
            $"<xs:element name=\"doc\"><xs:complexType><xs:openContent mode=\"interleave\"><xs:any namespace=\"{open}\" processContents=\"skip\"/></xs:openContent>" +
            $"<xs:sequence><xs:element name=\"a\" type=\"xs:int\" maxOccurs=\"{max}\"/></xs:sequence></xs:complexType></xs:element></xs:schema>", null)], XsdVersion.V11, null);

        XsdValidationResult result = schema.ValidateText("<doc>" + string.Concat(Enumerable.Repeat("<a>1</a>", count - 1)) + (isLastInvalid ? "<a>x</a>" : "<a>1</a>") + "</doc>");

        Assert.AreEqual(!isLastInvalid, result.Valid);
    }
    /// <summary>Open content after the model: the last child, which neither takes, is found without trying each end of the model.</summary>
    [TestMethod]
    [DataRow("<c>1</c>", true)]
    [DataRow("<b>1</b>", false)]
    [Timeout(30_000, CooperativeCancellation = false)]
    public void TestVeryLargeListWithSuffixOpenContent(string last, bool isValid)
    {
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(Xs +
            "<xs:element name=\"doc\"><xs:complexType><xs:openContent mode=\"suffix\"><xs:any notQName=\"b\" processContents=\"skip\"/></xs:openContent>" +
            "<xs:sequence><xs:element name=\"a\" type=\"xs:int\" minOccurs=\"0\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType></xs:element></xs:schema>", null)], XsdVersion.V11, null);

        Assert.AreEqual(isValid, schema.ValidateText("<doc>" + string.Concat(Enumerable.Repeat("<a>1</a>", 200_000)) + last + "</doc>").Valid);
    }

    /// <summary>A large list whose attribution costs too much has no verdict, soon instead of after minutes.</summary>
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = false)]
    public void TestAttributionOfHugeListEnds()
    {
        XsdSchema schema = XsdSchema.Compile([XsdSchemaSource.OfText(Xs +
            "<xs:element name=\"doc\"><xs:complexType><xs:openContent mode=\"interleave\"><xs:any processContents=\"skip\"/></xs:openContent>" +
            "<xs:sequence><xs:element name=\"a\" type=\"xs:int\" maxOccurs=\"50000\"/></xs:sequence></xs:complexType></xs:element></xs:schema>", null)], XsdVersion.V11, null);

        Assert.ThrowsExactly<XsdUnsupportedException>(() => schema.ValidateText("<doc>" + string.Concat(Enumerable.Repeat("<a>1</a>", 99_999)) + "<a>x</a></doc>"));
    }

    private static readonly List<BigCase> BigCases = new();

    private static void Big(string name, string model, string extra, List<string> kids, bool valid)
    {
        BigCases.Add(new BigCase(name, model, extra, kids, valid));
    }

    static XsdContentMatcherTest()
    {
        Big("seq-bounded-ok", "<xs:sequence><xs:element name=\"a\" maxOccurs=\"1000\"/></xs:sequence>", "", Rep(1000, "a"), true);
        Big("seq-min-met", "<xs:sequence><xs:element name=\"a\" minOccurs=\"700\" maxOccurs=\"unbounded\"/><xs:element name=\"b\"/></xs:sequence>", "", Cat(Rep(700, "a"), Of("b")), true);
        Big("repeated-pair", "<xs:sequence maxOccurs=\"unbounded\"><xs:element name=\"k\"/><xs:element name=\"v\"/></xs:sequence>", "", Rep(400, "k", "v"), true);
        Big("repeated-pair-broken", "<xs:sequence maxOccurs=\"unbounded\"><xs:element name=\"k\"/><xs:element name=\"v\"/></xs:sequence>", "", Cat(Rep(400, "k", "v"), Of("k")), false);
        Big("repeated-pair-optional-v", "<xs:sequence maxOccurs=\"unbounded\"><xs:element name=\"k\"/><xs:element name=\"v\" minOccurs=\"0\"/></xs:sequence>", "", Cat(Rep(350, "k"), Rep(350, "k", "v")), true);
        Big("choice-unbounded", "<xs:choice maxOccurs=\"unbounded\"><xs:element name=\"p\"/><xs:element name=\"q\"/></xs:choice>", "", Rep(300, "p", "q", "q"), true);
        Big("choice-unbounded-stranger", "<xs:choice maxOccurs=\"unbounded\"><xs:element name=\"p\"/><xs:element name=\"q\"/></xs:choice>", "", Cat(Rep(400, "p", "q"), Of("r")), false);
        Big("choice-of-sequences", "<xs:choice maxOccurs=\"unbounded\"><xs:sequence><xs:element name=\"p\"/><xs:element name=\"q\"/></xs:sequence><xs:element name=\"r\"/></xs:choice>", "", Rep(300, "p", "q", "r"), true);
        Big("choice-of-sequences-broken", "<xs:choice maxOccurs=\"unbounded\"><xs:sequence><xs:element name=\"p\"/><xs:element name=\"q\"/></xs:sequence><xs:element name=\"r\"/></xs:choice>", "", Cat(Rep(300, "p", "q", "r"), Of("p", "r")), false);
        Big("header-body-footer", "<xs:sequence><xs:element name=\"h\" minOccurs=\"0\"/><xs:element name=\"i\" maxOccurs=\"unbounded\"/><xs:element name=\"f\" minOccurs=\"0\"/></xs:sequence>", "", Cat(Of("h"), Rep(900, "i"), Of("f")), true);
        Big("footer-before-items", "<xs:sequence><xs:element name=\"h\" minOccurs=\"0\"/><xs:element name=\"i\" maxOccurs=\"unbounded\"/><xs:element name=\"f\" minOccurs=\"0\"/></xs:sequence>", "", Cat(Of("f"), Rep(900, "i")), false);
        Big("wildcard-unbounded", "<xs:sequence><xs:any processContents=\"skip\" maxOccurs=\"unbounded\"/></xs:sequence>", "", Rep(400, "x", "y"), true);
        Big("wildcard-namespace", "<xs:sequence><xs:any namespace=\"##other\" processContents=\"skip\" maxOccurs=\"unbounded\"/></xs:sequence>", "", Cat(Rep(700, "{urn:p}x"), Of("local")), false);
        Big("substitution-members", "<xs:sequence><xs:element ref=\"h\" maxOccurs=\"unbounded\"/></xs:sequence>", "<xs:element name=\"h\"/><xs:element name=\"m1\" substitutionGroup=\"h\"/><xs:element name=\"m2\" substitutionGroup=\"h\"/>", Rep(300, "h", "m1", "m2"), true);
        Big("substitution-abstract-head", "<xs:sequence><xs:element ref=\"h\" maxOccurs=\"unbounded\"/></xs:sequence>", "<xs:element name=\"h\" abstract=\"true\"/><xs:element name=\"m1\" substitutionGroup=\"h\"/>", Cat(Rep(700, "m1"), Of("h")), false);
        Big("group-ref", "<xs:sequence><xs:group ref=\"g\" maxOccurs=\"unbounded\"/></xs:sequence>", "<xs:group name=\"g\"><xs:sequence><xs:element name=\"a\"/><xs:element name=\"b\" minOccurs=\"0\"/></xs:sequence></xs:group>", Cat(Rep(350, "a", "b"), Rep(10, "a")), true);
        Big("removed-particle", "<xs:sequence><xs:element name=\"a\" maxOccurs=\"unbounded\"/><xs:element name=\"z\" minOccurs=\"0\" maxOccurs=\"0\"/></xs:sequence>", "", Cat(Rep(700, "a"), Of("z")), false);
    }

    /// <summary>
    /// Above 600 children the linear counting matcher decides every name-deterministic model (go-xslt
    /// <code>TestLargeContentModels</code>).
    /// </summary>
    [TestMethod]
    public void TestLargeContentModels()
    {
        foreach (BigCase @case in BigCases)
            foreach (var version in Enum.GetValues<XsdVersion>())
            {
                string label = @case.Name + "/" + version.ID;
                XsdSchema schema = CompileImpl(@case.Model, @case.Extra, version);
                Assert.IsTrue(@case.Kids.Count > 600, label + " kids");
                XsdMatchResult result = Match(schema, @case.Kids);
                Assert.IsTrue(result.Decided, label + " decided");
                Assert.IsTrue(@case.Valid == result.Matched, label);
            }
    }

    /// <summary>
    /// The same models on instances of at most 600 children, where the counting matcher's positive
    /// verdict is taken first and the position-set matcher decides the rest: both engines agree on the
    /// verdict.
    /// </summary>
    [TestMethod]
    public void TestSmallInstancesAgreeWithCountingMatcher()
    {
        foreach (BigCase @case in BigCases)
        {
            XsdSchema schema = CompileImpl(@case.Model, @case.Extra, XsdVersion.V10);
            XsdParticle? model = schema.EffectiveParticle(DocType(schema));
            // Keep every 20th child run: both ends of the instance stay
            List<string> small = new();
            List<string> kids = @case.Kids;
            for (int i = 0; i < kids.Count; i++)
                if (i < 8 || i >= kids.Count - 8 || i % 20 == 0)
                    small.Add(kids[i]);
            XsdMatchResult nfa = XsdContentMatcher.ContentMatches(schema, model, KidsImpl(small));
            XsdMatchResult count = XsdBigMatch.CountMatch(schema, model!, KidsImpl(small));
            if (nfa.Decided && count.Decided)
                Assert.IsTrue(nfa.Matched == count.Matched, @case.Name);
        }
    }

    /// <summary>
    /// The bounds on recursion: very deep content models give no verdict, they do not overflow the
    /// stack.
    /// </summary>
    [TestMethod]
    public void TestDeeplyNestedModelsAreBounded()
    {
        XsdSchema schema = CompileImpl("<xs:sequence><xs:element name=\"a\"/></xs:sequence>", "", XsdVersion.V10);
        XsdElementDecl decl = new XsdElementDecl(new XsdName("", "a"));
        XsdParticle deep = new XsdParticle(1, 1, decl);
        for (int i = 0; i < 20000; i++)
        {
            XsdModelGroup group = new XsdModelGroup(XsdCompositor.Sequence);
            group.particles.Add(deep);
            deep = new XsdParticle(1, 1, group);
        }
        List<IXdmNode> kids = KidsImpl(Of("a"));
        Assert.IsFalse(XsdBigMatch.ParticleDeterministic(schema, deep));
        Assert.IsFalse(XsdContentMatcher.ContentMatches(schema, deep, kids).Decided);
        Assert.AreEqual(new XsdMatchResult(false, false), XsdBigMatch.CountMatch(schema, deep, kids));
        try
        {
            XsdUpa.CheckUPA(schema, deep);
            Assert.Fail();
        }
        catch (XsdUnsupportedException)
        {
            // expected
        }
        try
        {
            XsdUpa.UpaNullable(deep);
            Assert.Fail();
        }
        catch (XsdUnsupportedException)
        {
            // expected
        }
    }
}
