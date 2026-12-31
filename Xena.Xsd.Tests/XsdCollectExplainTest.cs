// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;

namespace Xena.Xsd.Tests;

/// <summary>
/// Error collection, content-model explanations and the `msg:message` convention (go-xslt
/// <code>collect_explain_test.go</code> plus tests of the port's own: first-error identity, error
/// limit, naming and wording).
/// </summary>
[TestClass]
public sealed class XsdCollectExplainTest
{
    private const string Xs = "xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"";
    private static readonly string Msg = "xmlns:msg=\"" + XsdConstants.NsMessages + "\"";

    private static XsdSchema CompileImpl(string schema, XsdVersion version)
    {
        return XsdSchema.Compile([XsdSchemaSource.OfText(schema, null)], version, new XsdCompileOptions());
    }

    private static XsdError? ByRule(List<XsdError> errors, string rule)
    {
        foreach (var error in errors)
            if (error.Rule.Equals(rule))
                return error;
        return null;
    }

    private static HashSet<string> Kinds(XsdValidationResult result)
    {
        HashSet<string> ret = new();
        foreach (var error in result.Errors)
            ret.Add(error.Kind);
        return ret;
    }

    [TestMethod]

    public void TestMessageNamespace()
    {
        Assert.AreEqual("urn:fdc:helger.com:phoxtrot:xsd:messages", XsdConstants.NsMessages);
    }

    [TestMethod]

