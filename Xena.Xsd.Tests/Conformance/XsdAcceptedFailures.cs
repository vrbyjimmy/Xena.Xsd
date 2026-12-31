// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text.RegularExpressions;

namespace Xena.Xsd.Tests.Conformance;

/// <summary>
/// The accepted failures of the suite, as <c>xsd-accepted-failures.md</c> documents them (phoxtrot QT3AcceptedFailures): every case named
/// in backticks in a heading or in a line that is only a list of such names, under the section <c>## XSD 1.0</c> or <c>## XSD 1.1</c> of
/// its version. A failing case that is not named there fails the test.
/// </summary>
internal static partial class XsdAcceptedFailures
{
    /// <summary>The names the Markdown documents.</summary>
    /// <param name="markdown">The text of the file.</param>
    /// <param name="version">The version whose section counts.</param>
    /// <returns>The names.</returns>
    public static HashSet<string> GetDocumentedNames(string markdown, XsdVersion version)
    {
        var ret = new HashSet<string>(StringComparer.Ordinal);
        var inSection = false;
        foreach (var line in markdown.Split('\n'))
        {
            var text = line.TrimEnd('\r').Trim();
            if (text.StartsWith("## ", StringComparison.Ordinal))
            {
                inSection = text == "## XSD " + version.ID;
                continue;
            }

            if (inSection && (text.StartsWith('#') || NameListLine().IsMatch(text)))
            {
                foreach (Match match in Backticked().Matches(text))
                    ret.Add(match.Groups[1].Value);
            }
        }
        return ret;
    }

    /// <summary>The failures the Markdown does not name, sorted.</summary>
    /// <param name="documented">The documented names.</param>
    /// <param name="fails">The names of the failing cases.</param>
    /// <returns>The undocumented ones.</returns>
    public static SortedSet<string> GetUndocumented(HashSet<string> documented, IEnumerable<string> fails) =>
        new(fails.Where(f => !documented.Contains(f)), StringComparer.Ordinal);

    [GeneratedRegex("`([^`\\n]+)`")]
    private static partial Regex Backticked();

    [GeneratedRegex("\\A(?:[-*][ \\t]+)?(?:`[^`\\n]+`[ \\t,]*)+\\.?\\z")]
    private static partial Regex NameListLine();
}
