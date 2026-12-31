// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The outcome of a validation attempt (go-xslt <code>Result</code>): valid iff
/// the instance is schema-valid; otherwise the errors explain why (the first one
/// at least).
/// </summary>
public sealed record XsdValidationResult(bool Valid, List<XsdError> Errors)
{
    /// <summary>Create a valid result.</summary>
    public static XsdValidationResult CreateValid()
    {
        return new XsdValidationResult(true, new());
    }

    /// <summary>Create an invalid result.</summary>
    public static XsdValidationResult CreateInvalid(XsdError error)
    {
        return new XsdValidationResult(false, new(error));
    }
}
