// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;
using Xena.XPath.Regex;

namespace Xena.Xsd;

/// <summary>
/// The XSD pattern-facet grammar check (go-xslt <code>ValidateRegexGrammar</code>
/// for <code>GrammarXSD10</code> and <code>GrammarXSD11</code>, in
/// <code>internal/xpath/regex_grammar.go</code>): it flags the constructs the
/// regular expression engine accepts but XML Schema Part 2 Appendix F (1.0) or G
/// (1.1) forbids, and only unambiguously invalid ones. The scan is iterative
/// apart from the class-subtraction nesting, which is bounded.
/// </summary>
sealed class XsdRegexGrammar
{
    /// <summary>The deepest nesting of class subtractions accepted.</summary>
    private const int MaxClassNesting = 1_000;

    /// <summary>The closed vocabulary of catEsc general categories (Appendix F charProp).</summary>
    private static readonly HashSet<string> Categories = ["L", "Lu", "Ll", "Lt", "Lm", "Lo", "M", "Mn", "Mc", "Me", "N", "Nd", "Nl", "No", "P", "Pc", "Pd", "Ps", "Pe", "Pi", "Pf", "Po", "Z", "Zs", "Zl", "Zp", "S", "Sm", "Sc", "Sk", "So", "C", "Cc", "Cf", "Co", "Cn"];

    private static readonly XsdRegexGrammar Instance = new XsdRegexGrammar();

    private XsdRegexGrammar()
    {}

    /// <summary>An error of the grammar check, turned into the invalid verdict on top.</summary>
    private sealed class GrammarError : Exception
    {
        internal GrammarError(string message)
            : base(message)
        {
        }
    }

