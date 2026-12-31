// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// The validator could not decide: the schema or instance uses a construct that
/// is not implemented (go-xslt's <code>ErrUnsupported</code>). Callers treat it
/// as "no verdict", never as "invalid". Every
/// UnsupportedOperationException that escapes the implementation (a
/// phase stub, for example) is reported as this exception by the public entry
/// points.
/// </summary>
public class XsdUnsupportedException : NotSupportedException
{
    /// <summary>Create an exception with a message.</summary>
    public XsdUnsupportedException(string message)
        : base(message)
    {
    }

    /// <summary>Create an exception with a message and a cause.</summary>
    public XsdUnsupportedException(string message, Exception? cause)
        : base(message, cause)
    {
    }
}
