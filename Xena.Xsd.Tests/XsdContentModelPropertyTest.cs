// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;

namespace Xena.Xsd.Tests;

/// <summary>
/// Property based tests for content models (XML Schema 1.1 Part 1, sections 3.8 and 3.9, Element
/// Sequence Valid): generated models of nested sequence and choice groups with element particles
/// and occurrence ranges are translated into a Java regular expression over the child element
/// names; for every model that compiles (the Unique Particle Attribution constraint refuses some),
/// an instance is valid exactly when the regular expression matches the sequence of its children,
/// under both versions, which must also agree on whether the model compiles.
/// </summary>
[TestClass]
public sealed class XsdContentModelPropertyTest
{
    private static readonly string[] Names = { "a", "b", "c" };
    private const int MaxDepth = 3;

    /// <summary>A generated model: the particle as schema text and as Java regular expression over the names.</summary>
    private sealed record Model(string Xsd, string Java)
    {}

    /// <summary>A generated model with the child name sequences of the instances to test.</summary>
    private sealed record ModelCase(Model Model, List<string> Children)
    {}

    private static int DrawImpl(ChoiceSequence choices, int maxInclusive)
    {
        return (int)choices.Draw(maxInclusive);
    }


    private static string[] DrawOccurs(ChoiceSequence choices)
    {
        int min = DrawImpl(choices, 2);
        int max = DrawImpl(choices, 3);
        if (max == 0)
        {
            // Unbounded
            return new string[] { " minOccurs=\"" + min + "\" maxOccurs=\"unbounded\"", "{" + min + ",}" };
        }
        int upper = Math.Max(min, max);
        return new string[] { " minOccurs=\"" + min + "\" maxOccurs=\"" + upper + "\"", "{" + min + "," + upper + "}" };
    }

    private static Model DrawParticle(ChoiceSequence choices, int depth)
    {
        string[] occurs = DrawOccurs(choices);
        if (depth >= MaxDepth || DrawImpl(choices, 2) == 0)
        {
            string name = Names[DrawImpl(choices, Names.Length - 1)];
            return new Model("<xs:element name=\"" + name + "\" type=\"xs:string\"" + occurs[0] + "/>", "(?:" + name + ",)" + occurs[1]);
        }
        bool choice = DrawImpl(choices, 1) == 1;
        string compositor = choice ? "choice" : "sequence";
        StringBuilder xsd = new StringBuilder("<xs:").Append(compositor).Append(occurs[0]).Append('>');
        StringBuilder java = new StringBuilder("(?:");
        int children = 1 + DrawImpl(choices, 2);
        for (int i = 0; i < children; ++i)
        {
            Model child = DrawParticle(choices, depth + 1);
            xsd.Append(child.Xsd);
            if (choice && i > 0)
                java.Append('|');
            java.Append(child.Java);
        }
        xsd.Append("</xs:").Append(compositor).Append('>');
        java.Append(')').Append(occurs[1]);
        return new Model(xsd.ToString(), java.ToString());
    }


    private static Generator<string> ChildrenImpl(Pattern pattern)
    {
        Generator<string> guided = choices => {
            StringBuilder sb = new StringBuilder();
            int length = DrawImpl(choices, 6);
            for (int i = 0; i < length; ++i)
            {
                StringBuilder candidates = new StringBuilder();
                foreach (var name in Names)
                {
                    Matcher matcher = pattern.Matcher(sb + name + ",");
                    if (matcher.Matches() || matcher.HitEnd())
                        candidates.Append(name);
                }
                if (candidates.Length == 0)
                    break;
                sb.Append(candidates[DrawImpl(choices, candidates.Length - 1)]).Append(',');
            }
            return sb.ToString();
        };
        Generator<string> random = Generators.Lists(Generators.Of(Names), 0, 6).Map(names => {
            StringBuilder sb = new StringBuilder();
            foreach (var name in names)
                sb.Append(name).Append(',');
            return sb.ToString();
        });
        return Generators.OneOf(guided, random);
    }

    private static string Instance(string children)
    {
        StringBuilder sb = new StringBuilder("<r>");
        foreach (var name in children.JavaSplit(","))
            if (name.Length != 0)
                sb.Append('<').Append(name).Append("/>");
        return sb.Append("</r>").ToString();
    }

