// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath;
using Xena.XPath.Context;
using Xena.XPath.Numerics;
using Xena.XPath.Ops;
using Xena.XPath.Value;

namespace Xena.Xsd;

/// <summary>
/// Casting and ordering of atomic values for the facet checks (go-xslt
/// <code>xpath.CastTo</code> and <code>xpath.CompareAtomic</code> as the XSD
/// code uses them). Values without timezone compare with the implicit timezone
/// UTC, so results never depend on the machine; for equality use
/// XdmAtomic), which keeps a value without a
/// timezone apart from one with a timezone.
/// </summary>
sealed class XsdValueCompare
{
    /// <summary>
    /// The four reference dateTimes (all at 00:00:00Z) of the duration order
    /// (Datatypes 1.1 3.3.6.1, 1.0 3.2.6.2).
    /// </summary>
    private static readonly DateOnly[] DurationReferences = { new DateOnly(1696, 9, 1),
        new DateOnly(1697, 2, 1),
        new DateOnly(1903, 3, 1),
        new DateOnly(1903, 7, 1) };
    /// <summary>Months of a Gregorian 400-year cycle.</summary>
    private const long CycleMonths = 4800;
    /// <summary>Seconds of a Gregorian 400-year cycle (146097 days).</summary>
    private static readonly BigDecimal CycleSeconds = BigDecimal.ValueOf(146097L * 86400L);
    private static readonly BigDecimal SecondsPerDay = BigDecimal.ValueOf(86400L);

    private static readonly XsdValueCompare Instance = new XsdValueCompare();

    private XsdValueCompare()
    {}

    private static bool IsNaNImpl(XdmAtomic value)
    {
        object payload = value.Value;
        return (payload is double d && double.IsNaN(d)) || (payload is float f && double.IsNaN(f));
    }

    private static bool IsGType(AtomicType type)
    {
        return type == AtomicType.GYear ||
            type == AtomicType.GYearMonth ||
            type == AtomicType.GMonth ||
            type == AtomicType.GMonthDay ||
            type == AtomicType.GDay;
    }


    internal static XdmAtomic? CastOrNull(string lexical, AtomicType target)
    {
        // XSD 1.1 xs:anyURI accepts every string (even ":a" and "%"); the stricter
        // check of the XPath cast does not apply, and 1.0's RFC 2396 rule is checked
        // where it applies (XsdLexHelper.validAnyURI10)
        if (target == AtomicType.AnyUri)
            return XdmAtomic.AnyUri(XsdWhiteSpace.CollapseText(lexical));
        try
        {
            return AtomicCaster.CastFromString(lexical, target, null);
        }
        catch (XPathException ex)
        {
            return null;
        }
    }

    /// <summary>
    /// The seconds from a reference date to the reference date plus a duration
    /// (Datatypes Appendix E: the months first, then the seconds). Whole
    /// 400-year cycles of the months are counted as 146097 days each, so no
    /// duration overflows the date arithmetic. The reference dates are first days
    /// of a month, so no day is pinned.
    /// </summary>
    /// <summary>The date some months after a date: the months of a duration below one 400-year cycle.</summary>
    private static DateOnly MonthsAfter(DateOnly date, long months)
    {
        return date.AddMonths(checked((int)months));
    }

    private static BigDecimal SecondsAfter(DateOnly @ref, XdmDurationValue duration)
    {
        long cycles = Arith.FloorDiv(duration.Months, CycleMonths);
        long rest = Arith.FloorMod(duration.Months, CycleMonths);
        long days = MonthsAfter(@ref, rest).DayNumber - @ref.DayNumber;
        return CycleSeconds.Multiply(BigDecimal.ValueOf(cycles))
                                                .Add(SecondsPerDay.Multiply(BigDecimal.ValueOf(days)))
                                                .Add(duration.Seconds);
    }

    /// <summary>
    /// Order two durations by the partial order of Datatypes 1.1 3.3.6.1 (1.0
    /// 3.2.6.2): both are added to each of the four reference dateTimes; if all
    /// four pairs are ordered the same way, so are the durations, otherwise they
    /// are incomparable (e.g. P1M and P30D).
    /// </summary>
    private static int? CompareDurations(XdmDurationValue a, XdmDurationValue b)
    {
        int? ret = null;
        foreach (DateOnly @ref in DurationReferences)
        {
            int c = SecondsAfter(@ref, a).CompareTo(SecondsAfter(@ref, b));
            if (ret == null)
                ret = (int.Signum(c));
            else
                if (ret.Value != int.Signum(c))
                    return null;
        }
        return ret;
    }

    /// <summary>
    /// Order two atomic values (go-xslt <code>CompareAtomic</code>): durations
    /// follow the partial order of the XSD datatypes (go-xslt folds months to
    /// seconds, a total order the specification does not have); NaN and
    /// incomparable values have no order.
    /// </summary>
    internal static int? Compare(XdmAtomic a, XdmAtomic b)
    {
        if (a.Value is XdmDurationValue da && b.Value is XdmDurationValue db)
            return CompareDurations(da, db);
        // The g* types have no order in XPath; XSD orders them on their reference
        // dates (go-xslt compares the time line value of every date/time type)
        if (a.Type == b.Type &&
            a.Type .IsDateTimeFamily &&
            IsGType(a.Type) &&
            a.Value is XdmDateTimeValue ta &&
            b.Value is XdmDateTimeValue tb)
            return (int.Signum(ta.CompareTo(tb, a.Type, 0)));
        if (IsNaNImpl(a) || IsNaNImpl(b))
            return null;
        try
        {
            DynamicContext ctx = new DynamicContext(new StaticContext());
            ctx.SetImplicitTimezoneMinutes(0);
            return (AtomicComparator.CompareForOrder(a, b, null, ctx));
        }
        catch (XPathException ex)
        {
            return null;
        }
    }

    /// <summary>
    /// Equality of two atomic values of one primitive, as the enumeration facet
    /// and value constraints use it (Datatypes 1.1 2.2.2). Two date/time values of
    /// which exactly one has a timezone offset are never equal: their order is
    /// either strict or indeterminate (Datatypes 1.1 D.2.1, 1.0 3.2.7.4, where
    /// only the case with both or neither timezoned can return
    /// <code>P = Q</code>). Otherwise the values are equal if
    /// XdmAtomic) orders them as 0; values without a
    /// timezone are compared field by field there, as both get the same implicit
    /// timezone.
    /// </summary>
    internal static bool IsEqual(XdmAtomic a, XdmAtomic b)
    {
        if (a.Value is XdmDateTimeValue ta &&
            b.Value is XdmDateTimeValue tb &&
            ta.HasTimezone != tb.HasTimezone)
            return false;
        int? c = Compare(a, b);
        return c != null && c.Value == 0;
    }

    /// <summary>Cast two lexical forms (each collapsed) to a type and order them.</summary>
    internal static int? CompareLexical(string a, string b, AtomicType type)
    {
        XdmAtomic a = CastOrNull(XsdWhiteSpace.CollapseText(aText), type);
        XdmAtomic b = CastOrNull(XsdWhiteSpace.CollapseText(bText), type);
        if (a == null || b == null)
            return null;
        return Compare(a, b);
    }
}