    public void TestErrorCollection()
    {
        string schemaText = "<xs:schema " +
            Xs +
            ">" +
            "<xs:element name='doc'><xs:complexType><xs:sequence>" +
            "<xs:element name='row' maxOccurs='unbounded'><xs:complexType><xs:sequence>" +
            "<xs:element name='n' type='xs:int'/>" +
            "</xs:sequence><xs:attribute name='id' type='xs:int' use='required'/></xs:complexType></xs:element>" +
            "</xs:sequence></xs:complexType></xs:element></xs:schema>";
        string inst = "<doc>\n" +
            "  <row id='1'><n>x</n></row>\n" +
            "  <row><n>2</n></row>\n" +
            "  <row id='y'><n>3</n></row>\n" +
            "</doc>";
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            XsdSchema schema = CompileImpl(schemaText, version);
            XsdValidationResult result = schema.ValidateText(inst);
            Assert.IsFalse(result.Valid);
            Assert.AreEqual(3, result.Errors.Count);
            for (int i = 1; i < result.Errors.Count; i++)
            {
                XsdError a = result.Errors[i - 1];
                XsdError b = result.Errors[i];
                Assert.IsTrue(a.Line < b.Line || (a.Line == b.Line && a.Column <= b.Column), "document order: " + a + " then " + b);
            }
            string[] paths = { "/doc[1]/row[1]/n[1]", "/doc[1]/row[2]", "/doc[1]/row[3]" };
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(paths[i], result.Errors[i].Path);
                Assert.IsTrue(result.Errors[i].Line > 0);
            }
            Assert.AreEqual(2, schema.ValidateText(inst, new XsdValidationOptions().SetMaxErrors(2)).Errors.Count);
            Assert.AreEqual(1, schema.ValidateText(inst, new XsdValidationOptions().SetMaxErrors(1)).Errors.Count);
            result = schema.ValidateText("<doc><row id='1'><n>1</n></row></doc>", new XsdValidationOptions().SetMaxErrors(1));
            Assert.IsTrue(result.Valid);
            Assert.IsTrue(result.Errors.Count == 0);
        }
    }

    [TestMethod]

    public void TestContentModelExplanation()
    {
        string schemaText = "<xs:schema " +
            Xs +
            ">" +
            "<xs:element name='s'><xs:complexType><xs:sequence>" +
            "<xs:element name='a'/><xs:element name='b'/><xs:element name='c' minOccurs='0' maxOccurs='2'/>" +
            "</xs:sequence></xs:complexType></xs:element>" +
            "<xs:element name='ch'><xs:complexType><xs:choice>" +
            "<xs:element name='x'/><xs:element name='y'/>" +
            "</xs:choice></xs:complexType></xs:element></xs:schema>";
        string[][] cases = [ [ "<s><a/><c/></s>", "missing", "b" ],
                                                                    [ "<s><a/><b/><c/><c/><c/></s>", "too-many", "c" ],
                                                                    [ "<s><a/><b/><z/></s>", "unexpected", "z" ],
                                                                    [ "<s><b/><a/></s>", "order", "" ],
                                                                    [ "<s><a/></s>", "missing", "b" ] ];
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            XsdSchema schema = CompileImpl(schemaText, version);
            foreach (string[] @case in cases)
            {
                XsdValidationResult result = schema.ValidateText(@case[0]);
                Assert.IsFalse(result.Valid, @case[0]);
                bool found = false;
                foreach (var error in result.Errors)
                    if (error.Kind.Equals(@case[1]) && (@case[2].Length == 0 || error.Particle.EndsWith(@case[2], StringComparison.Ordinal)))
                        found = true;
                Assert.IsTrue(found, @case[0] + " has no " + @case[1] + " error for " + @case[2] + ": " + JavaExtensions.JavaString(result.Errors));
            }
            // Two independent defects are both reported
            HashSet<string> kinds = Kinds(schema.ValidateText("<s><a/><c/><c/><c/></s>"));
            Assert.IsTrue(kinds.Contains("missing") && kinds.Contains("too-many"), kinds.ToString());
            // An empty choice that requires one branch
            XsdValidationResult empty = schema.ValidateText("<ch/>");
            Assert.IsFalse(empty.Valid);
            Assert.AreEqual("missing", empty.Errors[0].Kind);
            Assert.AreEqual("cvc-complex-type.2.4", empty.Errors[0].Code);
        }
    }

    [TestMethod]

    public void TestExplanationWording()
    {
        string schemaText = "<xs:schema " +
            Xs +
            " xmlns='urn:t' targetNamespace='urn:t' elementFormDefault='qualified'>" +
            "<xs:element name='s'><xs:complexType><xs:sequence>" +
            "<xs:element name='a'/><xs:element name='b'/></xs:sequence></xs:complexType></xs:element>" +
            "<xs:element name='g'><xs:complexType><xs:sequence><xs:choice>" +
            "<xs:element name='x'/><xs:element name='y'/></xs:choice><xs:element name='z'/>" +
            "</xs:sequence></xs:complexType></xs:element>" +
            "</xs:schema>";
        XsdSchema schema = CompileImpl(schemaText, XsdVersion.V10);
        XsdError error = schema.ValidateText("<s xmlns='urn:t'><a/></s>").Errors[0];
        Assert.AreEqual("element b is missing in s", error.Message);
        Assert.AreEqual("{urn:t}b", error.Particle);
        Assert.AreEqual("/s[1]", error.Path);
        error = schema.ValidateText("<t:s xmlns:t='urn:t'><t:a/></t:s>").Errors[0];
        Assert.AreEqual("element t:b is missing in t:s", error.Message);
        error = schema.ValidateText("<s xmlns='urn:t'><a/><b/><z xmlns=''/></s>").Errors[0];
        Assert.AreEqual("unexpected", error.Kind);
        Assert.AreEqual("element {}z is not allowed in s".Replace("{}", ""), error.Message);
        error = schema.ValidateText("<s xmlns='urn:t'><b/><a/></s>").Errors[0];
        Assert.AreEqual("order", error.Kind);
        Assert.AreEqual("element b is not allowed at this position in s, expected a", error.Message);
        error = schema.ValidateText("<g xmlns='urn:t'><x/><y/><z/></g>").Errors[0];
        Assert.AreEqual("too-many", error.Kind);
        Assert.AreEqual("element y: the choice of x, y occurs more often than allowed (maximum 1) in g", error.Message);
    }

    [TestMethod]
    public void TestTooManyNamesEveryElementOfANestedGroup()
    {
        // A nested group before two siblings: each of them is named (the index of the finished group was removed by value)
        string schemaText = "<xs:schema " +
            Xs +
            "><xs:element name='g'><xs:complexType><xs:sequence><xs:choice>" +
            "<xs:sequence><xs:element name='a'/><xs:element name='b'/></xs:sequence>" +
            "<xs:element name='c'/><xs:element name='d'/>" +
            "</xs:choice><xs:element name='z'/></xs:sequence></xs:complexType></xs:element></xs:schema>";
        XsdSchema schema = CompileImpl(schemaText, XsdVersion.V10);
        XsdError error = schema.ValidateText("<g><c/><d/><z/></g>").Errors[0];
        Assert.AreEqual("too-many", error.Kind);
        Assert.AreEqual("element d: the choice of a, b, c, d occurs more often than allowed (maximum 1) in g", error.Message);
    }

    [TestMethod]

    public void TestCardinalityMessages()
    {
        string schemaText = "<xs:schema " +
            Xs +
            " " +
            Msg +
            ">" +
            "<xs:element name='s'><xs:complexType><xs:sequence>" +
            "<xs:element name='a'><xs:annotation><xs:appinfo>" +
            "<msg:message on='missing' rule='R1' xml:lang='en'>a is required</msg:message>" +
            "<msg:message on='missing' rule='R1' xml:lang='de'>a fehlt</msg:message>" +
            "<msg:message on='too-many' rule='R2'>only one a</msg:message>" +
            "</xs:appinfo></xs:annotation></xs:element>" +
            "<xs:element name='b' minOccurs='0'/>" +
            "</xs:sequence>" +
            "<xs:attribute name='k' use='required'><xs:annotation><xs:appinfo>" +
            "<msg:message on='missing' rule='R3' xml:lang='fr'>k manque</msg:message>" +
            "<msg:message on='missing' rule='R3'>k missing</msg:message>" +
            "</xs:appinfo></xs:annotation></xs:attribute>" +
            "</xs:complexType></xs:element></xs:schema>";
        string[][] cases = [ [ "<s k='1'><b/></s>", "de", "R1", "a fehlt" ],
                                                                    [ "<s k='1'><b/></s>", "de-CH", "R1", "a fehlt" ],
                                                                    [ "<s k='1'><b/></s>", "DE", "R1", "a fehlt" ],
                                                                    [ "<s k='1'><b/></s>", "en", "R1", "a is required" ],
                                                                    [ "<s k='1'><a/><a/></s>", "en", "R2", "only one a" ],
                                                                    [ "<s><a/></s>", "fr", "R3", "k manque" ],
                                                                    [ "<s><a/></s>", "it", "R3", "k missing" ] ];
        foreach (var version in Enum.GetValues<XsdVersion>())
        {
            XsdSchema schema = CompileImpl(schemaText, version);
            foreach (string[] @case in cases)
            {
                XsdValidationResult result = schema.ValidateText(@case[0], new XsdValidationOptions().SetLanguage(@case[1]));
                Assert.IsFalse(result.Valid, @case[0]);
                XsdError? error = ByRule(result.Errors, @case[2]);
                Assert.IsNotNull(error, @case[0] + " lang=" + @case[1] + ": " + JavaExtensions.JavaString(result.Errors));
                Assert.AreEqual(@case[3], error.Message);
            }
            // without a language: no xml:lang first, else the first entry
            XsdError noLang = schema.ValidateText("<s><a/></s>").Errors[0];
            Assert.AreEqual("R3", noLang.Rule);
            Assert.AreEqual("k missing", noLang.Message);
        }
    }

    [TestMethod]

    public void TestGoXsltNamespaceIsNotRecognised()
    {
        string schema = "<xs:schema " +
            Xs +
            " xmlns:msg='https://github.com/tim-riep/go-xslt/xsd/messages'>" +
            "<xs:element name='s'><xs:complexType><xs:sequence>" +
            "<xs:element name='a'><xs:annotation><xs:appinfo>" +
            "<msg:message on='missing' rule='R1'>a is required</msg:message>" +
            "</xs:appinfo></xs:annotation></xs:element>" +
            "</xs:sequence></xs:complexType></xs:element></xs:schema>";
        XsdError error = CompileImpl(schema, XsdVersion.V10).ValidateText("<s/>").Errors[0];
        Assert.AreEqual("", error.Rule);
        Assert.AreEqual("element a is missing in s", error.Message);
    }

    [TestMethod]

    public void TestMissingAttributesAreAllReported()
    {
        string schemaText = "<xs:schema " +
            Xs +
            ">" +
            "<xs:element name='e'><xs:complexType>" +
            "<xs:attribute name='p' use='required'/><xs:attribute name='q' use='required'/>" +
            "<xs:attribute name='r' type='xs:int'/>" +
            "</xs:complexType></xs:element></xs:schema>";
        XsdSchema schema = CompileImpl(schemaText, XsdVersion.V10);
        XsdValidationResult result = schema.ValidateText("<e/>");
        Assert.IsFalse(result.Valid);
        // p and q are missing: both, in schema order
        Assert.AreEqual(2, result.Errors.Count);
        Assert.AreEqual("required attribute p is missing", result.Errors[0].Message);
        Assert.AreEqual("required attribute q is missing", result.Errors[1].Message);
        // an invalid value ends the attribute check of that element (as in go-xslt)
        Assert.AreEqual(1, schema.ValidateText("<e r='x'/>").Errors.Count);
    }

    [TestMethod]

    public void TestFirstErrorIdentity()
    {
        string schemaText = "<xs:schema " +
            Xs +
            ">" +
            "<xs:element name='s'><xs:complexType><xs:sequence>" +
            "<xs:element name='a' type='xs:int' maxOccurs='3'/><xs:element name='b'/>" +
            "</xs:sequence><xs:attribute name='k' use='required'/></xs:complexType></xs:element>" +
            "</xs:schema>";
        XsdSchema schema = CompileImpl(schemaText, XsdVersion.V10);
        string[] instances = { "<s k='1'><a>1</a><b/></s>",
            "<s><a>1</a><b/></s>",
            "<s k='1'><a>x</a><b/></s>",
            "<s k='1'><a>1</a></s>",
            "<s k='1'><b/><a>1</a></s>",
            "<s k='1'><a>1</a><a>1</a><a>1</a><a>1</a><b/></s>",
            "<s k='1'><a>1</a><b/><z/></s>",
            "<z/>",
            "<s k='1'>" };
        foreach (var inst in instances)
        {
            XsdValidationResult first = schema.ValidateTextFirstError(inst);
            XsdValidationResult all = schema.ValidateText(inst);
            Assert.IsTrue(first.Valid == all.Valid, inst);
            if (!first.Valid)
            {
                Assert.AreEqual(1, first.Errors.Count, inst);
                bool found = false;
                foreach (var error in all.Errors)
                    if (error.Code.Equals(first.Errors[0].Code))
                        found = true;
                Assert.IsTrue(found, inst + ": " + JavaExtensions.JavaString(first.Errors) + " not in " + JavaExtensions.JavaString(all.Errors));
            }
        }
    }

    [TestMethod]

    public void TestUnexplainableModelsKeepTheGenericMessage()
    {
        // xs:all and huge occurrence bounds are not explained
        string schemaText = "<xs:schema " +
            Xs +
            ">" +
            "<xs:element name='all'><xs:complexType><xs:all>" +
            "<xs:element name='a'/><xs:element name='b'/></xs:all></xs:complexType></xs:element>" +
            "<xs:element name='big'><xs:complexType><xs:sequence>" +
            "<xs:element name='a' minOccurs='1000' maxOccurs='1000'/></xs:sequence></xs:complexType></xs:element>" +
            "</xs:schema>";
        XsdSchema schema = CompileImpl(schemaText, XsdVersion.V10);
        foreach (var inst in new string[] { "<all><a/></all>", "<big><a/></big>" })
        {
            XsdValidationResult result = schema.ValidateText(inst);
            Assert.IsFalse(result.Valid, inst);
            Assert.AreEqual(1, result.Errors.Count);
            Assert.AreEqual("cvc-complex-type.2.4", result.Errors[0].Code);
            Assert.AreEqual("", result.Errors[0].Kind);
            Assert.IsTrue(result.Errors[0].Message.Contains("does not match"), result.Errors[0].Message);
        }
    }

    [TestMethod]

    public void TestLargeContentIsExplainedWithoutBlowingUp()
    {
        string schemaText = "<xs:schema " +
            Xs +
            ">" +
            "<xs:element name='s'><xs:complexType><xs:sequence>" +
            "<xs:element name='a' maxOccurs='unbounded'/><xs:element name='b'/>" +
            "</xs:sequence></xs:complexType></xs:element></xs:schema>";
        XsdSchema schema = CompileImpl(schemaText, XsdVersion.V10);
        StringBuilder sb = new StringBuilder("<s>");
        for (int i = 0; i < 20000; i++)
            sb.Append("<a/>");
        sb.Append("</s>");
        XsdValidationResult result = schema.ValidateText(sb.ToString());
        Assert.IsFalse(result.Valid);
        Assert.AreEqual(1, result.Errors.Count);
        // more children than are explained: the generic message
        Assert.AreEqual("", result.Errors[0].Kind);
        XsdValidationResult small = schema.ValidateText("<s>" + "<a/>".Repeat(500) + "</s>");
        Assert.AreEqual("missing", small.Errors[0].Kind);
    }

    [TestMethod]

    public void TestNotWellFormedAndMissingRoot()
    {
        XsdSchema schema = CompileImpl("<xs:schema " + Xs + "><xs:element name='e'/></xs:schema>", XsdVersion.V10);
        XsdValidationResult result = schema.ValidateText("<e>");
        Assert.IsFalse(result.Valid);
        Assert.IsTrue(result.Errors[0].Message.StartsWith("instance not well-formed", StringComparison.Ordinal));
        try
        {
            schema.ValidateText("<e/>", null!);
            Assert.Fail();
        }
        catch (Exception ex) when (ex is ArgumentNullException || ex is ArgumentException)
        {
            // expected
        }
    }
}
