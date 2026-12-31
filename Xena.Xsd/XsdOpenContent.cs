// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// An XSD 1.1 {open content} property: extra children the content model admits,
/// anywhere (interleave) or after the model (suffix). Mode <code>none</code>
/// records an explicit opt-out.
/// </summary>
sealed class XsdOpenContent
{
    internal const string ModeInterleave = "interleave";
    internal const string ModeSuffix = "suffix";
    internal const string ModeNone = "none";

    internal string mode;
    internal XsdWildcard? wildcard;

    internal XsdOpenContent(string mode, XsdWildcard? wildcard)
    {
        this.mode = mode;
        this.wildcard = wildcard;
    }
}
