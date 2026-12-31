// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>The verdict of the validator on a schema or an instance: valid, invalid, or no verdict (unsupported), with a message.</summary>
internal sealed record XsdVerdict(bool IsValid, bool IsUnsupported, string? Message)
{
    public static XsdVerdict Valid() => new(true, false, null);

    public static XsdVerdict Invalid(string? message) => new(false, false, message);

    public static XsdVerdict Unsupported(string? message) => new(false, true, message);
}
