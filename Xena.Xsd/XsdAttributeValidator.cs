// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Value;
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Attribute assessment of an element against a complex type (go-xslt
/// <code>attributes.go</code>). The attributes are checked against the
/// effective attribute uses and the attribute wildcard of the type.
/// 
/// A run that collects all errors reports every missing required attribute,
/// with the wording of the appinfo messages; otherwise the first error ends the
/// check.
/// </summary>
sealed class XsdAttributeValidator
{
    /// <summary>Up to this many uses a linear scan and a bit set replace the two maps.</summary>
    private const int IndexLinearMax = 64;

    private static readonly XsdAttributeValidator Instance = new XsdAttributeValidator();

    private XsdAttributeValidator()
    {}

    /// <summary>
    /// Answers the two questions validateAttributes asks about an element's
    /// attribute uses - which use a name denotes (the last one of that name, as
    /// a map filled in order would hold) and whether an attribute of a use's
    /// name was present (go-xslt <code>attrUseIndex</code>).
    /// </summary>
    private sealed class AttrUseIndex
    {
        private readonly List<XsdAttributeUse> uses;
        private long seen;
        private Dictionary<XsdName, XsdAttributeUse>? byName;
        private readonly HashSet<XsdName>? seenSet;

        /// <summary>
        /// Up to <code>INDEX_LINEAR_MAX</code> uses are searched linearly and presence
        /// is kept as one bit per use position; above that a name map and a name
        /// set are built once.
        /// </summary>
        internal AttrUseIndex(List<XsdAttributeUse> uses)
        {
            this.uses = uses;
            if (uses.Count > IndexLinearMax)
            {
                this.byName = new();
                foreach (var use in uses)
                    this.byName[use.decl!.name] = use;
                this.seenSet = new();
            }
            else
            {
                this.byName = null;
                this.seenSet = null;
            }
        }


        internal XsdAttributeUse? Lookup(XsdName name)
        {
            if (this.byName != null)
                return this.byName.GetValueOrDefault(name);
            for (int i = this.uses.Count - 1; i >= 0; i--)
                if (this.uses[i].decl!.name.Equals(name))
                    return this.uses[i];
            return null;
        }

        /// <summary>
        /// Record that an attribute of the given name occurred on the element. In
        /// the linear mode every use of that name gets its bit set; a name no use
        /// declares leaves no trace.
        /// </summary>
        internal void MarkPresent(XsdName name)
        {
            if (this.seenSet != null)
            {
                this.seenSet.Add(name);
                return;
            }
            for (int i = 0; i < this.uses.Count; i++)
                if (this.uses[i].decl!.name.Equals(name))
                    this.seen |= 1L << i;
        }

        internal bool IsPresentAt(int index, XsdName name)
        {
            if (this.seenSet != null)
                return this.seenSet.Contains(name);
            // markPresent sets the bit of every use with the name
            return (this.seen & 1L << index) != 0;
        }
    }


    private static List<XsdMessage> MissingMessages(List<XsdMessage> candidates)
    {
        List<XsdMessage> ret = new();
        foreach (var msg in candidates)
            if (msg.On.Length == 0 || "missing".Equals(msg.On))
                ret.Add(msg);
        return ret;
    }

    /// <summary>
    /// The attributes that need neither an attribute use nor a wildcard: the four
    /// <code>xsi</code> attributes of cvc-complex-type.3 (1.0) and
    /// cvc-complex-type.3.2 (1.1), which cvc-type.3.1.1 also allows on a
    /// simple-typed element. No <code>xml:*</code> attribute is exempt: an
    /// undeclared <code>xml:lang</code> needs an attribute use (usually
    /// <code>ref="xml:lang"</code>) or an admitting wildcard, as does an
    /// <code>xsi</code> attribute of another local name.
    /// </summary>
    internal static bool IsExemptAttribute(string? namespaceURI, string localName)
    {
        if (!XsdConstants.NsXsi.Equals(namespaceURI))
            return false;
        return (localName) switch
        {
            "type" or "nil" or "schemaLocation" or "noNamespaceSchemaLocation" => true,
                _ => false,
        };
    }

    /// <summary>
    /// go-xslt <code>validateAttributes</code>: check an element's attributes
    /// against a complex type's (effective) attribute uses and attribute
    /// wildcard.
    /// 
    /// Each attribute is matched to the last use of its name. A prohibited use
    /// counts as no use. Without a use, one of the four <code>xsi</code>
    /// attributes of String) is always
    /// allowed; anything else, <code>xml:*</code> attributes included, must match
    /// the attribute wildcard (cvc-complex-type.3.2.2). A skip wildcard accepts it unchecked, a lax or
    /// strict one assesses it against the global attribute declaration of that
    /// name; a missing declaration is cvc-assess-attr for a strict wildcard
    /// and ignored for a lax one. An attribute with a use is validated against
    /// the declared type and, with a fixed value, compared to it in the type's
    /// value space (cvc-attribute.4). Validated attributes register their ID
    /// and IDREF values and their type annotation with the run; under 1.0 a
    /// second ID-typed attribute is cvc-complex-type.5.1.
    /// 
    /// Afterwards every required use without its attribute is reported as
    /// cvc-complex-type.4 through XsdInstanceValidator.soft (so all of
    /// them are collected), with the <code>msg:message</code> entries for
    /// <code>on="missing"</code> of the use or else of its declaration. An
    /// absent attribute whose use has a default (else a fixed) value
    /// contributes that value: its ID/IDREF values are noted and the run
    /// records it as a defaulted attribute.
    /// </summary>
    internal static void ValidateAttributes(XsdValidationRun run, XsdComplexType type, IXdmNode element)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdEffectiveAttributes eff = run.Schema.EffectiveAttrs(type);
        List<XsdAttributeUse> uses = eff.Uses;
        int attrs = element.AttributeCount;
        // Fast path: no attribute to check and no use that could be missing or
        // supply a value, so both loops below would be empty
        if (attrs == 0 && uses.Count == 0)
            return;
        XsdWildcard? wc = eff.Wildcard;
        AttrUseIndex index = new AttrUseIndex(uses);
        int iDCount = 0;
        for (int attrCount = 0; attrCount < attrs; attrCount++)
        {
            IXdmNode attr = element.GetAttributeAtIndex(attrCount);
            XsdName name = XsdName.Of(attr.Name!);
            string? value = attr.Value;
            XsdAttributeUse? use = index.Lookup(name);
            // xsi:type, xsi:nil, xsi:schemaLocation and xsi:noNamespaceSchemaLocation
            // are always permitted, but when one is explicitly declared (e.g.
            // ref="xsi:type" with a fixed value) it must still be validated and
            // counted present - so only skip one that is not declared. Any other
            // xsi:* or xml:* attribute needs a use or the wildcard, under 1.0 and
            // 1.1 (cvc-complex-type.3.2 / 3.2.2)
            if (use == null && IsExemptAttribute(name.Space, name.Local))
                continue;
            // A prohibited attribute use denotes absence, not an active ban: the
            // attribute is simply not a named? use, so it must instead be permitted
            // by the attribute wildcard (XSD 1.0 cvc-complex-type.3.2)
            if (use != null && use.prohibited)
                use = null;
            if (use == null)
            {
                if (wc == null || !wc.Matches(name))
                    throw XsdCompiler.Invalid("cvc-complex-type.3.2.2", "attribute " + name + " is not allowed");
                // Permitted by the wildcard - but a strict/lax wildcard still has the
                // attribute assessed against its global declaration, which is how an
                // ID arriving through xs:anyAttribute gets counted and bound
                if (XsdWildcard.ProcessSkip.Equals(wc.process))
                    continue;
                XsdAttributeDecl? global = run.Schema.attributes.Get(name);
                if (global == null)
                {
                    // A strict wildcard demands assessment, but only where we actually
                    // hold components for the namespace: matching one we never loaded a
                    // schema for is routine and must not be an error
                    if (XsdWildcard.ProcessStrict.Equals(wc.process))
                        throw XsdCompiler.Invalid("cvc-assess-attr", "attribute " + name + " has no declaration to assess it against");
                    continue;
                }
                if (global.type != null)
                {
                    XsdSimpleTypeValidator.ValidateIn(global.type, value!, attr, run.Schema.Version);
                    run.NoteIDValues(global.type, value!, element, attr);
                    run.AnnotateAssertType(attr, global.type);
                    run.NoteNodeType(attr, global.type); // wildcard-assessed: the global declaration governs
                    // XSD 1.0 permits at most one ID-typed attribute per element; 1.1
                    // dropped the restriction (see noteIDValues, where one element may
                    // bind several ID values)
                    if (!run.IsXsd11 && global.type.ResolvePrim() == AtomicType.Id && ++iDCount > 1)
                        throw XsdCompiler.Invalid("cvc-complex-type.5.1", "an element may carry at most one ID-typed attribute");
                }
                continue;
            }
            index.MarkPresent(name);
            XsdSimpleType declType = use.decl!.type;
            if (declType != null)
            {
                XsdSimpleTypeValidator.ValidateIn(declType, value!, attr, run.Schema.Version);
                run.NoteIDValues(declType, value!, element, attr);
                run.AnnotateAssertType(attr, declType);
                run.NoteNodeType(attr, declType); // a named attribute use governs
                    if (!run.IsXsd11 && declType.ResolvePrim() == AtomicType.Id && ++iDCount > 1)
                    throw XsdCompiler.Invalid("cvc-complex-type.5.1", "an element may carry at most one ID-typed attribute");
            }
            if (use.hasFixed)
            {
                // cvc-attribute.4 compares in the governing type's value space - no
                // blanket collapse: a preserve-whiteSpace string keeps its spacing
                // significant
                bool equal;
                if (declType != null)
                    equal = XsdSimpleTypeValidator.FixedEqual(declType, value!, element, use.@fixed, use.valueConstraintScope, run.Schema.Version);
                else
                    equal = XsdLexHelper.LexEqualCollapsed(value!, use.@fixed);
                if (!equal)
                    throw XsdCompiler.Invalid("cvc-attribute.4", "attribute " +
                        name +
                        " must equal the fixed value " +
                        XsdLexHelper.Quote(use.@fixed));
            }
        }
        int usesCount = uses.Count;
        for (int useCount = 0; useCount < usesCount; useCount++)
        {
            XsdAttributeUse use = uses[useCount];
            XsdName useName = use.decl!.name;
            if (use.required && !index.IsPresentAt(useCount, useName))
            {
                // Own wording: the xs:attribute's appinfo (the use's, else the
                // referenced declaration's), msg:message on="missing" or unspecified
                List<XsdMessage> messages = MissingMessages(use.msgs);
                if (messages.Count == 0)
                    messages = MissingMessages(use.decl.msgs);
                XsdInvalidException missing = new XsdInvalidException(XsdError.Of("cvc-complex-type.4", "required attribute " +
                    useName +
                    " is missing"), messages);
                // Collecting: every missing attribute is reported, not only the first
                XsdInstanceValidator.Soft(run, missing, element);
                continue;
            }
            // An absent attribute with a value constraint contributes that value to
            // the instance, so an ID default still binds (and an IDREF default
            // still has to resolve)
            if (!index.IsPresentAt(useCount, useName) && !use.prohibited && use.decl.type != null)
                if (use.hasDefault)
                {
                    run.NoteIDValues(use.decl.type, use.@default, element, element);
                    run.NoteDefaultAttr(element, useName, use.@default, use.decl.type);
                }
                else
                    if (use.hasFixed)
                    {
                        run.NoteIDValues(use.decl.type, use.@fixed, element, element);
                        run.NoteDefaultAttr(element, useName, use.@fixed, use.decl.type);
                    }
        }
    }
}
