// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Xml;
using System.Xml.Linq;

namespace Xena.Xsd.Tests.Conformance;

/// <summary>Reads the catalog of the suite: <c>suite.xml</c> and its test set files (phoxtrot XsdCatalogReader).</summary>
internal static class XsdCatalogReader
{
    private static XElement Parse(string file)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var reader = XmlReader.Create(file, settings);
        return XDocument.Load(reader).Root!;
    }

    private static IEnumerable<XElement> Children(XElement parent, string localName) =>
        parent.Elements().Where(e => e.Name.LocalName == localName);

    // "" when absent
    private static string Attr(XElement element, string name) => (string?)element.Attribute(name) ?? "";

    private static string AttrByLocalName(XElement element, string localName) =>
        element.Attributes().FirstOrDefault(a => a.Name.LocalName == localName)?.Value ?? "";

    private static List<XsdExpected> ReadExpected(XElement test) =>
        [.. Children(test, "expected").Select(e => new XsdExpected(Attr(e, "validity"), Attr(e, "version")))];

    private static List<string> ReadCurrentStatuses(XElement test) => [.. Children(test, "current").Select(e => Attr(e, "status"))];

    private static XsdSchemaTest ReadSchemaTest(XElement test) =>
        new(Attr(test, "name"), Attr(test, "version"), [.. Children(test, "schemaDocument").Select(d => AttrByLocalName(d, "href"))],
            ReadExpected(test), ReadCurrentStatuses(test));

    private static XsdInstanceTest ReadInstanceTest(XElement test) =>
        new(Attr(test, "name"), Attr(test, "version"),
            Children(test, "instanceDocument").FirstOrDefault() is { } doc ? AttrByLocalName(doc, "href") : "",
            ReadExpected(test), ReadCurrentStatuses(test));

    private static XsdTestGroup ReadGroup(XElement group) =>
        // Like the Go struct field, the last schemaTest wins (the suite has at most one)
        new(Attr(group, "name"), Attr(group, "version"), Children(group, "schemaTest").Select(ReadSchemaTest).LastOrDefault(),
            [.. Children(group, "instanceTest").Select(ReadInstanceTest)]);

    /// <summary>Reads the references of the test sets of <c>suite.xml</c>.</summary>
    /// <param name="suiteFile">The suite file.</param>
    /// <returns>The references, relative to the folder of the suite.</returns>
    public static List<string> ReadSuite(string suiteFile) => [.. Children(Parse(suiteFile), "testSetRef").Select(r => AttrByLocalName(r, "href"))];

    /// <summary>Reads a test set file.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The test set.</returns>
    public static XsdTestSet ReadTestSet(string file)
    {
        var path = Path.GetFullPath(file);
        var root = Parse(path);
        return new XsdTestSet(Attr(root, "name"), Attr(root, "version"), Path.GetDirectoryName(path)!, [.. Children(root, "testGroup").Select(ReadGroup)]);
    }
}
