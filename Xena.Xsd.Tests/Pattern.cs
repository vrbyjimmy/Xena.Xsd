// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;

namespace Xena.Xsd.Tests;

/// <summary>
/// The part of java.util.regex.Pattern the tests take as their reference: a backtracking matcher over code points (not UTF-16
/// units) of the syntax the tests write - alternation, groups, the greedy quantifiers, literals and escapes (<c>\x{H}</c>,
/// <c>\t</c>, <c>\p{Lu}</c>...), the dot and character classes with ranges, negation, nesting and intersection (<c>&amp;&amp;</c>).
/// A matcher tells, as Java's, whether the input matches as a whole and whether a match attempt read past its end
/// (<see cref="Tests.Matcher.HitEnd"/>), which says that more input could still make it match.
/// </summary>
public sealed class Pattern
{
    private readonly Node root;

    private Pattern(Node root) => this.root = root;

    /// <summary>Compiles an expression.</summary>
    /// <param name="regex">The expression in Java syntax.</param>
    /// <returns>The pattern.</returns>
    public static Pattern Compile(string regex)
    {
        var parser = new Parser(regex);
        var node = parser.ParseAlternation();
        if (parser.Pos != parser.Text.Length)
            throw new ArgumentException("Unexpected '" + char.ConvertFromUtf32(parser.Text[parser.Pos]) + "' in " + regex);
        return new Pattern(node);
    }

    /// <summary>Creates the matcher of an input.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The matcher.</returns>
    public Tests.Matcher Matcher(string input) => new(this.root, input);

    /// <summary>Splits a text at the matches of this pattern as String.split does: no leading empty part for a match of
    /// nothing at the start, no trailing empty parts.</summary>
    /// <param name="input">The text.</param>
    /// <returns>The parts.</returns>
    public string[] Split(string input)
    {
        var cps = Tests.Matcher.CodePoints(input);
        var matcher = new Tests.Matcher(this.root, cps);
        var parts = new List<string>();
        var index = 0;
        var from = 0;
        var found = false;
        while (from <= cps.Length)
        {
            var start = -1;
            var end = -1;
            for (var i = from; i <= cps.Length && start < 0; i++)
            {
                var e = matcher.MatchAt(i);
                if (e >= 0)
                {
                    start = i;
                    end = e;
                }
            }

            if (start < 0)
                break;
            from = end == start ? end + 1 : end;
            if (index == 0 && start == 0 && start == end)
                continue;
            found = true;
            parts.Add(Tests.Matcher.Text(cps, index, start));
            index = end;
        }

        if (!found)
            return [input];
        parts.Add(Tests.Matcher.Text(cps, index, cps.Length));
        while (parts.Count > 0 && parts[^1].Length == 0)
            parts.RemoveAt(parts.Count - 1);
        return [.. parts];
    }

    internal abstract class Node
    {
    }

    internal sealed class Seq(List<Node> items) : Node
    {
        public List<Node> Items { get; } = items;
    }

    internal sealed class Alt(List<Node> branches) : Node
    {
        public List<Node> Branches { get; } = branches;
    }

    internal sealed class Repeat(Node item, int min, int max) : Node
    {
        public Node Item { get; } = item;

        public int Min { get; } = min;

        public int Max { get; } = max;
    }

    internal sealed class CharTest(Func<int, bool> test) : Node
    {
        public Func<int, bool> Test { get; } = test;
    }

    private sealed class Parser(string text)
    {
        public int[] Text { get; } = Tests.Matcher.CodePoints(text);

        public int Pos { get; private set; }

        private int Peek => this.Pos < this.Text.Length ? this.Text[this.Pos] : -1;

        public Node ParseAlternation()
        {
            var branches = new List<Node> { this.ParseSequence() };
            while (this.Peek == '|')
            {
                this.Pos++;
                branches.Add(this.ParseSequence());
            }

            return branches.Count == 1 ? branches[0] : new Alt(branches);
        }

        private Node ParseSequence()
        {
            var items = new List<Node>();
            while (this.Peek is not (-1 or '|' or ')'))
                items.Add(this.ParseQuantified(this.ParseAtom()));
            return new Seq(items);
        }

