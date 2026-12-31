// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Schemas of several documents, each written as its file names and bodies
/// ("@" before the name: a document without a target namespace, "u:" a
/// document with the target namespace u, otherwise t), the first one being the
/// schema. Ported from go-xslt (Tim Riep, Apache License 2.0)
/// <code>internal/xsd/multidoc_test.go</code> (<code>TestSchemaDocumentSets</code>)
/// of v0.5.2.
/// </summary>
[TestClass]
public sealed class XsdSchemaDocumentSetsTest
{
    private static readonly int VerBoth = XsdTestSupport.VerBoth;

    private const string Include = "<xs:include schemaLocation=\"b.xsd\"/>";
    private const string Restrict = "<xs:simpleType name=\"s\"><xs:restriction base=\"s\"><xs:maxLength value=\"3\"/></xs:restriction></xs:simpleType>";
    private static readonly string RedefS = "<xs:redefine schemaLocation=\"b.xsd\">" + Restrict + "</xs:redefine>";
    private const string S = "<xs:simpleType name=\"s\"><xs:restriction base=\"xs:string\"/></xs:simpleType>";
    private static readonly string Keys = "<xs:element name=\"r\"><xs:complexType><xs:sequence><xs:element name=\"a\" maxOccurs=\"9\"><xs:complexType><xs:attribute name=\"k\"/><xs:attribute name=\"f\"/></xs:complexType></xs:element></xs:sequence></xs:complexType>" +
        "<xs:key name=\"k\"><xs:selector xpath=\"a\"/><xs:field xpath=\"@k\"/></xs:key><xs:keyref name=\"f\" refer=\"k\"><xs:selector xpath=\"a\"/><xs:field xpath=\"@f\"/></xs:keyref></xs:element>";
    private const string Simple = "<xs:complexType name=\"c1\"><xs:simpleContent><xs:extension base=\"xs:string\"/></xs:simpleContent></xs:complexType>";
    private const string Extended = "<xs:complexType name=\"c2\"><xs:complexContent><xs:extension base=\"c1\"><xs:sequence><xs:element name=\"a\"/></xs:sequence></xs:extension></xs:complexContent></xs:complexType>";
    private const string Groups = "<xs:attributeGroup name=\"ga\"><xs:attribute name=\"p\"/></xs:attributeGroup><xs:attributeGroup name=\"gb\"><xs:attribute name=\"q\"/><xs:attributeGroup ref=\"ga\"/></xs:attributeGroup><xs:element name=\"r\"><xs:complexType><xs:attributeGroup ref=\"gb\"/></xs:complexType></xs:element>";

    /// <summary>A case.</summary>
    private sealed record SetCase(string Name, int Ver, string[] Files, bool Valid, params DocCheck[] Docs)
    {}

    private static string[] FilesImpl(params string[] files)
    {
        return files;
    }

