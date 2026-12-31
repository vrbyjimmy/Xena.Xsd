// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Context;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// A compiled set of schema documents: the schema component model (go-xslt
/// <code>Schema</code>). Compile with XsdCompileOptions)
/// or XsdCompileOptions), validate
/// instances with .validate(Path), .validateText(String) or,
/// already parsed, .validateNode(IXdmNode), and read the components through
/// .getView().
/// 
/// A compiled schema is immutable and may be shared between threads; the state
/// of one validation lives in the validation run, never here. Its maps and
/// components are filled after construction and are not guarded, so it must be
/// handed to other threads safely (a <code>final</code> or <code>volatile</code>
/// field, a concurrent collection, an executor or the start of the thread);
/// through a plain field another thread may see it incomplete.
/// </summary>
public sealed class XsdSchema
{
    internal readonly XsdVersion version;
    /// <summary>The directory of the entry document, <code>null</code> if unknown.</summary>
    internal readonly string baseDir;
    /// <summary>Checks every schema document read from disk.</summary>
    internal readonly XsdFileAccess fileAccess;
    /// <summary>The schema documents the compile was given (for hint merges); empty for the empty schema set.</summary>
    internal readonly List<XsdSchemaSource> sourceDocs = new();
    /// <summary>
    /// Every schema document the compile read from disk (includes, imports,
    /// redefines, overrides), by path, with its content key
    /// (XsdSchemaSource.getContentKey()). Written during compilation only;
    /// used to tell whether the schema location hints of an instance name only
    /// documents of the compiled set.
    /// </summary>
    internal Dictionary<string, string> loadedDocs = new();
    internal OrderedDictionary<XsdName, XsdElementDecl> elements = new();
    internal OrderedDictionary<XsdName, IXsdType> types = new();
    internal OrderedDictionary<XsdName, XsdAttributeDecl> attributes = new();
    /// <summary>Substitution groups: head to direct members.</summary>
    internal OrderedDictionary<XsdName, List<XsdElementDecl>> substMembers = new();
    /// <summary>Set at compile time when any xs:assert was parsed (XSD 1.1).</summary>
    internal bool hasAsserts;

    /// <summary>Create an empty component model; the compiler fills the maps afterwards.</summary>
    internal XsdSchema(XsdVersion version, string? baseDir, XsdFileAccess fileAccess)
    {
        this.version = version;
        this.baseDir = baseDir;
        this.fileAccess = fileAccess;
    }

    /// <summary>
    /// go-xslt <code>holdsDoc</code>: whether a schema document is one this schema
    /// was compiled from. The compiler passes over a further document it has met
    /// before, by its content, so adding such a document gives the same schema
    /// again. The empty schema set is the exception: there a hinted document
    /// becomes the entry document.
    /// </summary>
    internal bool IsCompiledDocument(string contentKey)
    {
        if (this.sourceDocs.IsEmpty)
            return false;
        foreach (var source in this.sourceDocs)
            if (source.ContentKey .Equals(contentKey))
                return true;
        return this.loadedDocs.ContainsValue(contentKey);
    }


    private static XsdModelGroup? AllGroupOf(XsdParticle? particle)
    {
        if (particle == null || particle.max != 1)
            return null;
        if (particle.term is XsdModelGroup mg && mg.compositor == XsdCompositor.All)
            return mg;
        return null;
    }

