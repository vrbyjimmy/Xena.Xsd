// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>A term with occurrence bounds (go-xslt <code>ParticleView</code>).</summary>
public sealed record XsdParticleView(List<XsdDocumentation> Documentation, int MinOccurs, int MaxOccurs, IXsdTermView Term)
{
    /// <summary>Equal by the values of the components, lists by their items.</summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(XsdParticleView? other) =>
        other is not null &&
            ContentEquality.Equal(this.Documentation, other.Documentation) &&
            ContentEquality.Equal(this.MinOccurs, other.MinOccurs) &&
            ContentEquality.Equal(this.MaxOccurs, other.MaxOccurs) &&
            ContentEquality.Equal(this.Term, other.Term);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ContentEquality.Hash(this.Documentation));
        hash.Add(ContentEquality.Hash(this.MinOccurs));
        hash.Add(ContentEquality.Hash(this.MaxOccurs));
        hash.Add(ContentEquality.Hash(this.Term));
        return hash.ToHashCode();
    }
}
