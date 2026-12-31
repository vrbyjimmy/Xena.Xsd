// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>An xs:any or xs:anyAttribute (go-xslt <code>WildcardView</code>).</summary>
public sealed record XsdWildcardView(string Mode, List<string> Namespaces, string ProcessContents) :
                                                            IXsdTermView
{
    /// <summary>Equal by the values of the components, lists by their items.</summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(XsdWildcardView? other) =>
        other is not null &&
            ContentEquality.Equal(this.Mode, other.Mode) &&
            ContentEquality.Equal(this.Namespaces, other.Namespaces) &&
            ContentEquality.Equal(this.ProcessContents, other.ProcessContents);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ContentEquality.Hash(this.Mode));
        hash.Add(ContentEquality.Hash(this.Namespaces));
        hash.Add(ContentEquality.Hash(this.ProcessContents));
        return hash.ToHashCode();
    }
}