    /// <summary>
    /// Model property: an instance is valid exactly when the sequence of its child names matches the
    /// regular expression of the content model.
    /// </summary>
    [TestMethod]
    public void TestContentModelMatchesRegex()
    {
        Generator<Model> models = choices => {
            // The content model of the complex type is a group
            Model root = DrawParticle(choices, 1);
            if (root.Xsd.StartsWith("<xs:element", StringComparison.Ordinal))
                return new Model("<xs:sequence>" + root.Xsd + "</xs:sequence>", root.Java);
            return root;
        };
        new PropertyChecker().SetTries(400)
                                                    .ForAll(models.FlatMap(model => Generators.Lists(ChildrenImpl(Pattern.Compile(model.Java)), 1, 8)
                                                                                                                                                .Map(children => new ModelCase(model, children))), @case => {
                                                                          Model model = @case.Model;
                                                                          string schema = XsdPropertyTestHelper.SchemaStart +
                                                                              "<xs:element name=\"r\"><xs:complexType>" +
                                                                              model.Xsd +
                                                                              "</xs:complexType></xs:element>" +
                                                                              XsdPropertyTestHelper.SchemaEnd;
                                                                          XsdSchema[]? schemas = XsdPropertyTestHelper.CompileBoth(schema);
                                                                          if (schemas == null)
                                                                              return;
                                                                          Pattern pattern = Pattern.Compile(model.Java);
                                                                          foreach (var childrenText in @case.Children)
                                                                          {
                                                                              string instance = Instance(childrenText);
                                                                              bool expected = pattern.Matcher(childrenText).Matches();
                                                                              Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidInstance(schemas[0], instance)), model.Xsd + " " + instance + " (1.0)");
                                                                              Assert.AreEqual((expected), (XsdPropertyTestHelper.IsValidInstance(schemas[1], instance)), model.Xsd + " " + instance + " (1.1)");
                                                                          }
                                                                      });
    }

    /// <summary>
    /// Whether the children match the model when each is taken by the model or skipped by the open content: every choice that keeps
    /// the pins is tried.
    /// </summary>
    private static bool ParseExists(Pattern pattern, string[] children, int pinned, int pinnedOpen)
    {
        for (int open = 0; open < 1 << children.Length; open++)
        {
            if ((open & ((1 << pinned) - 1)) != pinnedOpen)
                continue;
            string taken = string.Concat(children.Where((_, i) => (open & (1 << i)) == 0).Select(n => n + ","));
            if (pattern.Matcher(taken).Matches())
                return true;
        }
        return false;
    }

    /// <summary>
    /// Open content (interleave, any name): an instance is valid exactly when leaving out some of its children matches the regular
    /// expression of the model, and the children are given to the model greedily from the left.
    /// </summary>
    [TestMethod]
    public void TestOpenContentMatchesRegex()
    {
        XsdOpenContent interleave = new XsdOpenContent(XsdOpenContent.ModeInterleave, new XsdWildcard { nsMode = XsdWildcard.NsAny, process = XsdWildcard.ProcessSkip });
        Generator<Model> models = choices => DrawParticle(choices, 2);
        Generator<List<string>> children = Generators.Lists(Generators.Lists(Generators.Of([.. Names, "x"]), 0, 7).Map(l => string.Join(',', l)), 1, 6);
        new PropertyChecker().SetTries(1500).ForAll(models.FlatMap(model => children.Map(c => new ModelCase(model, c))), @case =>
        {
            XsdSchema[]? schemas = XsdPropertyTestHelper.CompileBoth(XsdPropertyTestHelper.SchemaStart +
                "<xs:element name=\"r\"><xs:complexType><xs:sequence>" + @case.Model.Xsd + "</xs:sequence></xs:complexType></xs:element>" + XsdPropertyTestHelper.SchemaEnd);
            if (schemas == null)
                return;
            XsdSchema schema = schemas[1];
            XsdParticle? particle = schema.EffectiveParticle((XsdComplexType)schema.elements.Values.Single(e => e.name.Local == "r").type!);
            if (particle == null)
                return;
            Pattern pattern = Pattern.Compile(@case.Model.Java);
            foreach (var text in @case.Children)
            {
                string[] names = text.Split(',', StringSplitOptions.RemoveEmptyEntries);
                List<IXdmNode> kids = names.Select(n => IXdmNode.CreateElement(new XdmQName(n))).ToList();
                string label = @case.Model.Xsd + " " + text;

                bool valid = ParseExists(pattern, names, 0, 0);
                Assert.AreEqual(new XsdMatchResult(valid, true), XsdContentMatcher.ContentMatchesOpen(schema, particle, kids, interleave), label);

                if (!valid)
                    continue;
                int open = 0;
                for (int i = 0; i < names.Length; i++)
                    if (!ParseExists(pattern, names, i + 1, open))
                        open |= 1 << i;
                BitSet attributed = XsdContentMatcher.GreedyOpenAttribution(schema, particle, kids, interleave)!;
                Assert.AreEqual(open, Enumerable.Range(0, names.Length).Where(attributed.Get).Sum(i => 1 << i), label);
            }
        });
    }
}