// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// A compiled attribute group definition (its flattened uses and wildcard) -
/// go-xslt <code>attrGroupDef</code>.
/// </summary>
sealed class XsdAttributeGroup
{
    internal List<XsdAttributeUse> uses = new();
    internal XsdWildcard? wildcard;

    internal XsdAttributeGroup()
    {}

    internal XsdAttributeGroup(List<XsdAttributeUse> uses, XsdWildcard? wildcard)
    {
        this.uses = uses;
        this.wildcard = wildcard!;
    }

    /// <summary>Copy every field of another group into this one.</summary>
    internal void AssignFrom(XsdAttributeGroup other)
    {
        this.uses = other.uses;
        this.wildcard = other.wildcard;
    }


    internal XsdAttributeGroup ShallowCopy => new XsdAttributeGroup(this.uses, this.wildcard);
}
