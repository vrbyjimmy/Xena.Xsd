// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using static Xena.Xsd.Tests.XsdTestSupport;

namespace Xena.Xsd.Tests;

/// <summary>
/// Shared helpers of the property tests that compile a simple type or a whole schema under XSD 1.0
/// and 1.1 and check values or instance documents against it.
/// </summary>
sealed class XsdPropertyTestHelper
{
    /// <summary>The schema start tag with the XSD namespace bound to <code>xs</code></summary>
    internal const string SchemaStart = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";
    /// <summary>The schema end tag</summary>
    internal const string SchemaEnd = "</xs:schema>";

    private static readonly XsdPropertyTestHelper Instance = new XsdPropertyTestHelper();

    private XsdPropertyTestHelper()
    {}

    /// <summary>
    /// Escape a string for an XML attribute value or text, keeping whitespace characters as character
    /// references so that neither attribute value normalisation nor line end handling changes them.
    /// </summary>
    internal static string? Escape(string s)
    {
        StringBuilder sb = new StringBuilder(s.Length + 8);
        foreach (var c in s.ToCharArray())
            switch (c)
            {
                case '&' : sb.Append("&amp;");
break;
                case '<' : sb.Append("&lt;");
break;
                case '>' : sb.Append("&gt;");
break;
                case '"' : sb.Append("&quot;");
break;
                case '\t' : sb.Append("&#9;");
break;
                case '\n' : sb.Append("&#10;");
break;
                case '\r' : sb.Append("&#13;");
break;
                default : sb.Append(c);
break;
            }
        return sb.ToString();
    }

    /// <summary>Compile a schema under one version.</summary>
    internal static XsdSchema? Compile(string schema, XsdVersion version)
    {
        Compiled compiled = XsdTestSupport.Compile(schema, null, version);
        Assert.AreNotEqual(Verdict.Unsupported, compiled.Verdict, compiled.Message);
        return compiled.Verdict == Verdict.Valid ? compiled.Schema : null;
    }

    /// <summary>Compile a schema under both versions, which must give the same verdict.</summary>
    internal static XsdSchema[]? CompileBoth(string schema)
    {
        XsdSchema? schema10 = Compile(schema, XsdVersion.V10);
        XsdSchema? schema11 = Compile(schema, XsdVersion.V11);
        Assert.AreEqual((schema10 != null), (schema11 != null), schema + " (1.0 vs 1.1)");
        if (schema10 == null)
            return null;
        return new XsdSchema[] { schema10!, schema11! };
    }

    /// <summary>
    /// Compile the simple type <code>t</code> restricting <code>xs:sBase</code> with the passed facets
    /// under one version.
    /// </summary>
    internal static XsdSimpleType? CompileRestriction(string @base, string facets, XsdVersion version)
    {
        string schemaText = SchemaStart +
            "<xs:simpleType name=\"t\"><xs:restriction base=\"xs:" +
            @base +
                                                      "\">" +
                                                          facets +
                                                          "</xs:restriction></xs:simpleType>" +
                                                          SchemaEnd;
        XsdSchema? schema = Compile(schemaText, version);
        return schema == null ? null : (XsdSimpleType)schema.types.Get(new XsdName("", "t"))!;
    }


    internal static XsdSimpleType GetType(XsdSchema schema)
    {
        return (XsdSimpleType)schema.types.Get(new XsdName("", "t"))!;
    }

    internal static bool IsValidValue(XsdSimpleType type, string raw, XsdVersion version)
    {
        try
        {
            XsdSimpleTypeValidator.Validate(type, raw, version);
            return true;
        }
        catch (XsdInvalidException)
        {
            return false;
        }
    }

    internal static bool IsValidInstance(XsdSchema schema, string instance)
    {
        Verdict verdict = XsdTestSupport.Validate(schema, instance);
        Assert.AreNotEqual(Verdict.Unsupported, verdict, instance);
        return verdict == Verdict.Valid;
    }
}
