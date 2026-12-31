// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>A sequence, choice or all group (go-xslt <code>ModelGroupView</code>).</summary>
public sealed record XsdModelGroupView(XsdCompositor Compositor, List<XsdParticleView> Particles) :
                                                                IXsdTermView
{}
