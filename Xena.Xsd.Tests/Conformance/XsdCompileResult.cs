// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd.Tests.Conformance;

/// <summary>The result of compiling the schema of a test: the schema, or the verdict without one.</summary>
internal sealed record XsdCompileResult(XsdSchema? Schema, XsdVerdict Verdict);
