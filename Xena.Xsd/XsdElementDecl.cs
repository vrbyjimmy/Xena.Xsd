// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// A compiled element declaration, global or local - go-xslt
/// <code>ElementDecl</code>.
/// </summary>
sealed class XsdElementDecl : IXsdTerm
{
    internal XsdName name;
    internal List<XsdDocumentation> docs = new();
    /// <summary>The msg:message entries of the declaration's appinfo.</summary>
    internal List<XsdMessage> msgs = new();
    internal IXsdType? type;
    internal bool nillable;
    internal bool @abstract;
    /// <summary>Substitution-group affiliations (global elements; a 1.1 list may name several heads).</summary>
    internal List<XsdName> substGroups = new();
    /// <summary>
    /// A declaration with neither <code>@type</code> nor an inline type: its
    /// anyType default may be replaced by a substitution-group head's type.
    /// </summary>
    internal bool typeDefaulted;
    internal string @default = "";
    internal string @fixed = "";
    internal bool hasDefault;
    internal bool hasFixed;
    /// <summary>
    /// An element of its own with the namespaces in scope where the default or
    /// fixed value is written declared on it, to read a QName in the value
    /// without keeping the schema document; <code>null</code> without a value
    /// constraint.
    /// </summary>
    internal IXdmNode? valueConstraintScope;
    /// <summary>Derivation methods blocked for xsi:type substitution.</summary>
    internal HashSet<string> blocked = new();
    /// <summary>Derivation methods this element forbids for substitution-group members.</summary>
    internal HashSet<string> final = new();
    internal List<XsdIdentityConstraint> constraints = new();
    /// <summary>XSD 1.1 conditional type assignment.</summary>
    internal List<XsdTypeAlternative> alternatives = new();

    internal XsdElementDecl(XsdName name)
    {
        this.name = name;
    }

    public override string ToString()
    {
        return "XsdElementDecl[" + this.name + "]";
    }
}
