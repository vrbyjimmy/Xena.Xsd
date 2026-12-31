// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Globalization;
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Xdm;
using static Xena.Xsd.Tests.XsdTestSupport;
using static Xena.Xsd.XsdValidationRun;

namespace Xena.Xsd.Tests;

/// <summary>
/// The attribution of children to the particles they matched
/// (XsdDeclAttribution), against a reference that needs no automaton:
/// the model with the particles of the name renamed apart, matched by
/// XsdContentMatcher for every assignment of the new names (go-xslt
/// <code>TestAttributionMatchesCounting</code> compares with its counting
/// matcher instead, which records no declarations here).
/// </summary>
[TestClass]
public sealed class XsdDeclAttributionTest
{
    private static readonly string[] Models = { "<xs:sequence><xs:element name=\"a\" type=\"xs:string\" nillable=\"true\" minOccurs=\"0\" maxOccurs=\"2\"/><xs:element name=\"b\"/><xs:element name=\"a\" type=\"xs:string\" maxOccurs=\"unbounded\"/></xs:sequence>",
        "<xs:choice maxOccurs=\"3\"><xs:sequence><xs:element name=\"b\"/><xs:element name=\"a\" type=\"xs:string\"/></xs:sequence><xs:sequence><xs:element name=\"c\"/><xs:element name=\"a\" type=\"xs:string\" default=\"x\" minOccurs=\"0\"/></xs:sequence></xs:choice>",
        "<xs:sequence><xs:choice minOccurs=\"0\" maxOccurs=\"unbounded\"><xs:element name=\"a\" type=\"xs:string\"/><xs:element name=\"b\"/></xs:choice><xs:element name=\"c\"/><xs:element name=\"a\" type=\"xs:string\" fixed=\"1\" minOccurs=\"0\"/></xs:sequence>",
        "<xs:sequence><xs:element name=\"a\" type=\"xs:string\" nillable=\"true\" minOccurs=\"0\" maxOccurs=\"200\"/><xs:element name=\"b\"/><xs:element name=\"a\" type=\"xs:string\" minOccurs=\"0\"/><xs:element name=\"c\" minOccurs=\"0\"/></xs:sequence>" };
    private const int MaxKids = 6;

    private static XsdSchema CompileImpl(string model)
    {
        Compiled compiled = XsdTestSupport.Compile("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"r\"><xs:complexType>" +
            model +
            "</xs:complexType></xs:element></xs:schema>", null, XsdVersion.V10);
        Assert.AreEqual(Verdict.Valid, compiled.Verdict, compiled.Message);
        return compiled.Schema!;
    }

    /// <summary>The element declarations of a name in the particle tree, in document order.</summary>
    private static void CollectDeclsRecursive(XsdParticle particle, string name, List<XsdElementDecl> @out)
    {
        if (particle.term is XsdElementDecl decl)
        {
            if (decl.name.Local.Equals(name))
                @out.Add(decl);
        }
        else
            if (particle.term is XsdModelGroup mg)
                foreach (var sub in mg.particles)
                    CollectDeclsRecursive(sub, name, @out);
    }

    private static List<IXdmNode> Kids(string names)
    {
        List<IXdmNode> ret = new();
        for (int i = 0; i < names.Length; i++)
        {
            char c = names[i];
            // '1' and '2' stand for the renamed particles a1 and a2
            ret.Add(IXdmNode.CreateElement(new XdmQName(c == '1' || c == '2' ? "a" + c : char.ToString(c))));
        }
        return ret;
    }

    [TestMethod]

    public void TestAttributionMatchesRenamedModel()
    {
        foreach (var modelText in Models)
        {
            XsdSchema schema = CompileImpl(modelText);
            int first = modelText.IndexOf("name=\"a\"", StringComparison.Ordinal);
            int second = modelText.IndexOf("name=\"a\"", first + 1);
            XsdSchema renamed = CompileImpl(modelText[0..first] +
                "name=\"a1\"" +
                modelText[(first + 8)..second] +
                "name=\"a2\"" +
                modelText[(second + 8)..]);
            XsdComplexType? type = (XsdComplexType)schema.elements.Get(new XsdName("", "r")!)!.type!;
            ChildModel model = new XsdValidationRun(schema).ChildModelOf(type!);
            Assert.IsNotNull(model.split, modelText);
            Assert.IsTrue(model.split.Contains(new XsdName("", "a")), modelText);
            List<XsdElementDecl> declsOfA = new();
            CollectDeclsRecursive(model.particle!, "a", declsOfA);
            Assert.AreEqual(2, declsOfA.Count, modelText);
            XsdParticle? renamedParticle = renamed.EffectiveParticle((XsdComplexType)renamed.elements.Get(new XsdName("", "r"))!.type!);
            int compared = 0;
            // Every sequence over a, b and c up to MAX_KIDS children
            List<string> queue = [""];
            while (queue.Count != 0)
            {
                string names = queue.RemoveFirst();
                if (names.Length < MaxKids)
                    foreach (var s in new string[] { "a", "b", "c" })
                        queue.Add(names + s);
                List<IXdmNode> kids = Kids(names);
                if (!XsdContentMatcher.ContentMatches(schema, model.particle, kids).Matched)
                    continue;
                // The reference: the assignments of a1/a2 under which the renamed model matches
                int @as = names.Count(c => c == 'a');
                string? only = null;
                int matches = 0;
                for (int mask = 0; mask < (1 << @as); mask++)
                {
                    StringBuilder sb = new StringBuilder();
                    int a = 0;
                    for (int i = 0; i < names.Length; i++)
                        if (names[i] == 'a')
                            sb.Append((mask & (1 << a++)) == 0 ? '1' : '2');
                        else
                            sb.Append(names[i]);
                    if (XsdContentMatcher.ContentMatches(renamed, renamedParticle, Kids(sb.ToString())).Matched)
                    {
                        matches++;
                        only = sb.ToString();
                    }
                }
                Assert.AreEqual(1, matches, names + " in " + modelText);
                XsdElementDecl[] got = new XsdElementDecl[kids.Count];
                XsdDeclAttribution.AttributeDecls(schema, model, kids, got);
                for (int i = 0; i < names.Length; i++)
                    if (names[i] == 'a')
                    {
                        Assert.AreSame(declsOfA[only![i] - '1'], got[i], names + ", child " + i + " in " + modelText);
                        compared++;
                    }
            }
            Assert.IsTrue(compared > 0, modelText);
        }
    }
}
