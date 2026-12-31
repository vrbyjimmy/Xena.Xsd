// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Ops;
using Xena.XPath.Value;

namespace Xena.Xsd;

/// <summary>
/// Hand-written lexical scanners for the hot datatypes (go-xslt
/// <code>lexscan.go</code> plus the hexBinary and base64Binary scanners of
/// <code>simpletype.go</code>). Each accepts exactly the language of the regular
/// expression it stands for and costs a character loop instead of a regular
/// expression run, which matters for a base64Binary value of tens of megabytes.
/// </summary>
sealed class XsdLexScan
{
    /// <summary>
    /// The base64 characters (A-Z, a-z, 0-9, '+' and '/') by their ASCII code. A
    /// table lookup instead of range comparisons, whose branches are mispredicted
    /// on (random) base64 data all the time.
    /// </summary>
    private static readonly bool[] Base64Chars = new bool[128];

    static XsdLexScan()
    {
        for (char c = 'A'; c <= 'Z'; c++)
            Base64Chars[c] = true;
        for (char c = 'a'; c <= 'z'; c++)
            Base64Chars[c] = true;
        for (char c = '0'; c <= '9'; c++)
            Base64Chars[c] = true;
        Base64Chars['+'] = true;
        Base64Chars['/'] = true;
    }

    private static readonly XsdLexScan Instance = new XsdLexScan();

    private XsdLexScan()
    {}

    private static bool IsDigit(char c)
    {
        return c >= '0' && c <= '9';
    }

    internal static bool IsIntegerLex(string value)
    {
        int len = value.Length;
        int i = 0;
        if (i < len && (value[i] == '+' || value[i] == '-'))
            i++;
        if (i == len)
            return false;
        for (; i < len; i++)
            if (!IsDigit(value[i]))
                return false;
        return true;
    }

    internal static bool IsDecimalLex(string value)
    {
        int len = value.Length;
        int i = 0;
        if (i < len && (value[i] == '+' || value[i] == '-'))
            i++;
        int intDigits = 0;
        while (i < len && IsDigit(value[i]))
        {
            i++;
            intDigits++;
        }
        int fracDigits = 0;
        if (i < len && value[i] == '.')
        {
            i++;
            while (i < len && IsDigit(value[i]))
            {
                i++;
                fracDigits++;
            }
        }
        return i == len && (intDigits > 0 || fracDigits > 0);
    }

    /// <summary>
    /// An all-ASCII value is decided here (the ASCII part of NameStartChar minus
    /// ':' is <code>[A-Za-z_]</code>, NameChar adds <code>[-.0-9]</code>), anything
    /// else is left to the full production.
    /// </summary>
    internal static bool IsNCNameLex(string value)
    {
        int len = value.Length;
        if (len == 0)
            return false;
        for (int i = 0; i < len; i++)
        {
            char c = value[i];
            if (c >= 0x80)
                return XsdLexical.IsNCName(value);
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_')
                continue;
            if (i > 0 && (IsDigit(c) || c == '-' || c == '.'))
                continue;
            // An ASCII character no NCName may hold at this position; a later
            // non-ASCII one cannot make the value match
            return false;
        }
        return true;
    }

    internal static bool IsHexBinaryLex(string value)
    {
        int len = value.Length;
        if (len % 2 != 0)
            return false;
        for (int i = 0; i < len; i++)
        {
            char c = value[i];
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                return false;
        }
        return true;
    }

    private static bool IsBase64Char(char c)
    {
        return c < Base64Chars.Length && Base64Chars[c];
    }

    /// <summary>
    /// The XSD Part 2 grammar: base64 characters in groups of four with optional
    /// single spaces between characters, where only the final group may be padded
    /// ("=" needs a B16 character before it, "==" a B04 character before that).
    /// </summary>
    internal static bool IsBase64BinaryLex(string value)
    {
        int len = value.Length;
        // The leading run of base64 characters (usually all but the padding) in a
        // tight loop
        int run = 0;
        while (run < len && IsBase64Char(value[run]))
            run++;
        // Base64 characters and '=' seen, spaces excluded
        int n = run;
        // '=' seen so far; nothing but '=' may follow the first
        int pad = 0;
        // The last base64 character, the one before any padding
        char last = run > 0 ? value[run - 1] : 0;
        for (int i = run; i < len; i++)
        {
            char c = value[i];
            if (IsBase64Char(c))
            {
                if (pad > 0)
                    return false;
                last = c;
            }
            else
                if (c == ' ')
                {
                    // A single space between characters; none leading, trailing or
                    // doubled
                    if (i == 0 || i == len - 1 || value[i - 1] == ' ')
                        return false;
                    continue;
                }
                else
                    if (c == '=')
                        pad++;
                    else
                        return false;
            n++;
        }
        if (n % 4 != 0)
            return false;
        switch (pad)
        {
            case 0:
                return true;
            case 1:
                return "AEIMQUYcgkosw048".IndexOf(last, StringComparison.Ordinal) >= 0;
            case 2:
                return "AQgw".IndexOf(last, StringComparison.Ordinal) >= 0;
            default:
                return false;
        }
    }

