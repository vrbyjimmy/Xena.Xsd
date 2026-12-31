// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>Options of a schema compile.</summary>
public sealed class XsdCompileOptions
{
    private bool keepDocumentation;
    private XsdFileAccess fileAccess = XsdFileAccess.LocalFiles;

    /// <summary>Create options with the default settings.</summary>
    public XsdCompileOptions()
    {}

    /// <summary>Check whether documentation is kept.</summary>
    public bool IsKeepDocumentation => this.keepDocumentation;

    /// <summary>Decide whether documentation is kept (see .isKeepDocumentation()).</summary>
    public XsdCompileOptions SetKeepDocumentation(bool keepDocumentation)
    {
        this.keepDocumentation = keepDocumentation;
        return this;
    }

    /// <summary>Get the file access rule.</summary>
    public XsdFileAccess FileAccess => this.fileAccess;

    /// <summary>Set the file access rule.</summary>
    public XsdCompileOptions SetFileAccess(XsdFileAccess fileAccess)
    {
        ValueEnforcer.NotNull(fileAccess, "FileAccess");
        this.fileAccess = fileAccess;
        return this;
    }
}
