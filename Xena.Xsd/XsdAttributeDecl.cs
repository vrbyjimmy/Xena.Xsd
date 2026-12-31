// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>A compiled attribute declaration - go-xslt <code>AttributeDecl</code>.</summary>
sealed class XsdAttributeDecl
{
    internal XsdName name;
    internal List<XsdDocumentation> docs = new();
    internal List<XsdMessage> msgs = new();
    internal XsdSimpleType type = null!;
    /// <summary>The XSD 1.1 {inheritable} property.</summary>
    internal bool inheritable;
    /// <summary>The declaration's own value constraint, which a reference may repeat but never contradict.</summary>
    internal string @default = "";
    internal string @fixed = "";
    internal bool hasDefault;
    internal bool hasFixed;
    /// <summary>
    /// The namespaces in scope at the declaration, for a value constraint of an
    /// xs:QName or xs:NOTATION? type, whose value is an expanded name;
    /// <code>null</code> without a value constraint.
    /// </summary>
    internal IXdmNode? valueConstraintScope;

    internal XsdAttributeDecl(XsdName name)
    {
        this.name = name;
    }

    internal XsdAttributeDecl(XsdName name, XsdSimpleType type)
    {
        this.name = name;
        this.type = type;
    }

    public override string ToString()
    {
        return "XsdAttributeDecl[" + this.name + "]";
    }
}
