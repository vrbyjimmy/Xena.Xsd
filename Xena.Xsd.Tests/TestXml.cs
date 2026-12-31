// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests;

/// <summary>Reads the XML documents of the tests (the XdmParser of phoxtrot).</summary>
internal static class TestXml
{
    /// <summary>Reads a document from its text.</summary>
    public static IXdmNode Parse(bool recordLocations, string text) => XdmParser.Parse(text, recordLocations);

    /// <summary>Reads a document from a file, its URI the document URI.</summary>
    public static IXdmNode ParseFile(bool recordLocations, string path)
    {
        var absolute = System.IO.Path.GetFullPath(path);
        using var stream = File.OpenRead(absolute);
        return XdmParser.Parse(stream, recordLocations, new Uri(absolute).AbsoluteUri);
    }
}
