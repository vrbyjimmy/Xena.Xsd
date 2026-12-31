// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// A schema document handed to the compiler: the content plus the directory its
/// relative references resolve against.
/// </summary>
public sealed class XsdSchemaSource
{
    private readonly string? text;
    private readonly byte[]? bytes;
    private readonly string? path;
    private readonly string? baseDir;

    private XsdSchemaSource(string? text, byte[]? bytes, string? path, string? baseDir)
    {
        this.text = text;
        this.bytes = bytes;
        this.path = path;
        this.baseDir = baseDir;
    }

    /// <summary>Create a source from a schema document text.</summary>
    public static XsdSchemaSource OfText(string xml, string? baseDir)
    {
        ValueEnforcer.NotNull(xml, "Xml");
        return new XsdSchemaSource(xml, null, null, baseDir);
    }

    /// <summary>Create a source from a schema document file.</summary>
    public static XsdSchemaSource OfFile(string path)
    {
        ValueEnforcer.NotNull(path, "Path");
        var abs = System.IO.Path.GetFullPath(path);
        return new XsdSchemaSource(null, File.ReadAllBytes(abs), abs, System.IO.Path.GetDirectoryName(abs));
    }


    internal static XsdSchemaSource OfBytes(byte[] bytes, string? path, string? baseDir)
    {
        return new XsdSchemaSource(null, bytes, path, baseDir);
    }

    /// <summary>Get the document file.</summary>
    public string? Path => this.path;

    /// <summary>Get the base directory.</summary>
    public string? BaseDir => this.baseDir;


    internal string ContentKey => this.text != null ? text : System.Text.Encoding.Latin1.GetString(this.bytes!);


    /// <summary>Parse the document, with the line and column of each node recorded.</summary>
    internal IXdmNode Parse()
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var uri = this.path != null ? new Uri(this.path).AbsoluteUri : null;
        if (this.text != null)
            return XdmParser.Parse(this.text, true, uri);
        using var stream = new MemoryStream(this.bytes!, false);
        return XdmParser.Parse(stream, true, uri);
    }

    public override string ToString()
    {
        return this.path ?? "XsdSchemaSource[text]";
    }
}