    /// <summary>
    /// One extension step of the effective content model (XSD 1.1 Structures
    /// 3.4.2.3.3, clause 4.2): without a base particle the type's own particle
    /// is the result, without an own particle the base particle. Under XSD 1.1,
    /// when both are <code>xs:all</code> groups (see ._allGroupOf), the
    /// result is one new all group with the base members followed by the own
    /// members, whose <code>minOccurs</code> is that of the own particle (clause
    /// 4.2.3.2) and whose <code>maxOccurs</code> is 1.
    /// Otherwise the result is a new <code>sequence</code> particle (1..1) of
    /// the base particle followed by the own particle. Neither input is
    /// modified.
    /// </summary>
    private XsdParticle? CombineExtension(XsdComplexType ct, XsdParticle? baseParticle)
    {
        if (baseParticle == null)
            return ct.particle;
        if (ct.particle == null)
            return baseParticle;
        if (IsXsd11)
        {
            // XSD 1.1: extending an xs:all with an xs:all yields one all group
            // holding the members of both
            XsdModelGroup bg = AllGroupOf(baseParticle);
            XsdModelGroup eg = AllGroupOf(ct.particle);
            if (bg != null && eg != null)
            {
                // Clause 4.2.3.2: the min occurs of the effective content (cos-ct-extends
                // demands the base's be equal anyway)
                int min = ct.particle.min;
                XsdModelGroup merged = new XsdModelGroup(XsdCompositor.All);
                merged.particles.AddAll(bg.particles);
                merged.particles.AddAll(eg.particles);
                return new XsdParticle(min, 1, merged);
            }
        }
        XsdModelGroup seq = new XsdModelGroup(XsdCompositor.Sequence);
        seq.particles.Add(baseParticle);
        seq.particles.Add(ct.particle);
        return new XsdParticle(1, 1, seq);
    }

    /// <summary>
    /// One derivation step of the effective attribute uses: the base uses whose
    /// name is not used by an own use (prohibited or not), in base order,
    /// followed by the own uses that are not prohibited. So an own use replaces
    /// the inherited one of the same name, and an own prohibited use removes it.
    /// </summary>
    private static List<XsdAttributeUse> MergeAttrs(List<XsdAttributeUse> @base, List<XsdAttributeUse> own)
    {
        List<XsdAttributeUse> ret = new(@base.Count + own.Count);
        HashSet<XsdName> skip = new();
        foreach (var use in own)
            skip.Add(use.decl.name);
        foreach (var use in @base)
            if (!skip.Contains(use.decl.name))
                ret.Add(use);
        foreach (var use in own)
            if (!use.prohibited)
                ret.Add(use);
        return ret;
    }

    /// <summary>
    /// Walk the derivation chain from the type towards its bases for the
    /// nearest open content. A type with its own open content of mode "none"
    /// ends the walk with <code>null</code> if it is a restriction, and is
    /// passed over if it is an extension. A type with another own open content
    /// returns it; if it is an extension of a complex type whose effective open
    /// content (computed recursively) also has a wildcard, a new open content
    /// of the own mode is returned whose wildcard is the union of the own and
    /// the base wildcard (with the own <code>processContents</code>). A
    /// restriction without own open content has none; an extension without it
    /// continues with its base. A cyclic chain or a recursion deeper than 64
    /// gives <code>null</code>.
    /// </summary>
    private XsdOpenContent? EffectiveOpenContentImpl(XsdComplexType ct, int depth)
    {
        if (depth > 64)
            return null;
        HashSet<XsdComplexType> seen = new();
        XsdComplexType cur = ct;
        while (cur != null && !seen.Contains(cur))
        {
            seen.Add(cur);
            if (cur.openContent != null)
            {
                if (XsdOpenContent.ModeNone.Equals(cur.openContent.mode))
                {
                    // On an extension step mode="none" adds nothing of its own; on a
                    // restriction it shuts open content off
                    if (!XsdDerivation.Extension.Equals(cur.derivation))
                        return null;
                }
                else
                {
                    XsdOpenContent oc = cur.openContent;
                    if (XsdDerivation.Extension.Equals(cur.derivation) &&
                        cur.baseType is XsdComplexType @base)
                    {
                        // An extension's own open content unions with the base's
                        XsdOpenContent baseEff = EffectiveOpenContentImpl(@base, depth + 1);
                        if (baseEff != null && baseEff.wildcard != null && oc.wildcard != null)
                        {
                            XsdWildcard union = new XsdWildcard();
                            union.process = oc.wildcard.process;
                            union.parts.Add(oc.wildcard);
                            union.parts.Add(baseEff.wildcard);
                            return new XsdOpenContent(oc.mode, union);
                        }
                    }
                    return oc;
                }
            }
            // A restriction without its own xs:openContent has none
            if (XsdDerivation.Restriction.Equals(cur.derivation))
                return null;
            cur = cur.baseType is XsdComplexType @base ? @base : null;
        }
        return null;
    }


