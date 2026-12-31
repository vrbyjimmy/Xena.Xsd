// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The effective (post-derivation) attribute uses and attribute wildcard of a
/// complex type, see XsdSchema.effectiveAttrs(XsdComplexType).
/// </summary>
internal sealed record XsdEffectiveAttributes(List<XsdAttributeUse> Uses, XsdWildcard? Wildcard)
{}
