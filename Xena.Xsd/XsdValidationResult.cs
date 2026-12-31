// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The outcome of a validation attempt (go-xslt <code>Result</code>): valid iff
/// the instance is schema-valid; otherwise the errors explain why (the first one
/// at least).
/// </summary>
public sealed record XsdValidationResult(bool Valid, List<XsdError> Errors)
{
    /// <summary>Equal by the values of the components, lists by their items.</summary>
    /// <param name="other">The other value.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(XsdValidationResult? other) =>
        other is not null &&
            ContentEquality.Equal(this.Valid, other.Valid) &&
            ContentEquality.Equal(this.Errors, other.Errors);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ContentEquality.Hash(this.Valid));
        hash.Add(ContentEquality.Hash(this.Errors));
        return hash.ToHashCode();
    }

    /// <summary>Create a valid result.</summary>
    public static XsdValidationResult CreateValid()
    {
        return new XsdValidationResult(true, new());
    }

    /// <summary>Create an invalid result.</summary>
    public static XsdValidationResult CreateInvalid(XsdError error)
    {
        return new XsdValidationResult(false, [error]);
    }
}
