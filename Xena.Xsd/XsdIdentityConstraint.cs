// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;

namespace Xena.Xsd;

/// <summary>
/// A compiled <code>xs:key</code>, <code>xs:keyref</code> or
/// <code>xs:unique</code> - go-xslt <code>identityConstraint</code>. The selector
/// and field expressions are compiled with the in-scope namespaces of their
/// schema elements (names are resolved at compile time).
/// </summary>
sealed class XsdIdentityConstraint
{
    /// <summary><code>key</code>, <code>keyref</code> or <code>unique</code>.</summary>
    internal string kind;
    internal XsdName name = XsdName.None;
    /// <summary>The referenced key or unique of a keyref.</summary>
    internal XsdName refer = XsdName.None;
    /// <summary>The restricted XPath of the selector, relative to the scope element.</summary>
    internal CompiledXPath? selector;
    /// <summary>
    /// The selector evaluated directly on the tree, or <code>null</code> if only
    /// the compiled XPath can evaluate it.
    /// </summary>
    internal XsdIdentityPath? selectorPath;
    /// <summary>The selector's source text.</summary>
    internal string selectorSrc = "";
    /// <summary>One compiled expression per xs:field.</summary>
    internal List<CompiledXPath> fields = new();
    /// <summary>
    /// Per xs:field the path evaluated directly on the tree, an entry
    /// <code>null</code> if only the compiled XPath can evaluate it.
    /// </summary>
    internal List<XsdIdentityPath> fieldPaths = new();
    /// <summary>The fields' trimmed XPath (for defaults of absent attributes).</summary>
    internal List<string> fieldRaw = new();
    /// <summary>Each field's source XPath, for value-constraint lookup.</summary>
    internal List<string> fieldSrc = new();
    /// <summary>The in-scope namespaces of the constraint element.</summary>
    internal OrderedDictionary<string, string> ns = new();
    /// <summary>The resolved xpathDefaultNamespace of the selector (1.1).</summary>
    internal string selNS = "";
    /// <summary>The resolved xpathDefaultNamespace per field (1.1).</summary>
    internal List<string> fieldNS = new();
    /// <summary>The referenced definition of an XSD 1.1 <code>@ref</code> use.</summary>
    internal XsdName refName = XsdName.None;
    /// <summary>An XSD 1.1 <code>@ref</code> use not yet resolved; it is not a re-declaration.</summary>
    internal bool refPending;

    internal XsdIdentityConstraint(string kind)
    {
        this.kind = kind;
    }

    /// <summary>Copy every field of another constraint into this one (Go <code>*ic = *ref</code>).</summary>
    internal void AssignFrom(XsdIdentityConstraint other)
    {
        this.kind = other.kind;
        this.name = other.name;
        this.refer = other.refer;
        this.selector = other.selector;
        this.selectorPath = other.selectorPath;
        this.selectorSrc = other.selectorSrc;
        this.fields = other.fields;
        this.fieldPaths = other.fieldPaths;
        this.fieldRaw = other.fieldRaw;
        this.fieldSrc = other.fieldSrc;
        this.ns = other.ns;
        this.selNS = other.selNS;
        this.fieldNS = other.fieldNS;
        this.refName = other.refName;
        this.refPending = other.refPending;
    }

    public override string ToString()
    {
        return "XsdIdentityConstraint[" + this.kind + " " + this.name + "]";
    }
}
