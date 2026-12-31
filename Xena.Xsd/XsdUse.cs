// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>The use of an attribute in a complex type.</summary>
public enum XsdUse
{
    /// <summary>The attribute may be present.</summary>
    Optional,
    /// <summary>The attribute must be present.</summary>
    Required,
    /// <summary>The attribute must not be present.</summary>
    Prohibited
}

/// <summary>The members of <see cref="XsdUse"/>.</summary>
public static class XsdUseExtensions
{
    extension(XsdUse value)
    {
        /// <summary>Get the ID of this value, as written in a schema document.</summary>
        public string ID => value switch
        {
            XsdUse.Optional => "optional",
            XsdUse.Required => "required",
            XsdUse.Prohibited => "prohibited",
            _ => throw new ArgumentOutOfRangeException(nameof(value)),
        };
    }
}
