// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The {variety} of a simple type definition (XSD 1.1 Part 2 section 4.1.1):
/// atomic, list of an item type, or union of member types.
/// </summary>
public enum XsdVariety
{
    /// <summary>An atomic type.</summary>
    Atomic,
    /// <summary>A list of an item type.</summary>
    List,
    /// <summary>A union of member types.</summary>
    Union
}

/// <summary>The members of <see cref="XsdVariety"/>.</summary>
public static class XsdVarietyExtensions
{
    extension(XsdVariety value)
    {
        /// <summary>Get the ID of this value, as written in a schema document.</summary>
        public string ID => value switch
        {
            XsdVariety.Atomic => "atomic",
            XsdVariety.List => "list",
            XsdVariety.Union => "union",
            _ => throw new ArgumentOutOfRangeException(nameof(value)),
        };
    }
}
