// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// An expanded (namespace-qualified) name: the identity key of schema components
/// and instance elements. The empty name (both parts empty) stands for "no
/// name", e.g. of an anonymous type.
/// </summary>
public sealed record XsdName(string Space, string Local)
{
    /// <summary>The empty name.</summary>
    public static readonly XsdName None = new XsdName("", "");

    /// <summary>Check whether this is the empty name.</summary>
    public bool IsZero => Space.Length == 0 && Local.Length == 0;

    /// <summary>Create an expanded name from an XDM name.</summary>
    public static XsdName Of(XdmQName name)
    {
        return new XsdName(name.NamespaceUri, name.LocalName);
    }


    public override string ToString()
    {
        return Space.Length == 0 ? Local : "{" + Space + "}" + Local;
    }
}
