// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The governing type definition an element or attribute of an instance was
/// assessed against, with <code>xsi:type</code>, conditional type assignment,
/// substitution groups and wildcards already resolved.
/// 
/// The node is identified independently of any tree implementation, so that a
/// caller can find it in its own parse of the same instance: by the 0-based
/// positions among the <em>element</em> children from the document node down
/// (the document element is always <code>[0]</code>), plus the expanded name
/// for an attribute. Element-only positions do not depend on how a parser
/// splits or merges text, comments and processing instructions.
/// </summary>
public sealed record XsdNodeType(List<int> ElementPath, XsdName? Attribute, IXsdTypeDefinitionView Type, XsdElementView? Declaration)
{
    /// <summary>Equal by the values of the components, lists by their items.</summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(XsdNodeType? other) =>
        other is not null &&
            ContentEquality.Equal(this.ElementPath, other.ElementPath) &&
            ContentEquality.Equal(this.Attribute, other.Attribute) &&
            ContentEquality.Equal(this.Type, other.Type) &&
            ContentEquality.Equal(this.Declaration, other.Declaration);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ContentEquality.Hash(this.ElementPath));
        hash.Add(ContentEquality.Hash(this.Attribute));
        hash.Add(ContentEquality.Hash(this.Type));
        hash.Add(ContentEquality.Hash(this.Declaration));
        return hash.ToHashCode();
    }

    /// <summary>Check whether the node is an attribute.</summary>
    public bool IsAttribute => Attribute != null;
}