    private static string DescribeUnsupported(NotSupportedException ex)
    {
        StackTraceElement[] trace = ex.StackTrace;
        string where = trace.Length == 0 ? "" : " (" + trace[0].ClassName .Replace("com.helger.phoxtrot.xsd.", "") + "." + trace[0].MethodName + ")";
        return "Not supported: " + ex.Message + where;
    }

    /// <summary>
    /// The one place where missing functionality becomes "no verdict" (go-xslt's
    /// <code>ErrUnsupported</code> discipline): every
    /// UnsupportedOperationException that escapes the implementation - a
    /// phase stub or an explicit XsdUnsupportedException - leaves the
    /// public API as XsdUnsupportedException. Nothing else catches it.
    /// 
    /// A StackOverflowError becomes "no verdict" as well: the nesting
    /// limits of the compiler (XsdCompiler.MAX_NESTING) and the
    /// validator keep a crafted schema or instance from going deeper, but how
    /// much stack a nesting level takes depends on the JVM and the platform, so
    /// on a thread with a small stack the limit may not be reachable.
    /// </summary>
    private static T NoVerdictOnMissingFunctionality<T>(Func<T> action)
    {
        try
        {
            return action.Get();
        }
        catch (XsdUnsupportedException ex)
        {
            throw ex;
        }
        catch (NotSupportedException ex)
        {
            throw new XsdUnsupportedException(DescribeUnsupported(ex), ex);
        }
        catch (InsufficientExecutionStackException ex)
        {
            throw new XsdUnsupportedException("Not supported: the input is nested deeper than the stack of the calling thread allows", ex);
        }
    }

    /// <summary>Get the XSD version of the schema.</summary>
    public XsdVersion Version => this.version;

    /// <summary>Get the directory of the entry schema document.</summary>
    public string? BaseDir => this.baseDir;

    /// <summary>Get the file access rule.</summary>
    public XsdFileAccess FileAccess => this.fileAccess;

    internal bool IsXsd11 => this.version == XsdVersion.V11;

    /// <summary>
    /// The effective content model of a complex type: an extension prepends the
    /// base's effective particle (go-xslt <code>effectiveParticle</code>). A new
    /// wrapper particle is created per call for an extension.
    /// </summary>
    internal XsdParticle? EffectiveParticle(XsdComplexType ct)
    {
        // Iterative form of go-xslt's recursion over the extension chain
        List<XsdComplexType> chain = new();
        HashSet<XsdComplexType> seen = new();
        XsdComplexType cur = ct;
        while (XsdDerivation.Extension.Equals(cur.derivation) && !seen.Contains(cur))
        {
            seen.Add(cur);
            if (!(cur.baseType is XsdComplexType @base))
                break;
            chain.Add(cur);
            cur = @base;
        }
        XsdParticle ret = cur.particle;
        for (int i = chain.Count - 1; i >= 0; i--)
            ret = CombineExtension(chain.Get(i), ret);
        return ret;
    }

