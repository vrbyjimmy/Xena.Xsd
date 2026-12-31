// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The result of XsdValidationOptions):
/// the validation result plus the governing type of every element and attribute
/// that was assessed.
/// </summary>
public sealed record XsdAssessment(XsdValidationResult Result, List<XsdNodeType> NodeTypes)
{}
