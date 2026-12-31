// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;

namespace Xena.Xsd;

/// <summary>An XSD 1.1 <code>xs:assert</code> or simple-type <code>xs:assertion</code>.</summary>
sealed class XsdAssertion
{
    /// <summary>The <code>@test</code> source text.</summary>
    internal string test = "";
    internal OrderedDictionary<string, string> ns = new();
    internal string defaultNS = "";
    internal List<XsdMessage> msgs = new();
    /// <summary>The compiled <code>@test</code>.</summary>
    internal CompiledXPath? xPath;
}
