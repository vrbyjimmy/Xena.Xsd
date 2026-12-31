// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Globalization;
using Xena.XPath.Numerics;
using Xena.XPath.Ops;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Lexical helpers the loader needs (from go-xslt <code>simpletype.go</code>,
/// <code>loader.go</code> and <code>attributes.go</code>). The datatype
/// validation proper is phase V3 (XsdSimpleTypeValidator).
/// </summary>
sealed class XsdLexHelper
{
    private static readonly XsdLexHelper Instance = new XsdLexHelper();

    private XsdLexHelper()
    {}

    private static bool IsAlpha(char c)
    {
        return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
    }

    private static bool IsHex(char c)
    {
        return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
    }

    /// <summary>
    /// go-xslt <code>permissiveNCName</code>: the first character must be a letter
    /// (including letter numbers), '_' or an XML 1.0 (5th edition) NameStartChar;
    /// later ASCII characters must be
    /// <code>[A-Za-z0-9._-]</code>, and every non-ASCII character is permitted,
    /// so a valid Unicode name is never rejected.
    /// </summary>
    internal static bool PermissiveNCName(string s)
    {
        if (s.Length == 0)
            return false;
        int len = s.Length;
        int i = 0;
        bool first = true;
        while (i < len)
        {
            int c = s.CodePointAt(i);
            i += Arith.CharCount(c);
            if (c == ':')
                return false;
            if (first)
            {
                first = false;
                // The 5th edition's NameStartChar adds what no letter category holds
                // (an emoji, a Bengali digit)
                if (!(JavaCharacter.IsLetter(c) ||
                    JavaCharacter.GetType(c) == UnicodeCategory.LetterNumber ||
                    c == '_' ||
                    XmlNames.IsNCNameStartChar(c)))
                    return false;
                continue;
            }
            if (c < 0x80)
            {
                bool ok = (c >= 'a' && c <= 'z') ||
                    (c >= 'A' && c <= 'Z') ||
                    (c >= '0' && c <= '9') ||
                    c == '.' ||
                    c == '-' ||
                    c == '_';
                if (!ok)
                    return false;
            }
        }
        return true;
    }

    /// <summary>go-xslt <code>isNCName</code>: the permissive NCName check.</summary>
    internal static bool IsNCName(string s)
    {
        return PermissiveNCName(s);
    }

    /// <summary>
    /// go-xslt <code>validQNameLexical</code>: <code>(NCName ':')? NCName</code>
    /// with the permissive NCName reading; the prefix <code>xmlns</code> is never
    /// legal.
    /// </summary>
    internal static bool ValidQNameLexical(string s)
    {
        int i = s.IndexOf(':');
        if (i >= 0)
        {
            string prefix = s[0..i];
            string local = s[(i + 1)..];
            return !"xmlns".Equals(prefix) && PermissiveNCName(prefix) && PermissiveNCName(local);
        }
        return PermissiveNCName(s);
    }

    /// <summary>
    /// go-xslt <code>validAnyURI10</code>: the XSD 1.0 xs:anyURI lexical space, an
    /// RFC 2396 URI reference (RFC 2732 brackets tolerated), where non-ASCII
    /// characters and <code>&lt; &gt; "</code> count as pre-escapable.
    /// Every character must be an RFC 2396 URI character or such a
    /// pre-escapable one, and a <code>%</code> must start a two-hex-digit
    /// escape. If a colon occurs before the first <code>/</code>,
    /// <code>?</code> or <code>#</code>, the part before it must be a valid
    /// scheme (a letter, then letters, digits, <code>+ - .</code>) and the part
    /// after it, up to a fragment, must not be empty.
    /// </summary>
    internal static bool ValidAnyURI10(string s)
    {
        int len = s.Length;
        for (int i = 0; i < len; i++)
        {
            char c = s[i];
            if (c >= 0x80 || IsAlpha(c) || (c >= '0' && c <= '9'))
                continue;
            if ("-_.!~*'();/?:@&=+$,#[]<>\"".IndexOf(c, StringComparison.Ordinal) >= 0)
                continue;
            if (c == '%')
            {
                if (i + 2 >= len || !IsHex(s[i + 1]) || !IsHex(s[i + 2]))
                    return false;
                i += 2;
                continue;
            }
            return false;
        }
        string head = s;
        int stop = -1;
        for (int i = 0; i < len; i++)
        {
            char c = s[i];
            if (c == '/' || c == '?' || c == '#')
            {
                stop = i;
                break;
            }
        }
        if (stop >= 0)
            head = s[0..stop];
        int colon = head.IndexOf(':');
        if (colon >= 0)
        {
            string scheme = head[0..colon];
            if (scheme.Length == 0 || !IsAlpha(scheme[0]))
                return false;
            for (int j = 1; j < scheme.Length; j++)
            {
                char c = scheme[j];
                if (!(IsAlpha(c) || (c >= '0' && c <= '9') || c == '+' || c == '-' || c == '.'))
                    return false;
            }
            string rest = s[(colon + 1)..];
            int hash = rest.IndexOf('#');
            if (hash >= 0)
                rest = rest[0..hash];
            if (rest.Length == 0)
                return false;
        }
        return true;
    }

    /// <summary>
    /// go-xslt <code>lexEqualCollapsed</code>: compare two lexical values after
    /// whiteSpace="collapse" on both, as strings (not in a value space).
    /// </summary>
    internal static bool LexEqualCollapsed(string a, string b)
    {
        return XsdWhiteSpace.CollapseText(a).Equals(XsdWhiteSpace.CollapseText(b));
    }

    /// <summary>go-xslt <code>nonNegInt</code>.</summary>
    internal static int NonNegInt(string s)
    {
        string t = JavaText.Strip(s);
        if (t.Length == 0)
            return -1;
        try
        {
            var n = int.Parse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            return n < 0 ? -1 : n;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            return -1;
        }
    }

    /// <summary>
    /// go-xslt <code>atoiOr</code> for occurrence values: the trimmed text as an
    /// integer, clamped to the int range on overflow (go-xslt clamps to its 64-bit
    /// int), 0 if it is no integer.
    /// </summary>
    internal static int AtoiOr(string s)
    {
        string t = JavaText.Strip(s);
        int i = 0;
        bool neg = false;
        if (i < t.Length && (t[i] == '+' || t[i] == '-'))
        {
            neg = t[i] == '-';
            i++;
        }
        if (i >= t.Length)
            return 0;
        long n = 0;
        for (; i < t.Length; i++)
        {
            char c = t[i];
            if (c < '0' || c > '9')
                return 0;
            if (n <= int.MaxValue)
                n = n * 10 + (c - '0');
        }
        if (neg)
            return n > int.MaxValue ? int.MinValue : (int) -n;
        return n > int.MaxValue ? int.MaxValue : (int)n;
    }

    /// <summary>
    /// go-xslt <code>xmlFields</code>: split at runs of XML whitespace (space,
    /// tab, CR, LF), dropping empty fields.
    /// </summary>
    internal static List<string> XmlFields(string s)
    {
        List<string> ret = new();
        int len = s.Length;
        int start = -1;
        for (int i = 0; i < len; i++)
        {
            char c = s[i];
            if (XsdLexical.IsXmlWhitespace(c))
            {
                if (start >= 0)
                {
                    ret.Add(s[start..i]);
                    start = -1;
                }
            }
            else
                if (start < 0)
                    start = i;
        }
        if (start >= 0)
            ret.Add(s[start..]);
        return ret;
    }


    internal static string Quote(string s)
    {
        return "\"" + s + "\"";
    }
}
