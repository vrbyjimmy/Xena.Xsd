// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Xdm.Schema;

namespace Xena.Xsd;

/// <summary>
/// The native schema processor as IXdmSchemaProvider: schema documents
/// are compiled by XsdSchema as XSD 1.1 (like go-xslt's XSLT host; XSLT
/// 3.0 leaves the version to the processor) and handed out as
/// a schema set that validates com.helger.phoxtrot.xdm.IXdmNode trees in
/// place (go-xslt <code>bridge.go</code>). Schema documents and the files they
/// reference are read from the local file system only.
/// 
/// Loaded by name by <code>XdmSchemaSupport</code> if this module is on the
/// class path.
/// </summary>
public sealed class XsdSchemaProvider : IXdmSchemaProvider
{
    /// <summary>
    /// A URI scheme followed by a colon (RFC 3986). At least two characters, so
    /// that a Windows drive letter is not taken as a scheme.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex UriScheme = new("^[A-Za-z][A-Za-z0-9+.\\-]+:", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Create the provider. It holds no state: every .compile(List)
    /// call is independent. Public for loading by name.
    /// </summary>
    public XsdSchemaProvider()
    {}

    /// <summary>Create a schema set over a compiled schema, with lenient entities.</summary>
    public static IXdmSchemaSet CreateSchemaSet(XsdSchema schema)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return CreateSchemaSet(schema, true);
    }

    /// <summary>Create a schema set over a compiled schema.</summary>
    public static IXdmSchemaSet CreateSchemaSet(XsdSchema schema, bool lenientEntities)
    {
        return new XsdBridge(schema, lenientEntities);
    }

    /// <summary>
    /// Turn a system ID into a local path. A system ID without a URI scheme is
    /// read as a file system path (a space or a Windows drive letter is fine),
    /// made absolute against the working directory; a <code>file:</code> URI is
    /// converted.
    /// </summary>
    private static string? ToPath(string systemID)
    {
        try
        {
            if (!UriScheme.IsMatch(systemID))
                return Path.GetFullPath(systemID);
            var uri = new Uri(systemID);
            if (!"file".Equals(uri.Scheme, StringComparison.OrdinalIgnoreCase))
                return null;
            return Path.GetFullPath(uri.LocalPath);
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException or NotSupportedException or PathTooLongException)
        {
            throw new XdmSchemaException("Invalid schema location '" + systemID + "'", ex);
        }
    }

    /// <summary>
    /// Turn a schema source of the SPI into a compiler source. Inline text is
    /// taken as is, with the base directory for its references taken from the
    /// system ID: the directory itself if the system ID ends with
    /// <code>/</code>, else its parent; none without a system ID. Otherwise the
    /// document is read from the local file the system ID names.
    /// </summary>
    private static XsdSchemaSource ToSource(XdmSchemaSource source)
    {
        string? path = source.SystemId == null ? null : ToPath(source.SystemId);
        if (source.Text != null)
        {
            // The base of an inline schema may be a directory (xml:base="dir/"): its
            // references resolve inside it, not beside it
            string? baseDir = path == null ? null : source.SystemId!.EndsWith('/') ? path : Path.GetDirectoryName(path);
            return XsdSchemaSource.OfText(source.Text, baseDir);
        }
        if (path == null)
            throw new XdmSchemaException("Cannot read the schema document " + source.SystemId, new IOException("Only local files are read"));
        if (!File.Exists(path))
            throw new XdmSchemaException("Cannot read the schema document " + source.SystemId, new IOException("No such file"));
        try
        {
            return XsdSchemaSource.OfFile(path);
        }
        catch (IOException ex)
        {
            throw new XdmSchemaException("Cannot read the schema document " + source.SystemId, ex);
        }
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// The documents are compiled together as one XSD 1.1 schema, with
    /// referenced documents (include, import, redefine, override) read from any
    /// local file and never from the network. The result is a lenient schema set
    /// as by .createSchemaSet(XsdSchema). An invalid schema and a schema
    /// the processor does not support are both reported as
    /// XdmSchemaException.
    /// </summary>
    public IXdmSchemaSet Compile(IReadOnlyList<XdmSchemaSource> sources)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return Compile(sources, true);
    }

    /// <summary>
    /// {@inheritDoc}
    /// 
    /// As .compile(List), with referenced documents read through
    /// XsdFileAccess.LOCAL_FILES or XsdFileAccess.NONE.
    /// </summary>
    public IXdmSchemaSet Compile(IReadOnlyList<XdmSchemaSource> sources, bool readReferencedFiles)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<XsdSchemaSource> documents = new();
        foreach (var source in sources)
            documents.Add(ToSource(source));
        try
        {
            return CreateSchemaSet(XsdSchema.Compile(documents, XsdVersion.V11, new XsdCompileOptions().SetFileAccess(readReferencedFiles ? XsdFileAccess.LocalFiles
                : XsdFileAccess.None)));
        }
        catch (XsdInvalidException ex)
        {
            throw new XdmSchemaException("Invalid schema: " + ex.Message, ex);
        }
        catch (XsdUnsupportedException ex)
        {
            throw new XdmSchemaException("Unsupported schema: " + ex.Message, ex);
        }
    }
}
