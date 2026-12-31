// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The effective (post-derivation) attribute uses and attribute wildcard of a
/// complex type, see XsdSchema.effectiveAttrs(XsdComplexType).
/// </summary>
internal sealed record XsdEffectiveAttributes(List<XsdAttributeUse> Uses, XsdWildcard? Wildcard)
{
    /// <summary>Equal by the values of the components, lists by their items.</summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(XsdEffectiveAttributes? other) =>
        other is not null &&
            ContentEquality.Equal(this.Uses, other.Uses) &&
            ContentEquality.Equal(this.Wildcard, other.Wildcard);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ContentEquality.Hash(this.Uses));
        hash.Add(ContentEquality.Hash(this.Wildcard));
        return hash.ToHashCode();
    }
}
