// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>How the suite is read for a version (phoxtrot XsdSuiteRules): which tests apply and what they expect.</summary>
internal static class XsdSuiteRules
{
    public const string Valid = "valid";
    public const string Invalid = "invalid";
    public const string Indeterminate = "indeterminate";
    public const string StatusQueried = "queried";
    public const string TokenFullXPathInCta = "full-xpath-in-CTA";

    /// <summary>The version tokens a run claims: the version and, for 1.1, the full XPath in type alternatives the validator has.</summary>
    public static HashSet<string> GetClaimedTokens(XsdVersion version)
    {
        HashSet<string> ret = [version.ID];
        if (version == XsdVersion.V11)
            ret.Add(TokenFullXPathInCta);
        return ret;
    }

    /// <summary>Whether a <c>version</c> attribute (a list of tokens, empty for all) applies to the claimed tokens.</summary>
    public static bool IsVersionApplicable(string attr, ISet<string> claimed) =>
        string.IsNullOrWhiteSpace(attr) || attr.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Any(claimed.Contains);

    /// <summary>The expected validity for the claimed tokens: the first <c>expected</c> all of whose tokens are claimed, else the generic one.</summary>
    public static string? GetExpectedValidity(List<XsdExpected> expected, ISet<string> claimed)
    {
        string? generic = null;
        foreach (var exp in expected)
        {
            if (string.IsNullOrWhiteSpace(exp.Version))
            {
                generic = exp.Validity;
                continue;
            }
            if (exp.Version.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(claimed.Contains))
                return exp.Validity;
        }
        return generic;
    }

    /// <summary>Whether the last current status is "queried" (a verdict the W3C disputes).</summary>
    public static bool IsQueried(List<string> currentStatuses) => currentStatuses.Count != 0 && currentStatuses[^1] == StatusQueried;

    /// <summary>Whether a verdict meets the expected validity.</summary>
    public static bool IsVerdictOk(bool valid, string expected) => expected switch
    {
        Valid => valid,
        Invalid => !valid,
        _ => false,
    };
}
