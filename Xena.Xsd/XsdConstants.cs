// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>Namespace URIs and other constants of the XSD validator.</summary>
public sealed class XsdConstants
{
    /// <summary>The XML Schema namespace.</summary>
    public const string NsXs = "http://www.w3.org/2001/XMLSchema";
    /// <summary>The XML Schema instance namespace.</summary>
    public const string NsXsi = "http://www.w3.org/2001/XMLSchema-instance";
    /// <summary>The XLink namespace.</summary>
    public const string NsXlink = "http://www.w3.org/1999/xlink";
    /// <summary>The XML namespace.</summary>
    public const string NsXml = "http://www.w3.org/XML/1998/namespace";
    /// <summary>
    /// The XSD versioning namespace: <code>vc:minVersion</code> and friends mark
    /// schema elements for conditional inclusion.
    /// </summary>
    public const string NsVc = "http://www.w3.org/2007/XMLSchema-versioning";
    /// <summary>
    /// The namespace of the <code>msg:message</code> convention for readable
    /// diagnostics in <code>xs:appinfo</code>. It is phoxtrot's own; the
    /// namespace go-xslt uses for the same convention is not recognised.
    /// </summary>
    public const string NsMessages = "urn:fdc:helger.com:phoxtrot:xsd:messages";
    /// <summary>The maximum occurrence of <code>maxOccurs="unbounded"</code>.</summary>
    public const int Unbounded = -1;

    private static readonly XsdConstants Instance = new XsdConstants();

    private XsdConstants()
    {}
}
