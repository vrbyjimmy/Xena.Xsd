// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The effective constraining facets of a simple type (go-xslt
/// <code>Facets</code>): each one as declared by the nearest restriction step
/// that sets it. <code>null</code> means the facet is not set. Bounds are
/// lexical strings in the type's own lexical space.
/// </summary>
public sealed record XsdFacetsView(int? Length, int? MinLength, int? MaxLength, string? MinInclusive, string? MaxInclusive, string? MinExclusive, string? MaxExclusive, int? TotalDigits, int? FractionDigits, string WhiteSpace, List<List<string>> Patterns, string ExplicitTimezone)
{
    /// <summary>Equal by the values of the components, lists by their items.</summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(XsdFacetsView? other) =>
        other is not null &&
            ContentEquality.Equal(this.Length, other.Length) &&
            ContentEquality.Equal(this.MinLength, other.MinLength) &&
            ContentEquality.Equal(this.MaxLength, other.MaxLength) &&
            ContentEquality.Equal(this.MinInclusive, other.MinInclusive) &&
            ContentEquality.Equal(this.MaxInclusive, other.MaxInclusive) &&
            ContentEquality.Equal(this.MinExclusive, other.MinExclusive) &&
            ContentEquality.Equal(this.MaxExclusive, other.MaxExclusive) &&
            ContentEquality.Equal(this.TotalDigits, other.TotalDigits) &&
            ContentEquality.Equal(this.FractionDigits, other.FractionDigits) &&
            ContentEquality.Equal(this.WhiteSpace, other.WhiteSpace) &&
            ContentEquality.Equal(this.Patterns, other.Patterns) &&
            ContentEquality.Equal(this.ExplicitTimezone, other.ExplicitTimezone);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ContentEquality.Hash(this.Length));
        hash.Add(ContentEquality.Hash(this.MinLength));
        hash.Add(ContentEquality.Hash(this.MaxLength));
        hash.Add(ContentEquality.Hash(this.MinInclusive));
        hash.Add(ContentEquality.Hash(this.MaxInclusive));
        hash.Add(ContentEquality.Hash(this.MinExclusive));
        hash.Add(ContentEquality.Hash(this.MaxExclusive));
        hash.Add(ContentEquality.Hash(this.TotalDigits));
        hash.Add(ContentEquality.Hash(this.FractionDigits));
        hash.Add(ContentEquality.Hash(this.WhiteSpace));
        hash.Add(ContentEquality.Hash(this.Patterns));
        hash.Add(ContentEquality.Hash(this.ExplicitTimezone));
        return hash.ToHashCode();
    }
}