    private static int TwoDigits(string s, int i)
    {
        char c1 = s[i];
        char c2 = s[i + 1];
        if (!IsDigit(c1) || !IsDigit(c2))
            return -1;
        return (c1 - '0') * 10 + (c2 - '0');
    }

    /// <summary>
    /// The timezone that ends a date/time lexical: nothing, <code>Z</code> or
    /// <code>(+|-)hh:mm</code> with at most 14:00 (Datatypes 1.1
    /// <code>timezoneFrag</code>).
    /// </summary>
    private static ETriState TimezoneAtEnd(string s, int pos)
    {
        int rest = s.Length - pos;
        if (rest == 0)
            return ETriState.True;
        if (rest == 1)
            return s[pos] == 'Z' ? ETriState.True : ETriState.Undefined;
        if (rest != 6)
            return ETriState.Undefined;
        char sign = s[pos];
        if ((sign != '+' && sign != '-') || s[pos + 3] != ':')
            return ETriState.Undefined;
        int hour = TwoDigits(s, pos + 1);
        int minute = TwoDigits(s, pos + 4);
        if (hour < 0 || minute < 0)
            return ETriState.Undefined;
        return ETriState.ValueOf(minute <= 59 && hour * 60 + minute <= XdmDateTimeValue.MaxTimezoneMinutes);
    }

    /// <summary>
    /// Decide the common xs:date and xs:dateTime lexical forms in place (go-xslt
    /// <code>dateLexicalFast</code>, extended by timezone offsets and fractional
    /// seconds): a year of exactly four digits without sign, then for xs:date
    /// <code>-MM-DD</code>, for xs:dateTime <code>-MM-DDThh:mm:ss</code> with an
    /// optional fraction, each followed by no timezone, <code>Z</code> or
    /// <code>(+|-)hh:mm</code>. The verdict is the one of the cast
    /// (XdmDateTimeValue.parse): the month 1 to 12, the day in the month
    /// (proleptic Gregorian, year 0000 a leap year), minute and second below 60,
    /// the hour below 24 or <code>24:00:00</code> with a zero fraction, the
    /// timezone at most 14:00. The XSD 1.0 rule against year 0000 is checked by
    /// the caller before. Anything else (a sign, a longer year, white space,
    /// another type) is left to the general path.
    /// </summary>
    internal static ETriState GetDateLexFast(AtomicType prim, string s)
    {
        if (prim != AtomicType.Date && prim != AtomicType.DateTime)
            return ETriState.Undefined;
        int len = s.Length;
        if (len < 10 || s[4] != '-' || s[7] != '-')
            return ETriState.Undefined;
        int century = TwoDigits(s, 0);
        int yearInCentury = TwoDigits(s, 2);
        int month = TwoDigits(s, 5);
        int day = TwoDigits(s, 8);
        if (century < 0 || yearInCentury < 0 || month < 0 || day < 0)
            return ETriState.Undefined;
        bool dateOK = month >= 1 &&
            month <= 12 &&
            day >= 1 &&
            day <= DateTimeCalendar.GetDaysInMonth(century * 100 + yearInCentury, month);
        if (prim == AtomicType.Date)
        {
            ETriState timezone = TimezoneAtEnd(s, 10);
            if (!timezone.IsDefined)
                return ETriState.Undefined;
            return ETriState.ValueOf(dateOK && timezone.IsTrue);
        }
        if (len < 19 || s[10] != 'T' || s[13] != ':' || s[16] != ':')
            return ETriState.Undefined;
        int hour = TwoDigits(s, 11);
        int minute = TwoDigits(s, 14);
        int second = TwoDigits(s, 17);
        if (hour < 0 || minute < 0 || second < 0)
            return ETriState.Undefined;
        int pos = 19;
        bool zeroFraction = true;
        if (pos < len && s[pos] == '.')
        {
            pos++;
            int fractionStart = pos;
            while (pos < len && IsDigit(s[pos]))
            {
                if (s[pos] != '0')
                    zeroFraction = false;
                pos++;
            }
            // A dot without digits is left to the general path
            if (pos == fractionStart)
                return ETriState.Undefined;
        }
        ETriState timezone = TimezoneAtEnd(s, pos);
        if (!timezone.IsDefined)
            return ETriState.Undefined;
        // Two digits of seconds are below 60 with any fraction
        bool timeOK = minute <= 59 &&
            second <= 59 &&
            (hour < 24 || (hour == 24 && minute == 0 && second == 0 && zeroFraction));
        return ETriState.ValueOf(dateOK && timeOK && timezone.IsTrue);
    }
}
