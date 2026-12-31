// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;

namespace Xena.Xsd;

/// <summary>
/// An XSD 1.1 <code>xs:alternative</code> (conditional type assignment). An empty
/// .m_sRawTest is the default alternative.
/// </summary>
sealed class XsdTypeAlternative
{
    /// <summary>The <code>@test</code> source text, empty for the default alternative.</summary>
    internal string rawTest = "";
    internal IXsdType? type;
    internal OrderedDictionary<string, string> ns = new();
    internal string defaultNS = "";
    /// <summary>The compiled test; <code>null</code> only for the default alternative.</summary>
    internal CompiledXPath? xPath;
}
