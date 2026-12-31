// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Facets (go-xslt <code>facet_constraints_test.go</code>): the schema
/// constraints on facets (Datatypes 1.0 and 1.1, section 4.3) and the facet
/// checks of values. The value checks run directly on the simple type of the
/// compiled schema, so they are decided without the instance validator.
/// </summary>
[TestClass]
public sealed class XsdFacetTest
{
    private static readonly int VerBoth = XsdTestSupport.VerBoth;
    private static readonly int Ver10 = XsdTestSupport.Ver10;
    private static readonly int Ver11 = XsdTestSupport.Ver11;
    private static readonly int SkipBug = XsdTestSupport.SkipBug;

    /// <summary>A value check.</summary>
    private sealed record ValCase(string Name, int Ver, string Typ, string Value, bool Valid)
    {}

    /// <summary>Build a base type B (restriction of a built-in) and D restricting B.</summary>
    private static string Two(string builtin, string baseFacets, string derivedFacets)
    {
        return "<xs:simpleType name=\"B\"><xs:restriction base=\"" +
            builtin +
            "\">" +
            baseFacets +
            "</xs:restriction></xs:simpleType>" +
            "<xs:simpleType name=\"D\"><xs:restriction base=\"B\">" +
            derivedFacets +
            "</xs:restriction></xs:simpleType>";
    }

    private static string One(string builtin, string facets)
    {
        return "<xs:simpleType name=\"D\"><xs:restriction base=\"" +
            builtin +
            "\">" +
            facets +
            "</xs:restriction></xs:simpleType>";
    }

