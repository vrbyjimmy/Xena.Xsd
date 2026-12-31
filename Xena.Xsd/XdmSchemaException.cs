// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>Thrown if a set of schema documents cannot be read or is not a valid schema.</summary>
public class XdmSchemaException : Exception
{
    /// <summary>Create an exception with a message and a cause.</summary>
    public XdmSchemaException(string message, Exception cause)
        : base(message, cause)
    {
    }
}
