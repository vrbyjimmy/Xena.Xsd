// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;

namespace Xena.Xsd;

/// <summary>
/// A matcher for the regular expression of an XSD <code>pattern</code> facet, without a schema:
/// the same grammar check and matching as the validator, anchored at both ends as XSD requires.
/// Thread-safe.
/// </summary>
public sealed class XsdPatternMatcher
{
    private readonly XsdPattern pattern;

    private XsdPatternMatcher(XsdPattern pattern)
    {
        this.pattern = pattern;
    }

    /// <summary>Check whether a value matches the pattern.</summary>
    public bool Matches(string value)
    {
        ValueEnforcer.NotNull(value, "Value");
        return this.pattern.Matches(value);
    }

    /// <summary>Compile an XSD regular expression.</summary>
    public static XsdPatternMatcher Compile(string pattern, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ValueEnforcer.NotNull(pattern, "Pattern");
        XsdPattern.ValidateSyntax(pattern, version);
        return new XsdPatternMatcher(XsdPattern.Compile(pattern, version));
    }
}
