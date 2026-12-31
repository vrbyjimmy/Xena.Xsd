// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>An attribute of a complex type (go-xslt <code>AttributeUseView</code>).</summary>
public sealed record XsdAttributeUseView(List<XsdDocumentation> Documentation, XsdAttributeDeclView Declaration, XsdName Name, XsdSimpleTypeView? Type, XsdUse Use, string? DefaultValue, string? FixedValue)
{}
