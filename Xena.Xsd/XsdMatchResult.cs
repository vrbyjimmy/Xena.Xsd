// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>The result of matching a child-element sequence against a content model.</summary>
public sealed record XsdMatchResult(bool Matched, bool Decided)
{}
