// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>A sequence, choice or all group (go-xslt <code>ModelGroupView</code>).</summary>
public sealed record XsdModelGroupView(XsdCompositor Compositor, List<XsdParticleView> Particles) :
                                                                IXsdTermView
{
    /// <summary>Equal by the values of the components, lists by their items.</summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(XsdModelGroupView? other) =>
        other is not null &&
            ContentEquality.Equal(this.Compositor, other.Compositor) &&
            ContentEquality.Equal(this.Particles, other.Particles);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ContentEquality.Hash(this.Compositor));
        hash.Add(ContentEquality.Hash(this.Particles));
        return hash.ToHashCode();
    }
}