    /// <summary>
    /// The effective attribute uses and wildcard of a complex type (go-xslt
    /// <code>effectiveAttrs</code>): own uses overlay the base's by name, a
    /// prohibited use removes the inherited one; an extension's wildcard is the
    /// union with the base's, a restriction has only its own.
    /// </summary>
    internal XsdEffectiveAttributes EffectiveAttrs(XsdComplexType ct)
    {
        List<XsdComplexType> chain = new();
        HashSet<XsdComplexType> seen = new();
        XsdComplexType cur = ct;
        while (cur.baseType is XsdComplexType @base &&
            !cur.derivation.IsEmpty &&
            !seen.Contains(cur))
        {
            seen.Add(cur);
            chain.Add(cur);
            cur = @base;
        }
        List<XsdAttributeUse> uses = cur.attrUses;
        XsdWildcard wc = cur.attrWildcard;
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            XsdComplexType step = chain.Get(i);
            List<XsdAttributeUse> merged = MergeAttrs(uses, step.attrUses);
            XsdWildcard stepWC = step.attrWildcard;
            bool extension = XsdDerivation.Extension.Equals(step.derivation);
            if (stepWC == null)
            {
                // A restriction without its own anyAttribute has no attribute
                // wildcard; only an extension inherits
                if (extension)
                    stepWC = wc;
            }
            else
                if (wc != null && extension)
                {
                    // Attribute Wildcard Union
                    XsdWildcard union = new XsdWildcard();
                    union.process = stepWC.process;
                    union.parts.Add(stepWC);
                    union.parts.Add(wc);
                    stepWC = union;
                }
            uses = merged;
            wc = stepWC;
        }
        return new XsdEffectiveAttributes(uses, wc);
    }

    /// <summary>
    /// The nearest {open content} of the derivation chain (XSD 1.1, go-xslt
    /// <code>effectiveOpenContent</code>); an explicit mode "none" shadows an
    /// inherited one.
    /// </summary>
    internal XsdOpenContent? EffectiveOpenContent(XsdComplexType ct)
    {
        return EffectiveOpenContentImpl(ct, 0);
    }

    /// <summary>
    /// go-xslt <code>substitutionAllowed</code>: whether a member may stand in
    /// for a head in a content model. The head's {disallowed substitutions} - its
    /// own block plus the block of its declared type - bars substitution outright
    /// when it contains "substitution", and otherwise bars a member whose type
    /// reaches the head's type through a blocked derivation method.
    /// </summary>
    internal bool SubstitutionAllowed(XsdElementDecl head, XsdElementDecl member)
    {
        HashSet<string> blocked = new(head.blocked);
        if (head.type is XsdComplexType ht)
            blocked.AddAll(ht.block);
        if (blocked.IsEmpty)
            return true;
        if (blocked.Contains(XsdDerivation.Substitution))
            return false;
        if (head.type == null || member.type == null || member.type == head.type)
            return true;
        foreach (var method in XsdDerivation.DerivationMethodsTo(member.type, head.type))
            if (blocked.Contains(method))
                return false;
        return true;
    }

    /// <summary>
    /// go-xslt <code>matchesElementName</code>: whether an instance element named
    /// <code>aName</code> is governed by the declaration, directly or through its
    /// substitution group (which expands only from the global declaration).
    /// </summary>
    internal bool MatchesElementName(XsdElementDecl decl, XsdName name)
    {
        if (name.Equals(decl.name) && !decl.@abstract)
            return true;
        if (this.elements.Get(decl.name) != decl)
            return false;
        HashSet<XsdName> seen = new();
        List<XsdName> stack = new();
        stack.Add(decl.name);
        while (stack.IsNotEmpty)
        {
            XsdName head = stack.RemoveLast();
            List<XsdElementDecl> members = this.substMembers.Get(head);
            if (members == null)
                continue;
            foreach (var member in members)
            {
                if (seen.Contains(member.name))
                    continue;
                seen.Add(member.name);
                if (member.name.Equals(name) && !member.@abstract && SubstitutionAllowed(decl, member))
                    return true;
                stack.Add(member.name);
            }
        }
        return false;
    }

    /// <summary>
    /// go-xslt <code>contentDecls</code>: the element declarations of a content
    /// model by name (a UPA-conforming model binds each name to one
    /// declaration; a later particle wins). Iterative.
    /// </summary>
    internal static void ContentDecls(XsdParticle? particle, Dictionary<XsdName, XsdElementDecl> @out)
    {
        if (particle == null)
            return;
        List<XsdParticle> stack = new();
        stack.Add(particle);
        while (stack.IsNotEmpty)
        {
            XsdParticle p = stack.RemoveLast();
            if (p.term is XsdElementDecl decl)
                @out.Put(decl.name, decl);
            else
                if (p.term is XsdModelGroup mg)
                    for (int i = mg.particles.Count - 1; i >= 0; i--)
                        stack.Add(mg.particles.Get(i));
        }
    }


    internal List<XsdElementDecl> SubstMembersOf(XsdName head)
    {
        List<XsdElementDecl> ret = this.substMembers.Get(head);
        return ret == null ? new() : ret;
    }

    /// <summary>Get the component model of this schema.</summary>
    public XsdSchemaView View => new XsdSchemaView(this);

    /// <summary>
    /// Compile schema documents (go-xslt <code>Compile</code>). The first document
    /// is the entry document; every other one contributes its components too. No
    /// documents at all is the schema of the built-in components only: an
    /// instance validated against it is assessed by its own
    /// <code>xsi:schemaLocation</code> hints and <code>xsi:type</code>.
    /// </summary>
    public static XsdSchema Compile(List<XsdSchemaSource> sources, XsdVersion version, XsdCompileOptions? options)
    {
        ValueEnforcer.NotNull(sources, "Sources");
        ValueEnforcer.NotNull(version, "Version");
        XsdCompileOptions realOptions = options != null ? options : new XsdCompileOptions();
        return NoVerdictOnMissingFunctionality(() => new XsdCompiler(version, realOptions).Compile(sources));
    }

    /// <summary>Compile schema document files.</summary>
    public static XsdSchema CompileFiles(List<string> files, XsdVersion version, XsdCompileOptions? options)
    {
        ValueEnforcer.NotNull(files, "Files");
        List<XsdSchemaSource> sources = new();
        foreach (var file in files)
            sources.Add(XsdSchemaSource.OfFile(file));
        return Compile(sources, version, options);
    }

    /// <summary>
    /// Assess the schema-validity of an instance document, strictly from its
    /// document element (go-xslt <code>Schema.Validate</code>). All errors are
    /// reported, in document order.
    /// </summary>
    public XsdValidationResult Validate(string instance)
    {
        return Validate(instance, new XsdValidationOptions());
    }

    /// <summary>
    /// Assess the schema-validity of an instance document (go-xslt
    /// <code>Schema.ValidateOpts</code>). XsdValidationResult.errors()
    /// lists every error found, in document order, up to
    /// XsdValidationOptions.getMaxErrors().
    /// </summary>
    public XsdValidationResult Validate(string instance, XsdValidationOptions options)
    {
        ValueEnforcer.NotNull(instance, "Instance");
        ValueEnforcer.NotNull(options, "Options");
        return NoVerdictOnMissingFunctionality(() => XsdInstanceValidator.Validate(this, instance, options));
    }

    /// <summary>
    /// Assess the schema-validity of instance document text (go-xslt
    /// <code>Schema.Validate</code>). All errors are reported, in document order.
    /// </summary>
    public XsdValidationResult ValidateText(string instance)
    {
        return ValidateText(instance, new XsdValidationOptions());
    }

    /// <summary>
    /// Assess the schema-validity of instance document text (go-xslt
    /// <code>Schema.ValidateOpts</code>).
    /// </summary>
    public XsdValidationResult ValidateText(string instance, XsdValidationOptions options)
    {
        ValueEnforcer.NotNull(instance, "Instance");
        ValueEnforcer.NotNull(options, "Options");
        return NoVerdictOnMissingFunctionality(() => XsdInstanceValidator.ValidateText(this, instance, options));
    }

    /// <summary>Assess the schema-validity of a parsed instance with the default options.</summary>
    public XsdValidationResult ValidateNode(IXdmNode instance)
    {
        return ValidateNode(instance, new XsdValidationOptions());
    }

    /// <summary>
    /// Assess the schema-validity of a parsed instance, so that a document parsed
    /// once can be validated against several schemas (and used for other
    /// processing) without parsing it again.
    /// 
    /// The node is either a document node, validated from its document element
    /// as XsdValidationOptions) validates its text,
    /// or an element, which is the validation root (its ancestors are not
    /// assessed, error paths start at the root of its tree). A tree parsed from a
    /// text gives the result of that text: the same verdict and errors, with
    /// their lines and columns if the tree was parsed with locations
    /// (<code>XdmParser.setRecordLocations (true)</code>), else with line and
    /// column 0 and in the order in which they were found (errors are sorted by
    /// their position, which such a tree does not have). Unparsed entities (<code>xs:ENTITY</code>) are those of the
    /// document node. The schema location hints of the root are followed only
    /// with XsdValidationOptions.isFollowSchemaLocationHints(); without a
    /// base directory of the schema they resolve against the directory of the
    /// base URI of the root, if that is a <code>file:</code> URI.
    /// 
    /// The tree is only read, so one parsed document can be validated against
    /// several schemas, also from several threads at once. A tree that is not
    /// numbered in document order (IXdmNode.isDocumentOrderAssigned():
    /// built with the <code>create*</code> factories or changed after it was
    /// built) is validated as a numbered copy, which costs a copy of the tree;
    /// trees of <code>XdmParser</code>, <code>XdmTreeBuilder</code> and
    /// <code>DomToXdm</code> are numbered.
    /// </summary>
    public XsdValidationResult ValidateNode(IXdmNode instance, XsdValidationOptions options)
    {
        ValueEnforcer.NotNull(instance, "Instance");
        ValueEnforcer.NotNull(options, "Options");
        return NoVerdictOnMissingFunctionality(() => XsdInstanceValidator.ValidateNode(this, instance, options));
    }

    /// <summary>
    /// Assess instance document text like
    /// XsdValidationOptions) and also report the
    /// governing type definition of every element and attribute: the type the
    /// validator actually assessed it against, after <code>xsi:type</code>,
    /// conditional type assignment, substitution groups and wildcards. A tool can
    /// use it to learn the facets, enumerations or content model that apply to a
    /// node of a concrete instance.
    /// </summary>
    public XsdAssessment AssessText(string instance, XsdValidationOptions options)
    {
        ValueEnforcer.NotNull(instance, "Instance");
        ValueEnforcer.NotNull(options, "Options");
        return NoVerdictOnMissingFunctionality(() => XsdInstanceValidator.AssessText(this, instance, options));
    }

    /// <summary>
    /// Assess a parsed instance like
    /// XsdValidationOptions) and also report the
    /// governing type definition of every element and attribute below the
    /// validation root, as XsdValidationOptions)
    /// does. The element positions of XsdNodeType.elementPath() are
    /// counted from the root of the tree of the node (the document element, or a
    /// parentless element, is <code>[0]</code>), also for an element below the
    /// document element, so they are the positions of the nodes in the given
    /// tree.
    /// 
    /// The node is either a document node, validated from its document element
    /// as XsdValidationOptions) validates its text,
    /// or an element, which is the validation root (its ancestors are not
    /// assessed, error paths start at the root of its tree). A tree parsed from a
    /// text gives the result of that text: the same verdict and errors, with
    /// their lines and columns if the tree was parsed with locations
    /// (<code>XdmParser.setRecordLocations (true)</code>), else with line and
    /// column 0 and in the order in which they were found (errors are sorted by
    /// their position, which such a tree does not have). Unparsed entities (<code>xs:ENTITY</code>) are those of the
    /// document node. The schema location hints of the root are followed only
    /// with XsdValidationOptions.isFollowSchemaLocationHints(); without a
    /// base directory of the schema they resolve against the directory of the
    /// base URI of the root, if that is a <code>file:</code> URI.
    /// 
    /// The tree is only read, so one parsed document can be validated against
    /// several schemas, also from several threads at once. A tree that is not
    /// numbered in document order (IXdmNode.isDocumentOrderAssigned():
    /// built with the <code>create*</code> factories or changed after it was
    /// built) is validated as a numbered copy, which costs a copy of the tree;
    /// trees of <code>XdmParser</code>, <code>XdmTreeBuilder</code> and
    /// <code>DomToXdm</code> are numbered.
    /// </summary>
    public XsdAssessment AssessNode(IXdmNode instance, XsdValidationOptions options)
    {
        ValueEnforcer.NotNull(instance, "Instance");
        ValueEnforcer.NotNull(options, "Options");
        return NoVerdictOnMissingFunctionality(() => XsdInstanceValidator.AssessNode(this, instance, options));
    }

    /// <summary>
    /// The validation of .validateText(String) that stops at the first
    /// error, as the in-place validation of the bridge does: the verdict and the
    /// first error are the ones the collecting validation is compared against.
    /// </summary>
    internal XsdValidationResult ValidateTextFirstError(string instance)
    {
        return NoVerdictOnMissingFunctionality(() => XsdInstanceValidator.ValidateText(this, instance, null));
    }

    public override string ToString()
    {
        return "XsdSchema[" +
            this.version.ID +
            ", " +
            this.elements.Count +
            " elements, " +
            this.types.Count +
            " types, " +
            this.attributes.Count +
            " attributes]";
    }
}
