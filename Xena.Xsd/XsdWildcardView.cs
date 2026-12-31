// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>An xs:any or xs:anyAttribute (go-xslt <code>WildcardView</code>).</summary>
public sealed record XsdWildcardView(string Mode, List<string> Namespaces, string ProcessContents) :
                                                            IXsdTermView
{}