        private Node ParseQuantified(Node atom)
        {
            while (true)
            {
                switch (this.Peek)
                {
                    case '?':
                        this.Pos++;
                        atom = new Repeat(atom, 0, 1);
                        break;
                    case '*':
                        this.Pos++;
                        atom = new Repeat(atom, 0, int.MaxValue);
                        break;
                    case '+':
                        this.Pos++;
                        atom = new Repeat(atom, 1, int.MaxValue);
                        break;
                    case '{':
                        this.Pos++;
                        var min = this.ParseInt();
                        var max = min;
                        if (this.Peek == ',')
                        {
                            this.Pos++;
                            max = this.Peek == '}' ? int.MaxValue : this.ParseInt();
                        }

                        this.Expect('}');
                        atom = new Repeat(atom, min, max);
                        break;
                    default:
                        return atom;
                }
            }
        }

        private int ParseInt()
        {
            var start = this.Pos;
            while (this.Peek is >= '0' and <= '9')
                this.Pos++;
            return int.Parse(Tests.Matcher.Text(this.Text, start, this.Pos), CultureInfo.InvariantCulture);
        }

        private void Expect(int c)
        {
            if (this.Peek != c)
                throw new ArgumentException("Expected '" + (char)c + "' at " + this.Pos);
            this.Pos++;
        }

        private Node ParseAtom()
        {
            var c = this.Text[this.Pos++];
            switch (c)
            {
                case '(':
                    if (this.Peek == '?')
                    {
                        this.Pos++;
                        this.Expect(':');
                    }

                    var inner = this.ParseAlternation();
                    this.Expect(')');
                    return inner;
                case '[':
                    return new CharTest(this.ParseClassBody());
                case '.':
                    return new CharTest(cp => cp is not ('\n' or '\r' or 0x85 or 0x2028 or 0x2029));
                case '\\':
                    return new CharTest(this.ParseEscape());
                default:
                    return new CharTest(cp => cp == c);
            }
        }

        // After '[': the items up to the closing ']', with && intersections
        private Func<int, bool> ParseClassBody()
        {
            var negate = false;
            if (this.Peek == '^')
            {
                this.Pos++;
                negate = true;
            }

            Func<int, bool>? result = null;
            Func<int, bool>? union = null;
            var first = true;
            while (this.Peek != ']' || first)
            {
                first = false;
                if (this.Peek == -1)
                    throw new ArgumentException("Unclosed character class");
                if (this.Peek == '&' && this.Pos + 1 < this.Text.Length && this.Text[this.Pos + 1] == '&')
                {
                    this.Pos += 2;
                    var left = union ?? (_ => false);
                    result = result == null ? left : And(result, left);
                    union = null;
                    continue;
                }

                Func<int, bool> item;
                if (this.Peek == '[')
                {
                    this.Pos++;
                    item = this.ParseClassBody();
                }
                else
                {
                    var lo = this.ParseClassChar(out var single);
                    if (single is null)
                    {
                        item = lo!;
                    }
                    else if (this.Peek == '-' && this.Pos + 1 < this.Text.Length && this.Text[this.Pos + 1] != ']')
                    {
                        this.Pos++;
                        this.ParseClassChar(out var high);
                        var from = single.Value;
                        var to = high ?? throw new ArgumentException("Bad range");
                        item = cp => cp >= from && cp <= to;
                    }
                    else
                    {
                        var only = single.Value;
                        item = cp => cp == only;
                    }
                }

                union = union == null ? item : Or(union, item);
            }

            this.Pos++;
            var last = union ?? (_ => false);
            var body = result == null ? last : And(result, last);
            return negate ? cp => !body(cp) : body;
        }

        // A character of a class: a single code point (single set) or a class escape (returned)
        private Func<int, bool>? ParseClassChar(out int? single)
        {
            var c = this.Text[this.Pos++];
            if (c != '\\')
            {
                single = c;
                return null;
            }

            var save = this.Pos;
            var simple = this.SingleEscape();
            if (simple != null)
            {
                single = simple;
                return null;
            }

            this.Pos = save;
            single = null;
            return this.ParseEscape();
        }