    private static readonly Case[] Cases = {
        // cos-applicable-facets.
        new Case("length-on-string", VerBoth, One("xs:string", "<xs:length value=\"3\"/>"), true),
            new Case("length-on-hexBinary", VerBoth, One("xs:hexBinary", "<xs:length value=\"3\"/>"), true),
            new Case("length-on-int", VerBoth, One("xs:int", "<xs:length value=\"3\"/>"), false),
            new Case("totalDigits-on-string", VerBoth, One("xs:string", "<xs:totalDigits value=\"3\"/>"), false),
            new Case("fractionDigits-on-double", VerBoth, One("xs:double", "<xs:fractionDigits value=\"1\"/>"), false),
            new Case("maxInclusive-on-boolean", VerBoth, One("xs:boolean", "<xs:maxInclusive value=\"true\"/>"), false),
            new Case("maxInclusive-on-date", VerBoth, One("xs:date", "<xs:maxInclusive value=\"2020-01-01\"/>"), true),
            new Case("pattern-on-boolean", VerBoth, One("xs:boolean", "<xs:pattern value=\"true\"/>"), true),
            new Case("explicitTimezone-1.1", Ver11, One("xs:dateTime", "<xs:explicitTimezone value=\"required\"/>"), true),
            new Case("explicitTimezone-on-string", Ver11, One("xs:string", "<xs:explicitTimezone value=\"required\"/>"), false),
            new Case("explicitTimezone-1.0", Ver10, One("xs:dateTime", "<xs:explicitTimezone value=\"required\"/>"), false),
            new Case("explicitTimezone-bad-value", Ver11, One("xs:dateTime", "<xs:explicitTimezone value=\"sometimes\"/>"), false),
            new Case("unknown-facet", VerBoth, One("xs:string", "<xs:maxSize value=\"3\"/>"), false),
        // Facet values must be in the facet's value space.
        new Case("length-negative", VerBoth, One("xs:string", "<xs:length value=\"-1\"/>"), false),
            new Case("length-not-integer", VerBoth, One("xs:string", "<xs:length value=\"x\"/>"), false),
            new Case("totalDigits-zero", VerBoth, One("xs:decimal", "<xs:totalDigits value=\"0\"/>"), false),
            new Case("maxInclusive-not-of-type", VerBoth, One("xs:int", "<xs:maxInclusive value=\"abc\"/>"), false),
            new Case("whiteSpace-bad", VerBoth, One("xs:string", "<xs:whiteSpace value=\"trim\"/>"), false),
            new Case("pattern-bad-regex", VerBoth, One("xs:string", "<xs:pattern value=\"a(b\"/>"), false),
            new Case("enumeration-not-of-type", VerBoth, One("xs:int", "<xs:enumeration value=\"x\"/>"), false),
            new Case("facet-twice", VerBoth, One("xs:string", "<xs:maxLength value=\"3\"/><xs:maxLength value=\"4\"/>"), false),
        // Co-occurrence within one step.
        new Case("minLength-gt-maxLength", VerBoth, One("xs:string", "<xs:minLength value=\"5\"/><xs:maxLength value=\"4\"/>"), false),
            new Case("minLength-le-maxLength", VerBoth, One("xs:string", "<xs:minLength value=\"4\"/><xs:maxLength value=\"4\"/>"), true),
            new Case("length-with-minLength", VerBoth, One("xs:string", "<xs:length value=\"4\"/><xs:minLength value=\"4\"/>"), false),
            new Case("length-with-maxLength", VerBoth, One("xs:string", "<xs:length value=\"4\"/><xs:maxLength value=\"5\"/>"), false),
            new Case("maxInclusive-and-maxExclusive", VerBoth, One("xs:int", "<xs:maxInclusive value=\"4\"/><xs:maxExclusive value=\"5\"/>"), false),
            new Case("minInclusive-and-minExclusive", VerBoth, One("xs:int", "<xs:minInclusive value=\"4\"/><xs:minExclusive value=\"3\"/>"), false),
            new Case("min-gt-max", VerBoth, One("xs:int", "<xs:minInclusive value=\"5\"/><xs:maxInclusive value=\"4\"/>"), false),
            new Case("enumeration-on-boolean", VerBoth, One("xs:boolean", "<xs:enumeration value=\"true\"/>"), false),
        // Datatypes 4.3.8.4: minExclusive <= maxExclusive
        new Case("minExclusive-eq-maxExclusive", VerBoth, One("xs:decimal", "<xs:minExclusive value=\"4\"/><xs:maxExclusive value=\"4\"/>"), true),
            new Case("minInclusive-eq-maxInclusive", VerBoth, One("xs:decimal", "<xs:minInclusive value=\"4\"/><xs:maxInclusive value=\"4\"/>"), true),
            new Case("minExclusive-ge-maxInclusive", VerBoth, One("xs:decimal", "<xs:minExclusive value=\"5\"/><xs:maxInclusive value=\"4\"/>"), false),
            new Case("fractionDigits-gt-totalDigits", VerBoth, One("xs:decimal", "<xs:totalDigits value=\"2\"/><xs:fractionDigits value=\"3\"/>"), false),
            new Case("fractionDigits-on-integer-nonzero", VerBoth, One("xs:integer", "<xs:fractionDigits value=\"1\"/>"), false),
            new Case("date-bounds-ok", VerBoth, One("xs:date", "<xs:minInclusive value=\"2000-01-01\"/><xs:maxExclusive value=\"2001-01-01\"/>"), true),
            new Case("date-bounds-crossed", VerBoth, One("xs:date", "<xs:minInclusive value=\"2001-01-01\"/><xs:maxExclusive value=\"2000-01-01\"/>"), false),
            new Case("duration-bounds-crossed", VerBoth, One("xs:duration", "<xs:minInclusive value=\"P2D\"/><xs:maxInclusive value=\"P1D\"/>"), false),
            new Case("float-bounds-crossed", VerBoth, One("xs:float", "<xs:minInclusive value=\"2.5\"/><xs:maxInclusive value=\"1E0\"/>"), false),
        // Restriction steps (*-valid-restriction).
        new Case("maxLength-widened", VerBoth, Two("xs:string", "<xs:maxLength value=\"3\"/>", "<xs:maxLength value=\"4\"/>"), false),
            new Case("maxLength-narrowed", VerBoth, Two("xs:string", "<xs:maxLength value=\"4\"/>", "<xs:maxLength value=\"3\"/>"), true),
            new Case("minLength-widened", VerBoth, Two("xs:string", "<xs:minLength value=\"3\"/>", "<xs:minLength value=\"2\"/>"), false),
            new Case("maxLength-below-base-minLength", VerBoth, Two("xs:string", "<xs:minLength value=\"3\"/>", "<xs:maxLength value=\"2\"/>"), false),
            new Case("length-changed", VerBoth, Two("xs:string", "<xs:length value=\"3\"/>", "<xs:length value=\"4\"/>"), false),
            new Case("totalDigits-widened", VerBoth, Two("xs:decimal", "<xs:totalDigits value=\"3\"/>", "<xs:totalDigits value=\"4\"/>"), false),
            new Case("fractionDigits-widened", VerBoth, Two("xs:decimal", "<xs:fractionDigits value=\"2\"/>", "<xs:fractionDigits value=\"3\"/>"), false),
            new Case("whiteSpace-weakened", VerBoth, Two("xs:string", "<xs:whiteSpace value=\"collapse\"/>", "<xs:whiteSpace value=\"preserve\"/>"), false),
            new Case("whiteSpace-strengthened", VerBoth, Two("xs:string", "<xs:whiteSpace value=\"replace\"/>", "<xs:whiteSpace value=\"collapse\"/>"), true),
            new Case("whiteSpace-builtin-token-preserve", VerBoth, One("xs:token", "<xs:whiteSpace value=\"preserve\"/>"), false),
            new Case("maxInclusive-widened", VerBoth, Two("xs:int", "<xs:maxInclusive value=\"10\"/>", "<xs:maxInclusive value=\"11\"/>"), false),
            new Case("maxInclusive-vs-base-maxExclusive", VerBoth, Two("xs:int", "<xs:maxExclusive value=\"10\"/>", "<xs:maxInclusive value=\"10\"/>"), false),
            new Case("maxExclusive-vs-base-maxInclusive", VerBoth, Two("xs:int", "<xs:maxInclusive value=\"10\"/>", "<xs:maxExclusive value=\"10\"/>"), true),
            new Case("minInclusive-widened", VerBoth, Two("xs:int", "<xs:minInclusive value=\"10\"/>", "<xs:minInclusive value=\"9\"/>"), false),
            new Case("minExclusive-narrowed", VerBoth, Two("xs:int", "<xs:minInclusive value=\"10\"/>", "<xs:minExclusive value=\"10\"/>"), true),
            new Case("upper-below-base-lower", VerBoth, Two("xs:int", "<xs:minInclusive value=\"10\"/>", "<xs:maxInclusive value=\"5\"/>"), false),
            new Case("lower-above-base-upper", VerBoth, Two("xs:int", "<xs:maxInclusive value=\"10\"/>", "<xs:minInclusive value=\"11\"/>"), false),
            new Case("upper-empties-builtin", VerBoth, One("xs:positiveInteger", "<xs:maxInclusive value=\"0\"/>"), false),
            new Case("lower-empties-builtin", VerBoth, One("xs:byte", "<xs:minInclusive value=\"128\"/>"), false),
            new Case("fixed-facet-changed", VerBoth, Two("xs:string", "<xs:maxLength value=\"4\" fixed=\"true\"/>", "<xs:maxLength value=\"3\"/>"), false),
            new Case("fixed-facet-same", VerBoth, Two("xs:string", "<xs:maxLength value=\"4\" fixed=\"true\"/>", "<xs:maxLength value=\"4\"/>"), true),
            new Case("fixed-bound-changed", VerBoth, Two("xs:int", "<xs:maxInclusive value=\"10\" fixed=\"true\"/>", "<xs:maxInclusive value=\"9\"/>"), false),
            new Case("builtin-fixed-whitespace", VerBoth, One("xs:integer", "<xs:whiteSpace value=\"replace\"/>"), false),
            new Case("enumeration-outside-base", VerBoth, Two("xs:int", "<xs:maxInclusive value=\"10\"/>", "<xs:enumeration value=\"11\"/>"), false),
            new Case("enumeration-inside-base", VerBoth, Two("xs:int", "<xs:maxInclusive value=\"10\"/>", "<xs:enumeration value=\"9\"/>"), true),
            new Case("explicitTimezone-loosened", Ver11, Two("xs:dateTime", "<xs:explicitTimezone value=\"required\"/>", "<xs:explicitTimezone value=\"optional\"/>"), false),
            new Case("explicitTimezone-stamp-prohibited", Ver11, One("xs:dateTimeStamp", "<xs:explicitTimezone value=\"prohibited\"/>"), false),
            new Case("explicitTimezone-pinned-from-optional", Ver11, Two("xs:dateTime", "<xs:explicitTimezone value=\"optional\"/>", "<xs:explicitTimezone value=\"prohibited\"/>"), true),
        // Lists: length facets count items, enumeration literals are lists.
        new Case("list-length", VerBoth, "<xs:simpleType name=\"L\"><xs:list itemType=\"xs:int\"/></xs:simpleType>" + "<xs:simpleType name=\"D\"><xs:restriction base=\"L\"><xs:length value=\"2\"/></xs:restriction></xs:simpleType>", true),
            new Case("list-maxInclusive", VerBoth, "<xs:simpleType name=\"L\"><xs:list itemType=\"xs:int\"/></xs:simpleType>" + "<xs:simpleType name=\"D\"><xs:restriction base=\"L\"><xs:maxInclusive value=\"2\"/></xs:restriction></xs:simpleType>", false),
            new Case("list-enumeration-invalid-item", VerBoth, "<xs:simpleType name=\"L\"><xs:list itemType=\"xs:int\"/></xs:simpleType>" + "<xs:simpleType name=\"D\"><xs:restriction base=\"L\"><xs:enumeration value=\"1 x\"/></xs:restriction></xs:simpleType>", false),
            new Case("nmtokens-empty-enumeration", VerBoth, One("xs:NMTOKENS", "<xs:enumeration value=\"\"/>"), false),
            new Case("nmtokens-maxLength-zero", VerBoth, One("xs:NMTOKENS", "<xs:maxLength value=\"0\"/>"), false),
            new Case("nmtokens-length-with-inherited-minLength", VerBoth, One("xs:NMTOKENS", "<xs:length value=\"2\"/>"), true),
        // Unions accept only pattern, enumeration (and 1.1 assertions).
        new Case("union-pattern", VerBoth, "<xs:simpleType name=\"U\"><xs:union memberTypes=\"xs:int xs:date\"/></xs:simpleType><xs:simpleType name=\"D\"><xs:restriction base=\"U\"><xs:pattern value=\"\\d+\"/></xs:restriction></xs:simpleType>", true),
            new Case("union-maxLength", VerBoth, "<xs:simpleType name=\"U\"><xs:union memberTypes=\"xs:int xs:date\"/></xs:simpleType><xs:simpleType name=\"D\"><xs:restriction base=\"U\"><xs:maxLength value=\"3\"/></xs:restriction></xs:simpleType>", false),
            new Case("union-enumeration-no-member", VerBoth, "<xs:simpleType name=\"U\"><xs:union memberTypes=\"xs:int xs:date\"/></xs:simpleType><xs:simpleType name=\"D\"><xs:restriction base=\"U\"><xs:enumeration value=\"x\"/></xs:restriction></xs:simpleType>", false),
        // Value constraints checked against the facets.
        new Case("default-violates-facet", VerBoth, One("xs:string", "<xs:maxLength value=\"2\"/>") + "<xs:element name=\"e\" type=\"D\" default=\"abc\"/>", false),
            new Case("fixed-satisfies-facet", VerBoth, One("xs:string", "<xs:maxLength value=\"3\"/>") + "<xs:attribute name=\"a\" type=\"D\" fixed=\"abc\"/>", true),
    };

