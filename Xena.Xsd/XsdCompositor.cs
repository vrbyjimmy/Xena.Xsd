// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The {compositor} of a model group (XSD 1.1 Part 1 section 3.8.1): the
/// members of a sequence match in order, of a choice exactly one, and of an all
/// in any order.
/// </summary>
public enum XsdCompositor
{
    /// <summary>A sequence: the members match in order.</summary>
    Sequence,
    /// <summary>A choice: exactly one member matches.</summary>
    Choice,
    /// <summary>An all group: the members match in any order.</summary>
    All
}

/// <summary>The members of <see cref="XsdCompositor"/>.</summary>
public static class XsdCompositorExtensions
{
    extension(XsdCompositor value)
    {
        /// <summary>Get the ID of this value, as written in a schema document.</summary>
        public string ID => value switch
        {
            XsdCompositor.Sequence => "sequence",
            XsdCompositor.Choice => "choice",
            XsdCompositor.All => "all",
            _ => throw new ArgumentOutOfRangeException(nameof(value)),
        };
    }
}
