// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// A schema processor. The one behind XdmSchemaSupport is the native validator of the module
/// <code>phoxtrot-xsd</code>, loaded by name and only if it is on the class path;
/// com.helger.phoxtrot.xdm.jaxp.JdkSchemaProvider is a limited one on the JDK's own
/// validator.
/// </summary>
public interface IXdmSchemaProvider
{
    /// <summary>Compile schema documents into a schema set.</summary>
    IXdmSchemaSet Compile(List<XdmSchemaSource> sources);

    /// <summary>
    /// Compile schema documents and control what the processor reads on its own. The sources passed
    /// here are trusted and read as given (a source without text from its system ID). The documents
    /// they reference (<code>xs:include</code>, <code>xs:import</code>, <code>xs:redefine</code>,
    /// <code>xs:override</code>) are read from local files only if allowed, and never from the
    /// network.
    /// 
    /// The default implementation fails closed: a provider that cannot restrict its reads refuses to
    /// compile non-empty sources without local file access.
    /// </summary>
      IXdmSchemaSet Compile(List<XdmSchemaSource> sources, bool readReferencedFiles)
    {
        if (!readReferencedFiles && !sources.IsEmpty)
            throw new XdmSchemaException("The schema processor " +
                GetType().SimpleName +
                " cannot compile without reading referenced documents", new NotSupportedException());
        return Compile(sources);
    }
}