    private static readonly SetCase[] Cases = {
        // Chameleon pre-processing (Structures 1.1 §F.1) is for every reference.
        new SetCase("chameleon-keyref", VerBoth, FilesImpl("a.xsd", Include, "@b.xsd", Keys), true, new DocCheck("<t:r xmlns:t=\"t\"><a k=\"1\"/><a k=\"2\" f=\"1\"/></t:r>", true), new DocCheck("<t:r xmlns:t=\"t\"><a k=\"1\"/><a k=\"2\" f=\"3\"/></t:r>", false)),
            new SetCase("chameleon-substitution-group", VerBoth, FilesImpl("a.xsd", Include, "@b.xsd", "<xs:element name=\"h\"/><xs:element name=\"m\" substitutionGroup=\"h\"/><xs:element name=\"r\"><xs:complexType><xs:sequence><xs:element ref=\"h\"/></xs:sequence></xs:complexType></xs:element>"), true, new DocCheck("<t:r xmlns:t=\"t\"><t:m/></t:r>", true), new DocCheck("<t:r xmlns:t=\"t\"><m/></t:r>", false)),
            new SetCase("chameleon-in-two-namespaces", VerBoth, FilesImpl("a.xsd", "<xs:import namespace=\"u\" schemaLocation=\"u.xsd\"/>" +
            Include +
            "<xs:element name=\"r\"><xs:complexType><xs:sequence><xs:element ref=\"e\"/><xs:element ref=\"u:e\"/></xs:sequence></xs:complexType></xs:element>", "@b.xsd", "<xs:element name=\"e\" type=\"s\"/><xs:simpleType name=\"s\"><xs:restriction base=\"xs:int\"/></xs:simpleType>", "u:u.xsd", Include), true, new DocCheck("<r xmlns=\"t\"><e>1</e><e xmlns=\"u\">2</e></r>", true), new DocCheck("<r xmlns=\"t\"><e>1</e><e xmlns=\"u\">x</e></r>", false)),

        // Every reference to a redefined type is to the redefined one (§4.2.4),
        // the literals checked against it included.
        new SetCase("redefined-default", VerBoth, FilesImpl("a.xsd", RedefS, "b.xsd", S + "<xs:element name=\"e\" type=\"s\" default=\"abcd\"/>"), false),
            new SetCase("redefined-default-ok", VerBoth, FilesImpl("a.xsd", RedefS, "b.xsd", S + "<xs:element name=\"e\" type=\"s\" default=\"abc\"/>"), true),
            new SetCase("redefined-enumeration", VerBoth, FilesImpl("a.xsd", RedefS, "b.xsd", S + "<xs:simpleType name=\"d\"><xs:restriction base=\"s\"><xs:enumeration value=\"abcd\"/></xs:restriction></xs:simpleType>"), false),
            new SetCase("redefined-attribute-group", VerBoth, FilesImpl("a.xsd", "<xs:redefine schemaLocation=\"b.xsd\"><xs:attributeGroup name=\"ga\"><xs:attributeGroup ref=\"ga\"/><xs:attribute name=\"w\"/></xs:attributeGroup></xs:redefine>", "b.xsd", Groups), true, new DocCheck("<r xmlns=\"t\" p=\"1\" q=\"1\" w=\"1\"/>", true), new DocCheck("<r xmlns=\"t\" p=\"1\" q=\"1\" x=\"1\"/>", false)),
        // The type that is redefined has to be correct as well.
        new SetCase("redefined-type-incorrect", VerBoth, FilesImpl("a.xsd", "<xs:redefine schemaLocation=\"b.xsd\"><xs:complexType name=\"c2\"><xs:complexContent><xs:extension base=\"c2\"><xs:attribute name=\"w\"/></xs:extension></xs:complexContent></xs:complexType></xs:redefine>" +
            Simple, "b.xsd", Extended), false),
        // The base of an anonymous type stands in a later document.
        new SetCase("inline-base-later", VerBoth, FilesImpl("a.xsd", Include +
            "<xs:simpleType name=\"d\"><xs:union><xs:simpleType><xs:restriction base=\"z\"><xs:enumeration value=\"GG\"/></xs:restriction></xs:simpleType></xs:union></xs:simpleType>", "b.xsd", "<xs:simpleType name=\"z\"><xs:union memberTypes=\"xs:int xs:hexBinary\"/></xs:simpleType>"), false) };

    public readonly TemporaryFolder tmp = new TemporaryFolder();

    [TestMethod]

    public void TestSchemaDocumentSets()
    {
        List<string> wrong = new();
        foreach (SetCase @case in Cases)
        {
            string dir = this.tmp.NewFolder(@case.Name);
            string? main = null;
            for (int i = 0; i < @case.Files.Length; i += 2)
            {
                string name = @case.Files[i];
                string @namespace = "t";
                if (name.StartsWith("@", StringComparison.Ordinal))
                {
                    name = name[1..];
                    @namespace = "";
                }
                else
                {
                    int colon = name.IndexOf(':');
                    if (colon >= 0)
                    {
                        @namespace = name[0..colon];
                        name = name[(colon + 1)..];
                    }
                }
                string head = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:u=\"u\">";
                if (@namespace.Length != 0)
                    head = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:u=\"u\" xmlns=\"" +
                        @namespace +
                                    "\" targetNamespace=\"" +
                                        @namespace +
                                    "\">";
                string text = head + @case.Files[i + 1] + "</xs:schema>";
                if (i == 0)
                    main = text;
                File.WriteAllText(dir.Resolve(name), text);
            }
            foreach (var version in XsdTestSupport.VersionsOf(@case.Ver))
            {
                string label = @case.Name + "/" + version.ID;
                Compiled compiled = XsdTestSupport.Compile(main!, dir, version);
                if (compiled.Verdict == Verdict.Unsupported || (compiled.Verdict == Verdict.Valid) != @case.Valid)
                {
                    wrong.Add(label + ": schema " + compiled.Verdict + ", want valid=" + @case.Valid + " (" + compiled.Message + ")");
                    continue;
                }
                if (compiled.Schema != null)
                    foreach (var doc in @case.Docs)
                    {
                        Verdict docType = XsdTestSupport.Validate(compiled.Schema, doc.Instance);
                        if (docType == Verdict.Unsupported || (docType == Verdict.Valid) != doc.Valid)
                            wrong.Add(label + ": " + doc.Instance + " " + docType + ", want valid=" + doc.Valid);
                    }
            }
        }
        Assert.IsTrue(wrong.Count == 0, string.Join("\n", wrong));
    }
}
