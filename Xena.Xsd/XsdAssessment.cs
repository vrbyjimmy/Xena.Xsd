// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The result of XsdValidationOptions):
/// the validation result plus the governing type of every element and attribute
/// that was assessed.
/// </summary>
public sealed record XsdAssessment(XsdValidationResult Result, List<XsdNodeType> NodeTypes)
{
    /// <summary>Equal by the values of the components, lists by their items.</summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(XsdAssessment? other) =>
        other is not null &&
            ContentEquality.Equal(this.Result, other.Result) &&
            ContentEquality.Equal(this.NodeTypes, other.NodeTypes);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ContentEquality.Hash(this.Result));
        hash.Add(ContentEquality.Hash(this.NodeTypes));
        return hash.ToHashCode();
    }
}
