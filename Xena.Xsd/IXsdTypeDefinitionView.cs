// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// A simple or complex type definition of the read-only component model (go-xslt
/// <code>TypeDefinitionView</code>).
/// </summary>
public interface IXsdTypeDefinitionView
{
    /// <summary>Get the name of the type.</summary>
    XsdName Name { get; }

    /// <summary>Check whether the type is a simple type.</summary>
    bool IsSimple { get; }

    /// <summary>Get the built-in type this type is or derives from.</summary>
    XsdName BuiltinBase { get; }
}