    private static readonly ValCase[] ValueCases = {
        new ValCase("string-length-ok", VerBoth, "<xs:restriction base=\"xs:string\"><xs:length value=\"3\"/></xs:restriction>", "abc", true),
            new ValCase("string-length-chars-not-bytes", VerBoth, "<xs:restriction base=\"xs:string\"><xs:length value=\"3\"/></xs:restriction>", "äöü", true),
            new ValCase("string-length-bad", VerBoth, "<xs:restriction base=\"xs:string\"><xs:length value=\"3\"/></xs:restriction>", "ab", false),
            new ValCase("string-minLength-bad", VerBoth, "<xs:restriction base=\"xs:string\"><xs:minLength value=\"3\"/></xs:restriction>", "ab", false),
            new ValCase("hex-length-octets", VerBoth, "<xs:restriction base=\"xs:hexBinary\"><xs:length value=\"2\"/></xs:restriction>", "0aFF", true),
            new ValCase("hex-length-octets-bad", VerBoth, "<xs:restriction base=\"xs:hexBinary\"><xs:length value=\"2\"/></xs:restriction>", "0aFF00", false),
            new ValCase("base64-maxLength-octets", VerBoth, "<xs:restriction base=\"xs:base64Binary\"><xs:maxLength value=\"3\"/></xs:restriction>", "AQID", true),
            new ValCase("base64-maxLength-octets-bad", VerBoth, "<xs:restriction base=\"xs:base64Binary\"><xs:maxLength value=\"2\"/></xs:restriction>", "AQID", false),
            new ValCase("anyURI-length", VerBoth, "<xs:restriction base=\"xs:anyURI\"><xs:maxLength value=\"5\"/></xs:restriction>", "a/b", true),
            new ValCase("collapse-before-length", VerBoth, "<xs:restriction base=\"xs:token\"><xs:length value=\"3\"/></xs:restriction>", "  a b  ", true),
            new ValCase("preserve-length-counts-spaces", VerBoth, "<xs:restriction base=\"xs:string\"><xs:length value=\"3\"/></xs:restriction>", " ab", true),
            new ValCase("replace-whitespace", VerBoth, "<xs:restriction base=\"xs:string\"><xs:whiteSpace value=\"replace\"/><xs:pattern value=\"a b\"/></xs:restriction>", "a\tb", true),
            new ValCase("pattern-anchored", VerBoth, "<xs:restriction base=\"xs:string\"><xs:pattern value=\"ab\"/></xs:restriction>", "xaby", false),
            new ValCase("pattern-multiple-or", VerBoth, "<xs:restriction base=\"xs:string\"><xs:pattern value=\"a\"/><xs:pattern value=\"b\"/></xs:restriction>", "b", true),
            new ValCase("pattern-steps-and", VerBoth, "<xs:restriction base=\"xs:string\"><xs:pattern value=\"a.\"/></xs:restriction>", "ab", true),
            new ValCase("pattern-class-subtraction", VerBoth, "<xs:restriction base=\"xs:string\"><xs:pattern value=\"[a-z-[aeiou]]+\"/></xs:restriction>", "bcd", true),
            new ValCase("pattern-class-subtraction-bad", VerBoth, "<xs:restriction base=\"xs:string\"><xs:pattern value=\"[a-z-[aeiou]]+\"/></xs:restriction>", "bad", false),
            new ValCase("pattern-name-escape", VerBoth, "<xs:restriction base=\"xs:string\"><xs:pattern value=\"\\i\\c*\"/></xs:restriction>", "_x1", true),
            new ValCase("enumeration-value-space-decimal", VerBoth, "<xs:restriction base=\"xs:decimal\"><xs:enumeration value=\"1.0\"/></xs:restriction>", "01.00", true),
            new ValCase("enumeration-value-space-float-nan", VerBoth, "<xs:restriction base=\"xs:float\"><xs:enumeration value=\"NaN\"/></xs:restriction>", "NaN", true),
            new ValCase("enumeration-qname-value", VerBoth, "<xs:restriction base=\"xs:QName\"><xs:enumeration value=\"foo\"/></xs:restriction>", " foo ", true),
            new ValCase("maxInclusive-decimal", VerBoth, "<xs:restriction base=\"xs:decimal\"><xs:maxInclusive value=\"10.5\"/></xs:restriction>", "10.50", true),
            new ValCase("maxExclusive-decimal", VerBoth, "<xs:restriction base=\"xs:decimal\"><xs:maxExclusive value=\"10.5\"/></xs:restriction>", "10.5", false),
            new ValCase("minExclusive-double", VerBoth, "<xs:restriction base=\"xs:double\"><xs:minExclusive value=\"0\"/></xs:restriction>", "1E-300", true),
            new ValCase("minExclusive-double-zero", VerBoth, "<xs:restriction base=\"xs:double\"><xs:minExclusive value=\"0\"/></xs:restriction>", "-0", false),
            new ValCase("maxInclusive-double-inf", VerBoth, "<xs:restriction base=\"xs:double\"><xs:maxInclusive value=\"1E10\"/></xs:restriction>", "INF", false),
            new ValCase("maxInclusive-double-nan", VerBoth, "<xs:restriction base=\"xs:double\"><xs:maxInclusive value=\"1E10\"/></xs:restriction>", "NaN", false),
            new ValCase("totalDigits-ok", VerBoth, "<xs:restriction base=\"xs:decimal\"><xs:totalDigits value=\"3\"/></xs:restriction>", "12.3", true),
            new ValCase("totalDigits-trailing-zeros", VerBoth, "<xs:restriction base=\"xs:decimal\"><xs:totalDigits value=\"3\"/></xs:restriction>", "12.300", true),
            new ValCase("totalDigits-leading-zeros", VerBoth, "<xs:restriction base=\"xs:decimal\"><xs:totalDigits value=\"2\"/></xs:restriction>", "0012", true),
            new ValCase("totalDigits-bad", VerBoth, "<xs:restriction base=\"xs:decimal\"><xs:totalDigits value=\"3\"/></xs:restriction>", "1234", false),
            new ValCase("fractionDigits-ok", VerBoth, "<xs:restriction base=\"xs:decimal\"><xs:fractionDigits value=\"2\"/></xs:restriction>", "1.20", true),
            new ValCase("fractionDigits-bad", VerBoth, "<xs:restriction base=\"xs:decimal\"><xs:fractionDigits value=\"2\"/></xs:restriction>", "1.234", false),
            new ValCase("date-maxInclusive", VerBoth, "<xs:restriction base=\"xs:date\"><xs:maxInclusive value=\"2020-12-31\"/></xs:restriction>", "2020-12-31", true),
            new ValCase("date-maxInclusive-bad", VerBoth, "<xs:restriction base=\"xs:date\"><xs:maxInclusive value=\"2020-12-31\"/></xs:restriction>", "2021-01-01", false),
            new ValCase("dateTime-timezone-compare", VerBoth, "<xs:restriction base=\"xs:dateTime\"><xs:maxInclusive value=\"2020-01-01T12:00:00Z\"/></xs:restriction>", "2020-01-01T13:00:00+01:00", true),
            new ValCase("dateTime-timezone-compare-bad", VerBoth, "<xs:restriction base=\"xs:dateTime\"><xs:maxInclusive value=\"2020-01-01T12:00:00Z\"/></xs:restriction>", "2020-01-01T13:00:00+00:30", false),
        // An indeterminate comparison (no timezone vs timezone ±14h) fails
        // the facet (Datatypes §3.3.8.4 order relation is partial).
        new ValCase("dateTime-indeterminate", VerBoth, "<xs:restriction base=\"xs:dateTime\"><xs:maxInclusive value=\"2020-01-01T12:00:00Z\"/></xs:restriction>", "2020-01-01T12:00:00", false),
            new ValCase("time-minExclusive", VerBoth, "<xs:restriction base=\"xs:time\"><xs:minExclusive value=\"10:00:00\"/></xs:restriction>", "10:00:01", true),
            new ValCase("gYear-maxExclusive", VerBoth, "<xs:restriction base=\"xs:gYear\"><xs:maxExclusive value=\"2000\"/></xs:restriction>", "1999", true),
            new ValCase("gYearMonth-bound-bad", VerBoth, "<xs:restriction base=\"xs:gYearMonth\"><xs:minInclusive value=\"2000-05\"/></xs:restriction>", "2000-04", false),
            new ValCase("duration-max", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:maxInclusive value=\"P1Y\"/></xs:restriction>", "P12M", true),
            new ValCase("duration-max-bad", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:maxInclusive value=\"P1Y\"/></xs:restriction>", "P13M", false),
        // Durations are partially ordered (Datatypes 3.3.6.1): P1M <> P28D to P31D
        new ValCase("duration-max-month-30d", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:maxInclusive value=\"P1M\"/></xs:restriction>", "P30D", false),
            new ValCase("duration-max-month-28d", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:maxInclusive value=\"P1M\"/></xs:restriction>", "P28D", false),
            new ValCase("duration-max-month-27d", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:maxInclusive value=\"P1M\"/></xs:restriction>", "P27D", true),
            new ValCase("duration-min-month-32d", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:minExclusive value=\"P1M\"/></xs:restriction>", "P32D", true),
            new ValCase("duration-min-month-31d", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:minExclusive value=\"P1M\"/></xs:restriction>", "P31D", false),
            new ValCase("duration-max-year-364d", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:maxExclusive value=\"P1Y\"/></xs:restriction>", "P364D", true),
            new ValCase("duration-max-year-365d", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:maxExclusive value=\"P1Y\"/></xs:restriction>", "P365D", false),
            new ValCase("duration-max-huge", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:maxInclusive value=\"P100000000000Y\"/></xs:restriction>", "P99999999999Y11M", true),
            new ValCase("duration-enum-month-30d", VerBoth, "<xs:restriction base=\"xs:duration\"><xs:enumeration value=\"P1M\"/></xs:restriction>", "P30D", false),
            new ValCase("dayTimeDuration-min", Ver11, "<xs:restriction base=\"xs:dayTimeDuration\"><xs:minInclusive value=\"PT1H\"/></xs:restriction>", "PT59M", false),
            new ValCase("explicitTimezone-required-bad", Ver11, "<xs:restriction base=\"xs:date\"><xs:explicitTimezone value=\"required\"/></xs:restriction>", "2020-01-01", false),
            new ValCase("explicitTimezone-required-ok", Ver11, "<xs:restriction base=\"xs:date\"><xs:explicitTimezone value=\"required\"/></xs:restriction>", "2020-01-01Z", true),
            new ValCase("explicitTimezone-prohibited-bad", Ver11, "<xs:restriction base=\"xs:time\"><xs:explicitTimezone value=\"prohibited\"/></xs:restriction>", "10:00:00+02:00", false),
            new ValCase("dateTimeStamp-needs-tz", Ver11, "<xs:restriction base=\"xs:dateTimeStamp\"/>", "2020-01-01T00:00:00", false),
            new ValCase("list-length-items", VerBoth, "<xs:restriction><xs:simpleType><xs:list itemType=\"xs:int\"/></xs:simpleType><xs:length value=\"2\"/></xs:restriction>", " 1   2 ", true),
            new ValCase("list-length-items-bad", VerBoth, "<xs:restriction><xs:simpleType><xs:list itemType=\"xs:int\"/></xs:simpleType><xs:length value=\"2\"/></xs:restriction>", "1 2 3", false),
            new ValCase("list-item-invalid", VerBoth, "<xs:list itemType=\"xs:int\"/>", "1 x", false),
            new ValCase("list-enumeration-whole-list", VerBoth, "<xs:restriction><xs:simpleType><xs:list itemType=\"xs:int\"/></xs:simpleType><xs:enumeration value=\"1 2\"/></xs:restriction>", "01 2", true),
            new ValCase("list-pattern-whole-string", VerBoth, "<xs:restriction><xs:simpleType><xs:list itemType=\"xs:int\"/></xs:simpleType><xs:pattern value=\"\\d( \\d)*\"/></xs:restriction>", "1 2", true),
            new ValCase("list-of-union", VerBoth, "<xs:list><xs:simpleType><xs:union memberTypes=\"xs:int xs:boolean\"/></xs:simpleType></xs:list>", "1 true 3", true),
            new ValCase("list-of-union-bad", VerBoth, "<xs:list><xs:simpleType><xs:union memberTypes=\"xs:int xs:boolean\"/></xs:simpleType></xs:list>", "1 maybe", false),
            new ValCase("union-member-match", VerBoth, "<xs:union memberTypes=\"xs:int xs:date\"/>", "2020-01-01", true),
            new ValCase("union-no-member", VerBoth, "<xs:union memberTypes=\"xs:int xs:date\"/>", "x", false),
            new ValCase("union-restricted-enum", VerBoth, "<xs:restriction><xs:simpleType><xs:union memberTypes=\"xs:int xs:date\"/></xs:simpleType><xs:enumeration value=\"1\"/><xs:enumeration value=\"2020-01-01\"/></xs:restriction>", "2020-01-01", true),
            new ValCase("union-restricted-enum-miss", VerBoth, "<xs:restriction><xs:simpleType><xs:union memberTypes=\"xs:int xs:date\"/></xs:simpleType><xs:enumeration value=\"1\"/></xs:restriction>", "2", false),
            new ValCase("union-of-list", VerBoth, "<xs:union><xs:simpleType><xs:list itemType=\"xs:int\"/></xs:simpleType><xs:simpleType><xs:restriction base=\"xs:string\"><xs:enumeration value=\"none\"/></xs:restriction></xs:simpleType></xs:union>", "1 2", true),
            new ValCase("assertion-on-simple-1.1", Ver11, "<xs:restriction base=\"xs:int\"><xs:assertion test=\"$value mod 2 = 0\"/></xs:restriction>", "4", true),
            new ValCase("assertion-on-simple-1.1-bad", Ver11, "<xs:restriction base=\"xs:int\"><xs:assertion test=\"$value mod 2 = 0\"/></xs:restriction>", "5", false),
            new ValCase("assertion-on-list-1.1", Ver11, "<xs:restriction><xs:simpleType><xs:list itemType=\"xs:int\"/></xs:simpleType><xs:assertion test=\"count($value) = 2\"/></xs:restriction>", "1 2", true),
    };