    internal static bool IsBlockKnown(string name)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        try
        {
            XPathRegex.Compile("\\p{Is" + name + "}", "", true);
            return true;
        }
        catch (XPathException)
        {
            return false;
        }
    }

    private static bool IsDigit(int c)
    {
        return c >= '0' && c <= '9';
    }

    private static bool AllDigits(string s)
    {
        if (s.Length == 0)
            return false;
        for (int i = 0; i < s.Length; i++)
            if (!IsDigit(s[i]))
                return false;
        return true;
    }

    private static bool ValidQuantBody(string s)
    {
        if (s.Length == 0)
            return false;
        int comma = s.IndexOf(',');
        string min = comma < 0 ? s : s[0..comma];
        if (!AllDigits(min))
            return false;
        if (comma >= 0 && comma < s.Length - 1)
        {
            string max = s[(comma + 1)..];
            if (!AllDigits(max))
                return false;
            // Compared as unbounded naturals: strip leading zeros, longer wins,
            // else lexicographic
            string n = TrimLeftZeros(min);
            string m = TrimLeftZeros(max);
            if (n.Length > m.Length || (n.Length == m.Length && string.CompareOrdinal(n, m) > 0))
                return false;
        }
        return true;
    }


    private static string TrimLeftZeros(string s)
    {
        int i = 0;
        while (i < s.Length && s[i] == '0')
            i++;
        return s[i..];
    }


    private static string Slice(int[] a, int from, int to)
    {
        return Arith.FromCodePoints(a, from, to - from);
    }

    /// <summary>
    /// Check the body of a <code>\p{...}</code> or <code>\P{...}</code> escape
    /// (charProp: a category or an <code>Is</code> block escape). A block name
    /// must be non-empty and consist of ASCII letters, digits and hyphens; under
    /// XSD 1.0 it must also be a block the regular expression engine knows
    /// (.isBlockKnown), while XSD 1.1 accepts an unknown one. Anything
    /// else must be one of the general categories of <code>CATEGORIES</code>.
    /// </summary>
    private static void ValidCharProp(string body, bool xsd11)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (body.StartsWith("Is", StringComparison.Ordinal))
        {
            string name = body[2..];
            if (name.Length == 0)
                throw new GrammarError("\\p{Is}: missing block name");
            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];
                if (!((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '-'))
                    throw new GrammarError("\\p{" + body + "}: invalid block name");
            }
            // An unknown block name is an error in XSD 1.0; 1.1 tolerates it, the
            // block then matches every character
            if (!xsd11 && !IsBlockKnown(name))
                throw new GrammarError("\\p{" + body + "}: unknown block");
            return;
        }
        if (!Categories.Contains(body))
            throw new GrammarError("\\p{" + body + "}: unknown category");
    }

    private static int ClassAtomEnd(int[] a, int j, bool xsd11)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (a[j] != '\\')
            return j + 1;
        if (j + 1 >= a.Length)
            throw new GrammarError("trailing backslash");
        int n = a[j + 1];
        if (n >= '0' && n <= '9')
            throw new GrammarError("back-reference/octal escape not allowed in XSD");
        if ((n == 'p' || n == 'P') && j + 2 < a.Length && a[j + 2] == '{')
        {
            int k = j + 3;
            while (k < a.Length && a[k] != '}')
                k++;
            if (k >= a.Length)
                throw new GrammarError("unclosed \\p{...}");
            ValidCharProp(Slice(a, j + 3, k), xsd11);
            return k + 1;
        }
        // The XSD escape repertoire is closed: SingleCharEsc, MultiCharEsc and
        // catEsc
        switch (n)
        {
            case 'n':
            case 'r':
            case 't':
            case '\\':
            case '|':
            case '.':
            case '?':
            case '*':
            case '+':
            case '(':
            case ')':
            case '{':
            case '}':
            case '-':
            case '[':
            case ']':
            case '^':
            case 's':
            case 'S':
            case 'i':
            case 'I':
            case 'c':
            case 'C':
            case 'd':
            case 'D':
            case 'w':
            case 'W':
                break;
            case 'p':
            case 'P':
                throw new GrammarError("\\" + (char)n + " requires a {...} property");
            case '$':
                // '$' is a NormalChar in XSD, so "\$" is not a SingleCharEsc there
                throw new GrammarError("\\$ is not a valid XSD escape");
            default:
                throw new GrammarError("\\" + new string(char.ConvertFromUtf32(n)) + " is not a valid XSD escape");
        }
        return j + 2;
    }

    private static int RangeEndpoint(int[] a, int j, int end)
    {
        if (a[j] != '\\')
            return a[j];
        if (end - j != 2)
            return -1;
        int n = a[j + 1];
        switch (n)
        {
            case 'n':
                return '\n';
            case 'r':
                return '\r';
            case 't':
                return '\t';
            case '\\':
            case '|':
            case '.':
            case '?':
            case '*':
            case '+':
            case '(':
            case ')':
            case '{':
            case '}':
            case '-':
            case '[':
            case ']':
            case '^':
                return n;
            default:
                return -1;
        }
    }

    /// <summary>
    /// Validate the character class expression starting at a[nStart] == '[' and
    /// return the index of its closing ']'.
    /// </summary>
    private static int ValidateCharClass(int[] a, int start, bool xsd11, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (depth > MaxClassNesting)
            throw new XsdUnsupportedException("Character class subtractions nested more than " + MaxClassNesting + " levels");
        int j = start + 1;
        if (j < a.Length && a[j] == '^')
            j++;
        bool first = true;
        bool prevRange = false;
        while (j < a.Length)
        {
            int c = a[j];
            if (c == ']')
            {
                if (first)
                    throw new GrammarError("empty character class");
                return j;
            }
            if (c == '[')
                throw new GrammarError("unescaped '[' in character class");
            if (c == '-')
            {
                if (j + 1 < a.Length && a[j + 1] == '[')
                {
                    // Class subtraction, must be last
                    if (first)
                        throw new GrammarError("class subtraction requires a non-empty base");
                    int end = ValidateCharClass(a, j + 1, xsd11, depth + 1);
                    if (end + 1 >= a.Length || a[end + 1] != ']')
                        throw new GrammarError("class subtraction must be last");
                    return end + 1;
                }
                // A bare '-' right after a completed range is a legal literal under
                // strict XSD 1.0 only as the class's trailing hyphen or the base
                // group's trailing literal before a subtraction; XSD 1.1 reads it as a
                // literal either way
                bool trailingHyphen = j + 1 < a.Length && a[j + 1] == ']';
                bool subtractionLeadIn = j + 2 < a.Length && a[j + 1] == '-' && a[j + 2] == '[';
                if (!xsd11 && prevRange && !trailingHyphen && !subtractionLeadIn)
                    throw new GrammarError("chained range in character class");
                // An unescaped '-' may not be a range's left endpoint (both versions)
                if (j + 2 < a.Length && a[j + 1] == '-' && a[j + 2] != '[' && a[j + 2] != ']')
                    throw new GrammarError("unescaped '-' as range endpoint");
                j++;
                first = false;
                prevRange = false;
                continue;
            }
            int aEnd = ClassAtomEnd(a, j, xsd11);
            first = false;
            if (aEnd < a.Length && a[aEnd] == '-' && !(aEnd + 1 < a.Length && (a[aEnd + 1] == '[' || a[aEnd + 1] == ']')))
            {
                if (aEnd + 1 >= a.Length)
                    throw new GrammarError("unclosed character class");
                // Nor may an unescaped '-' be the right endpoint
                if (a[aEnd + 1] == '-')
                    throw new GrammarError("unescaped '-' as range endpoint");
                // A range: atom '-' atom
                int bEnd = ClassAtomEnd(a, aEnd + 1, xsd11);
                // Each endpoint must denote a single character, and the range may not
                // be reversed
                int lo = RangeEndpoint(a, j, aEnd);
                int hi = RangeEndpoint(a, aEnd + 1, bEnd);
                if (lo < 0 || hi < 0)
                    throw new GrammarError("a multi-character escape cannot be a range endpoint");
                if (lo > hi)
                    throw new GrammarError("reversed character range");
                j = bEnd;
                prevRange = true;
                continue;
            }
            j = aEnd;
            prevRange = false;
        }
        throw new GrammarError("unclosed character class");
    }

    /// <summary>
    /// Scan a whole pattern once, left to right, over its code points. Outside
    /// a character class it checks: escapes via ._classAtomEnd (closed
    /// escape repertoire, no back-references); character classes via
    /// ._validateCharClass; no unescaped <code>]</code>; a quantifier
    /// (<code>*</code>, <code>+</code>, <code>?</code> or a well-formed
    /// <code>{n}</code>, <code>{n,}</code>, <code>{n,m}</code> with n not above
    /// m) only directly after an atom and never two in a row, so
    /// <code>*?</code> and the like (reluctant quantifiers) are rejected; no
    /// <code>(?</code> group syntax; balanced parentheses. A <code>|</code>
    /// starts a new, possibly empty branch. An unescaped <code>}</code> outside
    /// a quantifier is rejected. Every other character counts as an atom.
    /// </summary>
    private static void ValidateImpl(string pattern, bool xsd11)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        int[] a = Arith.GetCodePoints(pattern);
        bool prevQuant = false;
        bool prevAtom = false;
        int depth = 0;
        for (int i = 0; i < a.Length; i++)
        {
            int c = a[i];
            if (c == '\\')
            {
                int end = ClassAtomEnd(a, i, xsd11);
                i = end - 1;
                prevQuant = false;
                prevAtom = true;
                continue;
            }
            switch (c)
            {
                case '[':
                    i = ValidateCharClass(a, i, xsd11, 0);
                    prevQuant = false;
                    prevAtom = true;
                    break;
                case ']':
                    throw new GrammarError("unescaped ']' outside a character class");
                case '}':
                    // Not a NormalChar (Datatypes 1.1 G.4.2, 1.0 F.1.1)
                    throw new GrammarError("unescaped '}' outside a quantifier");
                case '*':
                case '+':
                    // piece ::= atom quantifier?: a quantifier needs a preceding atom
                    // and at most one may appear
                    if (prevQuant)
                        throw new GrammarError("double quantifier");
                    if (!prevAtom)
                        throw new GrammarError("quantifier with no preceding atom");
                    prevQuant = true;
                    break;
                case '?':
                    if (prevQuant)
                        throw new GrammarError("reluctant quantifiers are not allowed in XSD");
                    if (!prevAtom)
                        throw new GrammarError("quantifier with no preceding atom");
                    prevQuant = true;
                    break;
                case '{':
                {
                    int j = i + 1;
                    while (j < a.Length && a[j] != '}')
                        j++;
                    if (j >= a.Length || !ValidQuantBody(Slice(a, i + 1, j)))
                        throw new GrammarError("malformed quantifier");
                    if (prevQuant)
                        throw new GrammarError("double quantifier");
                    if (!prevAtom)
                        throw new GrammarError("quantifier with no preceding atom");
                    i = j;
                    prevQuant = true;
                    break;
                }
                case '(':
                    if (i + 1 < a.Length && a[i + 1] == '?')
                        throw new GrammarError("(?...) group syntax is not allowed in XSD");
                    depth++;
                    prevQuant = false;
                    prevAtom = false;
                    break;
                case ')':
                    // An unmatched ')' is not a NormalChar
                    if (depth == 0)
                        throw new GrammarError("unbalanced ')'");
                    depth--;
                    prevQuant = false;
                    prevAtom = true;
                    break;
                case '|':
                    // A branch may be empty, so '|' only resets the piece state
                    prevQuant = false;
                    prevAtom = false;
                    break;
                default:
                    prevQuant = false;
                    prevAtom = true;
                    break;
            }
        }
        if (depth > 0)
            throw new GrammarError("unterminated group");
    }

    internal static void Validate(string pattern, bool xsd11)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        try
        {
            ValidateImpl(pattern, xsd11);
        }
        catch (GrammarError ex)
        {
            throw XsdCompiler.Invalid("", "invalid pattern " + XsdLexHelper.Quote(pattern) + ": " + ex.Message);
        }
    }
}
