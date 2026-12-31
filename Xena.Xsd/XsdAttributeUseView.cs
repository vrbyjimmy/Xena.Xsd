// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>An attribute of a complex type (go-xslt <code>AttributeUseView</code>).</summary>
public sealed record XsdAttributeUseView(List<XsdDocumentation> Documentation, XsdAttributeDeclView Declaration, XsdName Name, XsdSimpleTypeView? Type, XsdUse Use, string? DefaultValue, string? FixedValue)
{
    /// <summary>Equal by the values of the components, lists by their items.</summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(XsdAttributeUseView? other) =>
        other is not null &&
            ContentEquality.Equal(this.Documentation, other.Documentation) &&
            ContentEquality.Equal(this.Declaration, other.Declaration) &&
            ContentEquality.Equal(this.Name, other.Name) &&
            ContentEquality.Equal(this.Type, other.Type) &&
            ContentEquality.Equal(this.Use, other.Use) &&
            ContentEquality.Equal(this.DefaultValue, other.DefaultValue) &&
            ContentEquality.Equal(this.FixedValue, other.FixedValue);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ContentEquality.Hash(this.Documentation));
        hash.Add(ContentEquality.Hash(this.Declaration));
        hash.Add(ContentEquality.Hash(this.Name));
        hash.Add(ContentEquality.Hash(this.Type));
        hash.Add(ContentEquality.Hash(this.Use));
        hash.Add(ContentEquality.Hash(this.DefaultValue));
        hash.Add(ContentEquality.Hash(this.FixedValue));
        return hash.ToHashCode();
    }
}
