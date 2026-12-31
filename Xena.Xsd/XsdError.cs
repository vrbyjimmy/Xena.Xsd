// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>A single schema-compile or instance-validation error.</summary>
public sealed record XsdError(int Line, int Column, string Code, string Message, string Rule, string Path, string Kind, string Particle)
{
    /// <summary>Create an error without location.</summary>
    public static XsdError Of(string code, string message)
    {
        return new XsdError(0, 0, code, message, "", "", "", "");
    }

    /// <summary>Create a copy of this error with a location.</summary>
    public XsdError WithLocation(int line, int column)
    {
        return new XsdError(line, column, Code, Message, Rule, Path, Kind, Particle);
    }

    public override string ToString()
    {
        return Code.Length == 0 ? Message : Code + ": " + Message;
    }
}
