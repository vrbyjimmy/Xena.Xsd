// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>A term with occurrence bounds (go-xslt <code>ParticleView</code>).</summary>
public sealed record XsdParticleView(List<XsdDocumentation> Documentation, int MinOccurs, int MaxOccurs, IXsdTermView Term)
{}
