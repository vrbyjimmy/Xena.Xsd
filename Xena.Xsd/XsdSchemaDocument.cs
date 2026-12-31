// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// One schema document of a compile (the entry document plus every document
/// reached through include/import/redefine/override), with its own namespace
/// context - go-xslt <code>schemaDoc</code>.
/// </summary>
sealed class XsdSchemaDocument
{
    /// <summary>The xs:schema element.</summary>
    internal readonly IXdmNode element;
    /// <summary>The directory relative references resolve against, may be <code>null</code>.</summary>
    internal readonly string? baseDir;
    internal string tns = "";
    internal bool elemQualified;
    internal bool attrQualified;
    internal string finalDefault = "";
    internal string blockDefault = "";
    /// <summary>
    /// The namespaces this document declares an xs:import for (empty string for
    /// an import without namespace).
    /// </summary>
    internal readonly HashSet<string> imports = new();
    /// <summary>xs:schema/@defaultAttributes (XSD 1.1).</summary>
    internal XsdName defaultAttrs = XsdName.None;
    internal bool hasDefaultAttrs;
    /// <summary>This document's xs:defaultOpenContent element (XSD 1.1).</summary>
    internal IXdmNode? defaultOpenNode;

    internal XsdSchemaDocument(IXdmNode element, string? baseDir)
    {
        this.element = element;
        this.baseDir = baseDir;
    }

    public override string ToString()
    {
        return "XsdSchemaDocument[" + this.tns + "]";
    }
}
