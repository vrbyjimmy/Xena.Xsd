// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Numerics;

namespace Xena.Xsd.Tests;

/// <summary>The Java library methods the tests were written with.</summary>
internal static class JavaExtensions
{
    extension(string text)
    {
        /// <summary>The text without leading and trailing white space (String.strip).</summary>
        public string Strip() => JavaText.Strip(text);

        /// <summary>Whether the whole text matches a Java expression (String.matches).</summary>
        public bool Matches(string regex) => Pattern.Compile(regex).Matcher(text).Matches();

        /// <summary>Replaces every match of an expression (String.replaceAll, without group references).</summary>
        public string ReplaceAll(string regex, string replacement) =>
            System.Text.RegularExpressions.Regex.Replace(text, regex, replacement.Replace("$", "$$", StringComparison.Ordinal), System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>The number of code points of a part of the text (String.codePointCount).</summary>
        public int CodePointCount(int from, int to) => Arith.CodePointCount(text[from..to]);
    }

    extension(Random random)
    {
        /// <summary>A number from 0 up to a bound (Random.nextInt).</summary>
        public int NextInt(int bound) => random.Next(bound);
    }

    extension<T>(List<T> list)
    {
        /// <summary>Gets whether the list has items.</summary>
        public bool IsNotEmpty => list.Count != 0;

        /// <summary>Gets whether the list has no items.</summary>
        public bool IsEmpty => list.Count == 0;

        /// <summary>Removes and returns the first item.</summary>
        public T RemoveFirst()
        {
            var first = list[0];
            list.RemoveAt(0);
            return first;
        }
    }

    /// <summary>A value as Java's toString writes it: a collection as [a, b], null as null.</summary>
    public static string JavaString(object? value) => value switch
    {
        null => "null",
        string text => text,
        bool flag => flag ? "true" : "false",
        System.Collections.IDictionary map => "{" + string.Join(", ", map.Keys.Cast<object?>().Select(k => JavaString(k) + "=" + JavaString(map[k!]))) + "}",
        System.Collections.IEnumerable items => "[" + string.Join(", ", items.Cast<object?>().Select(JavaString)) + "]",
        _ => value.ToString() ?? "null",
    };

    /// <summary>A number with leading zeros up to a width (StringHelper.getLeadingZero).</summary>
    public static string GetLeadingZero(long value, int width) =>
        value < 0 ? "-" + (-value).ToString(CultureInfo.InvariantCulture).PadLeft(width, '0') : value.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');

    /// <summary>Lower-case hexadecimal of bytes (HexFormat.of().formatHex).</summary>
    public static string Hex(byte[] bytes) => Convert.ToHexStringLower(bytes);

    /// <summary>Whether a day exists in a month of the proleptic Gregorian calendar (YearMonth.isValidDay).</summary>
    public static bool IsValidDay(long year, int month, int day)
    {
        var leap = (year % 4 == 0 && year % 100 != 0) || year % 400 == 0;
        var length = month switch
        {
            2 => leap ? 29 : 28,
            4 or 6 or 9 or 11 => 30,
            _ => 31,
        };
        return day >= 1 && day <= length;
    }

    /// <summary>Parses a Java integer lexical (BigInteger(String)).</summary>
    public static BigInteger ParseBigInteger(string text) => BigInteger.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
}
