// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// One <code>xs:documentation</code> of an <code>xs:annotation</code>. Only kept
/// when the schema is compiled with documentation (see
/// XsdCompileOptions.isKeepDocumentation()).
/// </summary>
public sealed record XsdDocumentation(string Lang, string Source, string Text)
{}
