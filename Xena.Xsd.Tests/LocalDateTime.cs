// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests;

/// <summary>
/// The part of java.time.LocalDateTime the temporal tests take as their reference: a date and time of the proleptic Gregorian
/// calendar of any year (DateTime ends at the year 9999).
/// </summary>
internal readonly record struct LocalDateTime(long Year, int Month, int Day, int Hour, int Minute, int Second)
{
    public static LocalDateTime Of(long year, int month, int day, int hour, int minute) => new(year, month, day, hour, minute, 0);

    public static LocalDateTime Of(long year, int month, int day, int hour, int minute, int second) => new(year, month, day, hour, minute, second);

    /// <summary>Adds days.</summary>
    public LocalDateTime PlusDays(long days)
    {
        var (y, m, d) = CivilFromDays(DaysFromCivil(this.Year, this.Month, this.Day) + days);
        return this with { Year = y, Month = m, Day = d };
    }

    /// <summary>Adds months, the day cut to the length of the month reached (LocalDateTime.plusMonths).</summary>
    public LocalDateTime PlusMonths(long months)
    {
        var total = (this.Year * 12) + (this.Month - 1) + months;
        var y = Math.DivRem(total, 12L, out var rem);
        if (rem < 0)
        {
            rem += 12;
            y--;
        }

        var m = (int)rem + 1;
        return this with { Year = y, Month = m, Day = Math.Min(this.Day, MonthLength(y, m)) };
    }

    /// <summary>The seconds from 1970-01-01T00:00:00 of this date and time read as UTC.</summary>
    public long ToEpochSecond(ZoneOffset offset) =>
        (DaysFromCivil(this.Year, this.Month, this.Day) * 86400L) + (this.Hour * 3600L) + (this.Minute * 60L) + this.Second - offset.TotalSeconds;

    private static int MonthLength(long year, int month) => month switch
    {
        2 => (year % 4 == 0 && year % 100 != 0) || year % 400 == 0 ? 29 : 28,
        4 or 6 or 9 or 11 => 30,
        _ => 31,
    };

    // Howard Hinnant's days_from_civil: days from 1970-01-01
    private static long DaysFromCivil(long y, int m, int d)
    {
        y -= m <= 2 ? 1 : 0;
        var era = (y >= 0 ? y : y - 399) / 400;
        var yoe = y - (era * 400);
        var doy = ((153 * (m + (m > 2 ? -3 : 9))) + 2) / 5 + d - 1;
        var doe = (yoe * 365) + (yoe / 4) - (yoe / 100) + doy;
        return (era * 146097) + doe - 719468;
    }

    private static (long Year, int Month, int Day) CivilFromDays(long z)
    {
        z += 719468;
        var era = (z >= 0 ? z : z - 146096) / 146097;
        var doe = z - (era * 146097);
        var yoe = (doe - (doe / 1460) + (doe / 36524) - (doe / 146096)) / 365;
        var y = yoe + (era * 400);
        var doy = doe - ((365 * yoe) + (yoe / 4) - (yoe / 100));
        var mp = ((5 * doy) + 2) / 153;
        var d = (int)(doy - (((153 * mp) + 2) / 5) + 1);
        var m = (int)(mp < 10 ? mp + 3 : mp - 9);
        return (m <= 2 ? y + 1 : y, m, d);
    }
}

/// <summary>A fixed offset from UTC (java.time.ZoneOffset).</summary>
internal readonly record struct ZoneOffset(int TotalSeconds)
{
    public static readonly ZoneOffset Utc = new(0);
}