    [TestMethod]

    public void TestFacetConstraints()
    {
        Tally tally = XsdTestSupport.RunCases(Cases, null, true);
        tally.Finish("facet constraints");
        Assert.IsTrue(tally.wrong.Count == 0, JavaExtensions.JavaString(tally.wrong));
    }

    [TestMethod]

    public void TestFacetValidation()
    {
        List<string> wrong = new();
        int decided = 0;
        int undecided = 0;
        foreach (ValCase @case in ValueCases)
        {
            if (@case.Ver >= SkipBug)
                continue;
            foreach (var version in XsdTestSupport.VersionsOf(@case.Ver))
            {
                string schema = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">" +
                    "<xs:element name=\"v\" type=\"vt\"/><xs:simpleType name=\"vt\">" +
                    @case.Typ +
                                                              "</xs:simpleType></xs:schema>";
                Compiled compiled = XsdTestSupport.Compile(schema, null, version);
                string label = @case.Name + "/" + version.ID;
                if (compiled.Verdict == Verdict.Unsupported)
                {
                    undecided++;
                    continue;
                }
                if (compiled.Verdict != Verdict.Valid)
                {
                    wrong.Add(label + ": schema does not compile: " + compiled.Message);
                    continue;
                }
                XsdSimpleType? type = (XsdSimpleType)compiled.Schema!.types.Get(new XsdName("", "vt"))!;
                bool valid = true;
                try
                {
                    XsdSimpleTypeValidator.Validate(type!, @case.Value, version);
                }
                catch (XsdInvalidException)
                {
                    valid = false;
                }
                catch (XsdUnsupportedException)
                {
                    undecided++;
                    continue;
                }
                decided++;
                if (valid != @case.Valid)
                    wrong.Add(label + ": value '" + @case.Value + "' valid=" + valid + ", want " + @case.Valid);
            }
        }
        Console.WriteLine("facet validation: " + decided + " decided");
        Assert.IsTrue(wrong.Count == 0, JavaExtensions.JavaString(wrong));
        Assert.AreEqual(0, undecided, "undecided verdicts");
        Assert.IsTrue(decided > 100);
    }

    [TestMethod]

    public void TestAbsentType()
    {
        try
        {
            XsdSimpleTypeValidator.Validate(XsdSimpleType.Absent, "x", XsdVersion.V11);
            Assert.Fail("absent type must refuse every value");
        }
        catch (XsdInvalidException ex)
        {
            Assert.AreEqual("cvc-type", ex.Error.Code);
        }
    }
}
