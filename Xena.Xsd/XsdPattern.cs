// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath;
using Xena.XPath.Context;
using Xena.XPath.Regex;

namespace Xena.Xsd;

/// <summary>
/// A compiled XSD pattern facet (regular expression of XML Schema Part 2,
/// Appendix F; go-xslt <code>compileXSDPattern</code> /
/// <code>validateXSDRegex</code>). The grammar check is
/// XsdRegexGrammar; the matcher is <see cref="XsdRegexNfa"/>, an automaton of the pattern after the XSD adjustments
/// whose atoms the XPath regular expression translator reads.
/// </summary>
sealed class XsdPattern
{
    /// <summary>The compiled patterns kept, by version and pattern: a pattern is compiled once for all the schemas that have it.</summary>
    private const int CacheSize = 1_000;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, XsdPattern> Cache = new(StringComparer.Ordinal);

    private readonly string source;

    // An XSD pattern matches the whole value
    private readonly XsdRegexNfa nfa;

    private XsdPattern(string source, XsdRegexNfa nfa)
    {
        this.source = source;
        this.nfa = nfa;
    }

    /// <summary>
    /// Replace the top-level <code>\p{IsX}</code> and <code>\P{IsX}</code> atoms
    /// naming a block the engine does not know by a match-anything atom, as XSD
    /// 1.1 reads an unrecognised block name (go-xslt
    /// <code>rewriteUnknownBlocks</code>).
    /// </summary>
    private static string RewriteUnknownBlocks(string pattern)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        int[] a = Arith.GetCodePoints(pattern);
        StringBuilder sb = new StringBuilder(pattern.Length);
        bool inClass = false;
        for (int i = 0; i < a.Length; i++)
        {
            int r = a[i];
            if (r == '\\' && i + 1 < a.Length)
            {
                int n = a[i + 1];
                if ((n == 'p' || n == 'P') && !inClass && i + 2 < a.Length && a[i + 2] == '{')
                {
                    int j = i + 3;
                    while (j < a.Length && a[j] != '}')
                        j++;
                    if (j < a.Length)
                    {
                        string body = Arith.FromCodePoints(a, i + 3, j - (i + 3));
                        if (body.StartsWith("Is", StringComparison.Ordinal) && !XsdRegexGrammar.IsBlockKnown(body[2..]))
                        {
                            // XSD-syntax match-anything atom
                            sb.Append("[\\s\\S]");
                            i = j;
                            continue;
                        }
                    }
                }
                sb.AppendCodePoint(r).AppendCodePoint(n);
                i++;
                continue;
            }
            if (r == '[')
                inClass = true;
            else
                if (r == ']')
                    inClass = false;
            sb.AppendCodePoint(r);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Escape '^' and '$' outside character classes: XSD patterns have no anchors,
    /// both are ordinary characters (go-xslt <code>escapeXSDAnchors</code>).
    /// </summary>
    private static string EscapeAnchors(string pattern)
    {
        int[] a = Arith.GetCodePoints(pattern);
        StringBuilder sb = new StringBuilder(pattern.Length + 4);
        bool inClass = false;
        for (int i = 0; i < a.Length; i++)
        {
            int r = a[i];
            if (r == '\\' && i + 1 < a.Length)
            {
                sb.AppendCodePoint(r).AppendCodePoint(a[i + 1]);
                i++;
                continue;
            }
            switch (r)
            {
                case '[':
                    inClass = true;
                    break;
                case ']':
                    inClass = false;
                    break;
                case '^':
                case '$':
                    if (!inClass)
                        sb.Append('\\');
                    break;
                default:
                    break;
            }
            sb.AppendCodePoint(r);
        }
        return sb.ToString();
    }


    internal string Source => this.source;

    /// <summary>
    /// Check a pattern against the XSD regular expression grammar of the given
    /// version (go-xslt <code>validateXSDRegex</code>).
    /// </summary>
    internal static void ValidateSyntax(string pattern, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdRegexGrammar.Validate(pattern, version == XsdVersion.V11);
    }

    /// <summary>
    /// Compile a pattern that passed ValidateSyntax for the version
    /// (go-xslt <code>compileXSDPattern</code>). A pattern the engine cannot
    /// execute throws XsdUnsupportedException, never an invalid verdict.
    /// </summary>
    internal static XsdPattern Compile(string pattern, XsdVersion version)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        bool xsd11 = version == XsdVersion.V11;
        string key = (xsd11 ? "1" : "0") + pattern;
        if (Cache.TryGetValue(key, out var cached))
            return cached;
        var ret = CompileImpl(pattern, xsd11);
        // A failed compilation throws and is not kept
        if (Cache.Count >= CacheSize)
            Cache.Clear();
        Cache[key] = ret;
        return ret;
    }

    private static XsdPattern CompileImpl(string pattern, bool xsd11)
    {
        string adjusted = EscapeAnchors(xsd11 ? RewriteUnknownBlocks(pattern) : pattern);
        try
        {
            return new XsdPattern(pattern, XsdRegexNfa.Compile(adjusted, xsd11));
        }
        catch (XPathException ex)
        {
            throw new XsdUnsupportedException("The pattern " + XsdLexHelper.Quote(pattern) + " cannot be compiled: " + ex.Message, ex);
        }
    }

    internal bool Matches(string value) => this.nfa.Matches(value);
}
