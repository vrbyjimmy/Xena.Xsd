// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// An attribute use of a complex type or attribute group - go-xslt
/// <code>attrUse</code>.
/// </summary>
sealed class XsdAttributeUse
{
    /// <summary>The annotation of the xs:attribute itself (with documentation only).</summary>
    internal List<XsdDocumentation> docs = new();
    internal List<XsdMessage> msgs = new();
    internal XsdAttributeDecl? decl;
    internal bool required;
    internal bool prohibited;
    internal string @default = "";
    internal string @fixed = "";
    internal bool hasDefault;
    internal bool hasFixed;
    /// <summary>
    /// The namespaces in scope where the value constraint is written (see
    /// XsdAttributeDecl.m_aValueConstraintScope); <code>null</code>
    /// without a value constraint.
    /// </summary>
    internal IXdmNode? valueConstraintScope;
    /// <summary>The use-level {inheritable}, which overrides the referenced declaration's.</summary>
    internal bool inheritable;

    public override string ToString()
    {
        return "XsdAttributeUse[" + (this.decl == null ? "?" : this.decl.name.ToString()) + "]";
    }
}