        // After '\': a single character escape, or null
        private int? SingleEscape()
        {
            var c = this.Text[this.Pos];
            switch (c)
            {
                case 'x':
                    this.Pos++;
                    if (this.Peek == '{')
                    {
                        this.Pos++;
                        var start = this.Pos;
                        while (this.Peek != '}')
                            this.Pos++;
                        var hex = Tests.Matcher.Text(this.Text, start, this.Pos);
                        this.Pos++;
                        return int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    }

                    this.Pos += 2;
                    return int.Parse(Tests.Matcher.Text(this.Text, this.Pos - 2, this.Pos), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                case 'u':
                    this.Pos += 5;
                    return int.Parse(Tests.Matcher.Text(this.Text, this.Pos - 4, this.Pos), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                case 't':
                    this.Pos++;
                    return '\t';
                case 'n':
                    this.Pos++;
                    return '\n';
                case 'r':
                    this.Pos++;
                    return '\r';
                case 'f':
                    this.Pos++;
                    return '\f';
                default:
                    if (char.IsAsciiLetterOrDigit((char)c))
                        return null;
                    this.Pos++;
                    return c;
            }
        }

        // After '\': any escape
        private Func<int, bool> ParseEscape()
        {
            var single = this.SingleEscape();
            if (single != null)
            {
                var only = single.Value;
                return cp => cp == only;
            }

            var c = this.Text[this.Pos++];
            switch (c)
            {
                case 'd':
                    return cp => cp is >= '0' and <= '9';
                case 'D':
                    return cp => cp is not (>= '0' and <= '9');
                case 's':
                    return cp => cp is ' ' or '\t' or '\n' or '\r' or '\f' or 0x0B;
                case 'S':
                    return cp => cp is not (' ' or '\t' or '\n' or '\r' or '\f' or 0x0B);
                case 'w':
                    return cp => cp == '_' || (cp < 128 && char.IsAsciiLetterOrDigit((char)cp));
                case 'W':
                    return cp => !(cp == '_' || (cp < 128 && char.IsAsciiLetterOrDigit((char)cp)));
                case 'p':
                case 'P':
                    this.Expect('{');
                    var start = this.Pos;
                    while (this.Peek != '}')
                        this.Pos++;
                    var name = Tests.Matcher.Text(this.Text, start, this.Pos);
                    this.Pos++;
                    var test = Category(name);
                    return c == 'p' ? test : cp => !test(cp);
                default:
                    throw new ArgumentException("Unsupported escape \\" + char.ConvertFromUtf32(c));
            }
        }

        private static Func<int, bool> Category(string name)
        {
            if (name.StartsWith("Is", StringComparison.Ordinal))
                name = name[2..];
            var categories = Enum.GetValues<UnicodeCategory>().Where(u => Abbreviation(u).StartsWith(name, StringComparison.Ordinal)).ToHashSet();
            if (categories.Count == 0)
                throw new ArgumentException("Unknown category " + name);
            return cp => cp is >= 0 and <= 0x10FFFF && !(cp is >= 0xD800 and <= 0xDFFF) ? categories.Contains(CharUnicodeInfo.GetUnicodeCategory(cp)) : name == "C" || name == "Cs";
        }

        private static string Abbreviation(UnicodeCategory u) => u switch
        {
            UnicodeCategory.UppercaseLetter => "Lu",
            UnicodeCategory.LowercaseLetter => "Ll",
            UnicodeCategory.TitlecaseLetter => "Lt",
            UnicodeCategory.ModifierLetter => "Lm",
            UnicodeCategory.OtherLetter => "Lo",
            UnicodeCategory.NonSpacingMark => "Mn",
            UnicodeCategory.SpacingCombiningMark => "Mc",
            UnicodeCategory.EnclosingMark => "Me",
            UnicodeCategory.DecimalDigitNumber => "Nd",
            UnicodeCategory.LetterNumber => "Nl",
            UnicodeCategory.OtherNumber => "No",
            UnicodeCategory.SpaceSeparator => "Zs",
            UnicodeCategory.LineSeparator => "Zl",
            UnicodeCategory.ParagraphSeparator => "Zp",
            UnicodeCategory.Control => "Cc",
            UnicodeCategory.Format => "Cf",
            UnicodeCategory.Surrogate => "Cs",
            UnicodeCategory.PrivateUse => "Co",
            UnicodeCategory.ConnectorPunctuation => "Pc",
            UnicodeCategory.DashPunctuation => "Pd",
            UnicodeCategory.OpenPunctuation => "Ps",
            UnicodeCategory.ClosePunctuation => "Pe",
            UnicodeCategory.InitialQuotePunctuation => "Pi",
            UnicodeCategory.FinalQuotePunctuation => "Pf",
            UnicodeCategory.OtherPunctuation => "Po",
            UnicodeCategory.MathSymbol => "Sm",
            UnicodeCategory.CurrencySymbol => "Sc",
            UnicodeCategory.ModifierSymbol => "Sk",
            UnicodeCategory.OtherSymbol => "So",
            _ => "Cn",
        };

        private static Func<int, bool> Or(Func<int, bool> a, Func<int, bool> b) => cp => a(cp) || b(cp);

        private static Func<int, bool> And(Func<int, bool> a, Func<int, bool> b) => cp => a(cp) && b(cp);
    }
}
