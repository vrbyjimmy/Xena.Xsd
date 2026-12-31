// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// A genuine "invalid" verdict: the schema set is in error, or the instance is
/// not schema-valid. Distinct from XsdUnsupportedException, which means
/// the validator could not decide.
/// </summary>
public class XsdInvalidException : Exception
{
    private readonly XsdError error;
    /// <summary>The candidate msg:message entries of the error (choice by language is made when results are built).</summary>
    private readonly List<XsdMessage> messages;

    /// <summary>Create an exception for an error.</summary>
    public XsdInvalidException(XsdError error)
        : this(error, new())
    {
    }

    /// <summary>
    /// The exception message is the error's XsdError.toString() form
    /// (<code>code: message</code>, or the message alone without a code).
    /// </summary>
    internal XsdInvalidException(XsdError error, List<XsdMessage> messages)
        : base(ValueEnforcer.NotNull(error, "Error").ToString())
    {
        this.error = error;
        this.messages = messages;
    }


    internal List<XsdMessage> Messages => this.messages;

    /// <summary>Get the error of this exception.</summary>
    public XsdError Error => this.error;

    /// <summary>Create an exception for an error without location.</summary>
    public static XsdInvalidException Invalid(string code, string message)
    {
        return new XsdInvalidException(XsdError.Of(code, message));
    }
}
