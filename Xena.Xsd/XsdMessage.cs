// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// One <code>msg:message</code> entry of an <code>xs:appinfo</code> (namespace
/// XsdConstants.NS_MESSAGES): a readable diagnostic for an assertion, an
/// element declaration or a model group. It only affects the wording of an
/// error, never the verdict.
/// </summary>
public sealed record XsdMessage(string Rule, string Lang, string Text, string On)
{}
