// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>The content type kind of a complex type.</summary>
public enum XsdContentKind
{
    /// <summary>No content.</summary>
    Empty,
    /// <summary>Character data validated by a simple type.</summary>
    Simple,
    /// <summary>Child elements per a particle.</summary>
    ElementOnly,
    /// <summary>Character data interspersed with child elements.</summary>
    Mixed
}

/// <summary>The members of <see cref="XsdContentKind"/>.</summary>
public static class XsdContentKindExtensions
{
    extension(XsdContentKind value)
    {
        /// <summary>Get the ID of this value, as written in a schema document.</summary>
        public string ID => value switch
        {
            XsdContentKind.Empty => "empty",
            XsdContentKind.Simple => "simple",
            XsdContentKind.ElementOnly => "elementOnly",
            XsdContentKind.Mixed => "mixed",
            _ => throw new ArgumentOutOfRangeException(nameof(value)),
        };
    }
}
