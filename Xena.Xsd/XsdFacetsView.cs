// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The effective constraining facets of a simple type (go-xslt
/// <code>Facets</code>): each one as declared by the nearest restriction step
/// that sets it. <code>null</code> means the facet is not set. Bounds are
/// lexical strings in the type's own lexical space.
/// </summary>
public sealed record XsdFacetsView(int? Length, int? MinLength, int? MaxLength, string? MinInclusive, string? MaxInclusive, string? MinExclusive, string? MaxExclusive, int? TotalDigits, int? FractionDigits, string WhiteSpace, List<List<string>> Patterns, string ExplicitTimezone)
{}
