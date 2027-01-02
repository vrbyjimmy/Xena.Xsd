// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using System.Text;
using Xena.XPath.Context;
using Xena.XPath.Fn;
using Xena.XPath.Value;
using Xena.XPath.Xdm;
using static Xena.Xsd.XsdIdentityValidator;
using static Xena.Xsd.XsdValidationRun;

namespace Xena.Xsd;

/// <summary>
/// Instance validation (go-xslt <code>instance.go</code>): parse the instance,
/// assess it strictly from the document element, <code>xsi:type</code>,
/// <code>xsi:nil</code>, <code>xsi:schemaLocation</code> hints, ID/IDREF. The
/// per-call state go-xslt keeps on its per-call <code>Schema</code> copy lives
/// in XsdValidationRun, never in XsdSchema.
/// 
/// Only the first error is reported unless the run collects all errors (go-xslt
/// <code>collect.go</code>). XSD 1.1 conditional type assignment and
/// assertions are evaluated by XsdAssertions. Nesting of instance
/// elements is bounded (see
/// .validateRoot); every other walk over the instance is iterative.
/// </summary>
sealed class XsdInstanceValidator
{
    /// <summary>Saturation bound of the occurrence arithmetic of ._elementCapacityFor.</summary>
    private static readonly long CapacityCap = 1L << 50;

    /// <summary>The stack of the thread that validates a deeply nested instance.</summary>
    private const long BigStackBytes = 512L * 1024 * 1024;

    /// <summary>The local name of a probe element no declaration can match.</summary>
    private const string ProbeName = "\u0000wildcard-probe";

    private static readonly XsdInstanceValidator Instance = new XsdInstanceValidator();

    private XsdInstanceValidator()
    {}

    /// <summary>
    /// Whether a text consists of XML white space only (space, tab, CR, LF). The
    /// element-only content of cvc-complex-type.2.3 admits only character
    /// children that are white space in the sense of XML; other Unicode white
    /// space (U+00A0, U+3000, ...) is character data.
    /// </summary>
    private static bool IsBlank(string s)
    {
        // Unlike XmlWhitespace.isAllXmlWhitespace, the empty string counts as whitespace only
        return s.Length == 0 || XsdLexical.IsAllXmlWhitespace(s);
    }

    /// <summary>go-xslt <code>nameOf</code>.</summary>
    internal static XsdName NameOf(IXdmNode node)
    {
        return XsdName.Of(node.Name!);
    }

    /// <summary>go-xslt <code>childElements</code>: the element children, in order (a fresh list).</summary>
    private static List<IXdmNode> ChildElements(IXdmNode element)
    {
        List<IXdmNode> ret = new();
        int count = element.ChildCount;
        for (int i = 0; i < count; i++)
        {
            IXdmNode child = element.GetChildAtIndex(i);
            if (child.IsElement)
                ret.Add(child);
        }
        return ret;
    }

    private static bool HasChildElements(IXdmNode element)
    {
        int count = element.ChildCount;
        for (int i = 0; i < count; i++)
            if (element.GetChildAtIndex(i).IsElement)
                return true;
        return false;
    }

    private static bool HasNonWSText(IXdmNode element)
    {
        int count = element.ChildCount;
        for (int i = 0; i < count; i++)
        {
            IXdmNode child = element.GetChildAtIndex(i);
            if (child.IsText && !IsBlank(child.Value!))
                return true;
        }
        return false;
    }

    /// <summary>go-xslt <code>elementText</code>: the concatenated text children.</summary>
    internal static string ElementText(IXdmNode element)
    {
        int count = element.ChildCount;
        if (count == 1 && element.GetChildAtIndex(0).IsText)
            return element.GetChildAtIndex(0).Value!;
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            IXdmNode child = element.GetChildAtIndex(i);
            if (child.IsText)
                sb.Append(child.Value);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Whether the element has character children: any text child, white space
    /// included (white space is character content for value constraints, empty
    /// content and nilled elements in both versions). Comments and processing
    /// instructions are no character children.
    /// </summary>
    private static bool ElementHasAnyText(IXdmNode element)
    {
        int count = element.ChildCount;
        for (int i = 0; i < count; i++)
        {
            IXdmNode child = element.GetChildAtIndex(i);
            if (child.IsText && child.Value!.Length != 0)
                return true;
        }
        return false;
    }

    internal static bool IsNilled(IXdmNode element)
    {
        string? s = XsdNodes.AttrNS(element, XsdConstants.NsXsi, "nil");
        if (s == null)
            return false;
        // xsi:nil is an xs:boolean: its value is whitespace-collapsed
        string value = XsdWhiteSpace.CollapseText(s);
        return "true".Equals(value) || "1".Equals(value);
    }

    internal static bool MatchesAnyWildcard(List<XsdWildcard> wildcards, XsdName name)
    {
        foreach (var wc in wildcards)
            if (wc.Matches(name))
                return true;
        return false;
    }

    /// <summary>A copy of an element whose local name no declaration can match.</summary>
    private static IXdmNode ProbeOf(IXdmNode element)
    {
        return IXdmNode.CreateElement(new XdmQName(element.Name!.NamespaceUri, ProbeName), element.Line, element.Column);
    }

    /// <summary>
    /// go-xslt <code>elementPath</code>: render the position of an element as
    /// <code>/Root[1]/Child[2]</code> (local names, 1-based index among
    /// same-named element siblings).
    /// </summary>
    internal static string ElementPath(IXdmNode element)
    {
        List<string> segs = new();
        for (IXdmNode? cur = element; cur != null && cur.IsElement; cur = cur.Parent)
        {
            int index = 1;
            IXdmNode? parent = cur.Parent;
            if (parent != null)
            {
                index = 0;
                int count = parent.ChildCount;
                for (int i = 0; i < count; i++)
                {
                    IXdmNode sibling = parent.GetChildAtIndex(i);
                    if (sibling.IsElement && sibling.Name!.Equals(cur.Name))
                        index++;
                    if (sibling == cur)
                        break;
                }
            }
            segs.Add(cur.Name!.LocalName + "[" + index + "]");
        }
        StringBuilder sb = new StringBuilder();
        for (int i = segs.Count - 1; i >= 0; i--)
            sb.Append('/').Append(segs[i]);
        return sb.ToString();
    }

    /// <summary>
    /// go-xslt <code>stampLoc</code>: give an error a source location (the
    /// innermost element being assessed when it occurred) if it does not carry
    /// one. The deepest failing element stamps first; an ancestor then sees the
    /// location already set and leaves it alone.
    /// </summary>
    private static XsdInvalidException Stamp(XsdInvalidException ex, IXdmNode element)
    {
        XsdError error = ex.Error;
        bool noLocation = error.Line == 0 && error.Column == 0;
        bool noPath = error.Path.Length == 0;
        if (!noLocation && !noPath)
            return ex;
        return new XsdInvalidException(new XsdError(noLocation ? element.Line : error.Line, noLocation ? element.Column : error.Column, error.Code, error.Message, error.Rule, noPath ? ElementPath(element) : error.Path, error.Kind, error.Particle), ex.Messages);
    }

    /// <summary>
    /// go-xslt <code>soft</code>: record an instance-validation error located at
    /// an element and carry on, if the run collects all errors. Otherwise - and
    /// for everything that is not an invalid verdict, notably
    /// XsdUnsupportedException - the error is passed up unchanged.
    /// </summary>
    internal static void Soft(XsdValidationRun run, XsdInvalidException ex, IXdmNode element)
    {
        XsdErrorCollector? collector = run.Collector;
        if (collector == null)
            throw ex;
        XsdInvalidException stamped = Stamp(ex, element);
        collector.Add(new XsdErrorCollector.Entry(stamped.Error, stamped.Messages));
    }

    /// <summary>An invalid verdict located at an element.</summary>
    private static XsdInvalidException InvalidAt(string code, string message, IXdmNode element)
    {
        return new XsdInvalidException(XsdError.Of(code, message).WithLocation(element.Line, element.Column));
    }

    /// <summary>
    /// go-xslt <code>describeChildren</code>: the actual child element sequence
    /// for a cvc-complex-type.2.4 diagnostic.
    /// </summary>
    private static string DescribeChildren(List<IXdmNode> kids)
    {
        if (kids.Count == 0)
            return "found: (none)";
        List<string> names = new();
        foreach (var kid in kids)
            names.Add(NameOf(kid).ToString());
        return "found: " + string.Join(", ", names);
    }

    /// <summary>
    /// go-xslt <code>describeAllowedNames</code>: the deduplicated, sorted set of
    /// element names that appear anywhere in a content model - a coarse "what is
    /// legal here at all" hint.
    /// </summary>
    private static string DescribeAllowedNames(ChildModel model)
    {
        if (model.decls.Count == 0)
            return "(none)";
        List<string> names = new();
        foreach (var name in model.decls.KeySet())
            names.Add(name.ToString());
        names.Sort(StringComparer.Ordinal);
        return string.Join(", ", names);
    }

    /// <summary>
    /// go-xslt <code>resolveInstanceType</code>: the type an <code>xsi:type</code>
    /// names.
    /// </summary>
    internal static IXsdType ResolveInstanceType(XsdValidationRun run, IXdmNode element, string qName)
    {
        XsdName name = XsdNodes.ResolveQName(element, qName);
        if (XsdConstants.NsXs.Equals(name.Space))
        {
            string local = name.Local;
            // XDM-only types are not schema types, and 1.1-only built-ins do not
            // resolve under 1.0 - same gate as the schema-side resolveType
            if ("untypedAtomic".Equals(local) ||
                "untyped".Equals(local) ||
                (!run.IsXsd11 && XsdCompiler.IsXsd11OnlyBuiltin(local)))
                throw XsdCompiler.Invalid("cvc-elt.4.2", "xsi:type " + name + " is not a schema type");
            if ("error".Equals(local))
                return XsdSimpleType.Error;
            XsdSimpleType? list = XsdCompiler.BuiltinList(local);
            if (list != null)
                return list;
            AtomicType? atom = XsdCompiler.BuiltinAtom(local);
            if (atom != null)
                return XsdSimpleType.Builtin(atom.Value);
            if ("anyType".Equals(local))
                return XsdComplexType.AnyType();
            throw XsdCompiler.Invalid("cvc-elt.4.2", "xsi:type names an unknown built-in xs:" + local);
        }
        IXsdType? type = run.Schema.types.Get(name);
        if (type != null)
            return type;
        throw XsdCompiler.Invalid("cvc-elt.4.2", "xsi:type " + name + " cannot be resolved");
    }

    /// <summary>
    /// Whether the value constraint of an element declaration is replaced by the
    /// element's own content (cvc-elt.5.2): the element has element children or
    /// character children, whitespace-only text included. Otherwise the value
    /// constraint supplies the value (cvc-elt.5.1).
    /// </summary>
    internal static bool HasValueConstraintContent(IXdmNode element)
    {
        return HasChildElements(element) || ElementHasAnyText(element);
    }

    /// <summary>
    /// go-xslt <code>constraintText</code>: the {lexical form} of the value
    /// constraint of a declaration: the value written in the schema, normalised
    /// as the declared type says (for a union as the member that accepts it; for
    /// content that is not simple not at all).
    /// </summary>
    internal static string ConstraintText(XsdValidationRun run, XsdElementDecl decl, IXdmNode element)
    {
        string value = decl.hasFixed ? decl.@fixed : decl.@default;
        XsdSimpleType? st = XsdComponentParser.SimpleContentType(decl.type);
        // A member of a union can be a union again
        while (st != null && st != XsdSimpleType.Absent && st.variety == XsdVariety.Union)
            st = XsdTypeDefinition.AcceptingMember(st, value, element, run.Schema.Version)!;
        if (st == null || st == XsdSimpleType.Absent)
            return value;
        return XsdWhiteSpace.Apply(st.EffectiveWhiteSpace(), value);
    }

    /// <summary>
    /// go-xslt <code>effectiveSimpleText</code>: the value to validate as an
    /// element's simple content. cvc-elt.5.1: an element with neither character
    /// (whitespace included) nor element children but a default or fixed value
    /// constraint on its declaration takes the constraint value as its
    /// schema-normalised value. The supplied value is recorded in the run for
    /// the in-place write-back.
    /// </summary>
    private static string EffectiveSimpleText(XsdValidationRun run, XsdElementDecl? decl, IXdmNode element, XsdSimpleType type)
    {
        // The content is looked at only for a declaration with a value constraint
        // (few have one): without one the value is the text
        if (decl != null && (decl.hasFixed || decl.hasDefault) && !HasValueConstraintContent(element))
        {
            string? supplied = null;
            if (decl.hasFixed)
                supplied = decl.@fixed;
            else
                if (decl.hasDefault)
                    supplied = decl.@default;
            if (supplied != null)
            {
                run.NoteDefaultContent(element, supplied, type);
                return supplied;
            }
        }
        return ElementText(element);
    }

    /// <summary>
    /// Saturating multiplication of two non-negative occurrence counts: the
    /// product, or .CAPACITY_CAP if it would exceed that bound, so that
    /// nested <code>maxOccurs</code> values never overflow.
    /// </summary>
    private static long SatMul(long a, long b)
    {
        return b > 0 && a > CapacityCap / b ? CapacityCap : a * b;
    }

    /// <summary>go-xslt <code>elementCapacityFor</code> below one particle.</summary>
    private static long CapacityRecursive(XsdParticle particle, XsdName name, long mult, HashSet<XsdModelGroup> seen, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (particle.max == 0)
            return 0;
        if (particle.term is XsdElementDecl decl)
        {
            if (!decl.name.Equals(name))
                return 0;
            if (particle.max == XsdConstants.Unbounded || mult < 0)
                return -1;
            return SatMul(mult, particle.max);
        }
        if (particle.term is XsdModelGroup group)
        {
            // A cyclic model group is never exhausted; so is a group nested deeper
            // than the bound (go-xslt's stack is unbounded, ours is not)
            if (depth > XsdCompiler.MaxNesting || !seen.Add(group))
                return -1;
            long mult2 = particle.max != XsdConstants.Unbounded && mult > 0 ? SatMul(mult, particle.max)
                                                                                                                                                                    : -1;
            long total = 0;
            foreach (var sub in group.particles)
            {
                long subCount = CapacityRecursive(sub, name, mult2, seen, depth + 1);
                if (subCount < 0)
                {
                    total = -1;
                    break;
                }
                total += subCount;
            }
            seen.Remove(group);
            return total;
        }
        return 0;
    }

    /// <summary>go-xslt <code>elementCapacityFor</code>.</summary>
    private static long ElementCapacityFor(XsdParticle? particle, XsdName name)
    {
        if (particle == null)
            return 0;
        return CapacityRecursive(particle, name, 1, new(), 0);
    }

    /// <summary>
    /// go-xslt <code>wildcardParseExists</code>: whether some parse of the
    /// content model attributes child i to a wildcard. The probe rename keeps the
    /// namespace (so namespace-constrained wildcards still admit it) but takes a
    /// local name no declaration can match. The children may already carry probes
    /// for children pinned to wildcards by earlier attribution decisions.
    /// </summary>
    private static bool WildcardParseExists(XsdValidationRun run, XsdParticle? particle, XsdOpenContent? openContent, List<IXdmNode> kids, int index)
    {
        List<IXdmNode> copy = new(kids);
        copy.Set(index, ProbeOf(kids[index]));
        XsdMatchResult result = XsdContentMatcher.ContentMatchesOpen(run.Schema, particle, copy, openContent);
        return result.Decided && result.Matched;
    }

    /// <summary>
    /// go-xslt <code>skipWildcardParseExcuses</code>: whether some parse of the
    /// content model attributes child i to a processContents="skip" wildcard (in
    /// which case that child is not assessed under that parse). The probe
    /// replaces the child with a name no declaration can match: if the model
    /// still matches structurally, a wildcard can absorb that position. The name
    /// must match only skip wildcards - a lax or strict wildcard would still
    /// assess it against its global declaration. <paramref name="openKids"/> keeps
    /// the attribution of the open content for the other children of the element.
    /// </summary>
    private static bool SkipWildcardParseExcuses(XsdValidationRun run, ChildModel model, List<IXdmNode> kids, int index, XsdName name, ref BitSet? openKids)
    {
        if (!MatchesAnyWildcard(model.skipWc, name))
            return false;
        XsdOpenContent? oc = model.openContent;
        if (oc != null && oc.wildcard != null && XsdOpenContent.ModeInterleave.Equals(oc.mode))
        {
            openKids ??= XsdContentMatcher.GreedyOpenAttribution(run.Schema, model.particle, kids, oc);
            if (openKids != null && !openKids.Get(index))
                return false; // the model takes this child greedily
        }
        // The lax and strict wildcards of the model (the open-content wildcard
        // joins its list unless it is a skip wildcard); the child model already
        // holds them that way
        if (MatchesAnyWildcard(model.laxWc, name) || MatchesAnyWildcard(model.strictWc, name))
            return false;
        // The attribution comes from a parse that leaves this child to the open content
        if (openKids != null)
            return true;
        return WildcardParseExists(run, model.particle, oc, kids, index);
    }

    /// <summary>
    /// go-xslt <code>substMatchesAnyDecl</code>: whether a child name is
    /// governed by one of the element declarations of a content model, directly
    /// or as a member of the substitution group of one of them.
    /// </summary>
    private static bool SubstMatchesAnyDecl(XsdValidationRun run, ChildModel model, XsdName name)
    {
        foreach (var decl in model.decls.Values)
            if (run.Schema.MatchesElementName(decl, name))
                return true;
        return false;
    }

    /// <summary>
    /// go-xslt <code>baseChainContextType</code>: the type of a like-named
    /// element particle in the base chain of a complex type (the
    /// context-determined type a restriction removed from the model).
    /// </summary>
    private static IXsdType? BaseChainContextType(XsdValidationRun run, XsdComplexType type, XsdName name)
    {
        XsdComplexType cur = type;
        for (int n = 0; n < 64; n++)
        {
            if (!(cur.baseType is XsdComplexType @base) || @base == cur)
                return null;
            XsdElementDecl? decl = run.ChildModelOf(@base).decls.GetValueOrDefault(name);
            if (decl != null)
                return decl.type;
            cur = @base;
        }
        return null;
    }

    /// <summary>
    /// XSD 1.1 conditional type assignment (go-xslt
    /// <code>selectAlternativeType</code>).
    /// </summary>
    private static IXsdType? SelectAlternativeTypeImpl(XsdValidationRun run, XsdElementDecl decl, IXdmNode element)
    {
        if (!run.IsXsd11 || decl.alternatives.Count == 0)
            return null;
        return XsdAssertions.SelectAlternativeType(run, decl, element);
    }

    /// <summary>
    /// XSD 1.1 assertions (go-xslt <code>checkAsserts</code>): evaluate a complex
    /// type's assertions against an element. A nilled element has an empty
    /// <code>$value</code> whatever its content type.
    /// </summary>
    private static void CheckAssertsImpl(XsdValidationRun run, XsdComplexType type, IXdmNode element, bool nilled)
    {
        if (!run.IsXsd11 || !run.Schema.hasAsserts)
            return;
        List<XsdAssertion> asserts = run.ChildModelOf(type).asserts;
        if (asserts.Count != 0)
            XsdAssertions.CheckAsserts(run, type, element, asserts, nilled);
    }

    /// <summary>
    /// go-xslt <code>assessWildcardChild</code>: handle a child attributed to a
    /// non-skip wildcard whose name also has a like-named model particle (dynamic
    /// EDC, 1.1): the governing type must be validly derived from the
    /// context-determined type, then the child is assessed against its global
    /// declaration (or its xsi:type when no declaration exists; a lax match with
    /// neither is accepted as-is).
    /// </summary>
    private static void AssessWildcardChild(XsdValidationRun run, IXsdType? contextType, IXdmNode kid, XsdName name, Dictionary<XsdName, KeyTable> scopes, ChildModel model)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        IXsdType? governing = null;
        string? xsiType = XsdNodes.AttrNS(kid, XsdConstants.NsXsi, "type");
        XsdElementDecl? global = run.Schema.elements.Get(name);
        if (xsiType != null)
            governing = ResolveInstanceType(run, kid, xsiType);
        else
            if (global != null)
                governing = global.type;
        if (governing != null && contextType != null && !XsdDerivation.DerivesFrom(governing, contextType))
            throw XsdCompiler.Invalid("cvc-assess-elt", "element " + name + ": governing type is not validly derived from its context-determined type");
        if (global != null)
        {
            ValidateElementAgainst(run, global, kid, scopes, null);
            return;
        }
        if (xsiType != null)
        {
            ValidateElementAgainst(run, new XsdElementDecl(name), kid, scopes, null);
            return;
        }
        if (MatchesAnyWildcard(model.strictWc, name) && !MatchesAnyWildcard(model.laxWc, name))
            throw XsdCompiler.Invalid("cvc-assess-elt", "element " + name + " has no declaration to assess it against");
    }

    /// <summary>
    /// The attributes of an element that lax assessment descends into: the
    /// element has no declaration, so it is assessed against the ur-type, whose
    /// attribute wildcard is lax (XSD 1.0 section 3.4.7): an attribute with a
    /// global declaration is validated against it, which is how an xml:id or an
    /// ID arriving this way is counted and bound. The xsi attributes are left
    /// alone, as are attributes without a declaration.
    /// </summary>
    private static void LaxAssessAttributes(XsdValidationRun run, IXdmNode element)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        int attrs = element.AttributeCount;
        for (int i = 0; i < attrs; i++)
        {
            IXdmNode attr = element.GetAttributeAtIndex(i);
            XsdName name = NameOf(attr);
            if (XsdConstants.NsXsi.Equals(name.Space))
                continue;
            XsdAttributeDecl? global = run.Schema.attributes.Get(name);
            if (global == null || global.type == null)
                continue;
            string? value = attr.Value;
            XsdSimpleTypeValidator.ValidateIn(global.type, value!, attr, run.Schema.Version);
            run.NoteIDValues(global.type, value!, element, attr);
            run.AnnotateAssertType(attr, global.type);
            run.NoteNodeType(attr, global.type);
        }
    }

    /// <summary>
    /// Lax assessment of an element no declaration governs: an explicit
    /// <code>xsi:type</code> supplies the type it is assessed against (validation
    /// "as a type", like an undeclared document element), otherwise its
    /// attributes are assessed. Not in go-xslt, which assesses neither.
    /// </summary>
    private static bool LaxAssessOwn(XsdValidationRun run, IXdmNode element)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        string? xsiType = XsdNodes.AttrNS(element, XsdConstants.NsXsi, "type");
        if (xsiType != null)
        {
            IXsdType? type = null;
            try
            {
                type = ResolveInstanceType(run, element, xsiType);
            }
            catch (XsdInvalidException)
            {
                // An xsi:type that resolves to no type gives no governing type
                // definition, so the element stays laxly assessed (XSD 1.1 section
                // 3.3.4.6, 1.0 section 3.3.4 Schema-Validity Assessment (Element)
                // clause 2); cvc-elt.4.2 belongs to an element with a declaration
            }
            if (type != null)
            {
                ValidateAsType(run, type, element);
                return false;
            }
        }
        LaxAssessAttributes(run, element);
        return true;
    }

    /// <summary>
    /// Validate an element against the global declaration of its name, which
    /// governs it because a strict or lax wildcard took it, through lax
    /// assessment or as a member of a substitution group: an abstract declaration
    /// cannot govern an element (cvc-elt.2).
    /// </summary>
    private static void ValidateAgainstGlobal(XsdValidationRun run, XsdElementDecl global, IXdmNode element, Dictionary<XsdName, KeyTable> scopes)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (global.@abstract)
            throw Stamp(XsdCompiler.Invalid("cvc-elt.2", "abstract element " + global.name + " cannot appear directly"), element);
        ValidateElementAgainst(run, global, element, scopes, null);
    }

    /// <summary>One level of the iterative walk of ._laxAssessSubtree: an element and the next child to look at.</summary>
    private sealed class LaxFrame
    {
        internal readonly IXdmNode node;
        internal int next;

        internal LaxFrame(IXdmNode node)
        {
            this.node = node;
        }
    }

    /// <summary>
    /// go-xslt <code>laxAssessSubtree</code>: carry out lax assessment (XSD 1.0
    /// section 3.3.4 clause 2) below an element that a lax wildcard admitted but
    /// no declaration governs: each descendant element is assessed against its
    /// own global declaration as soon as one can be found, and descended into
    /// otherwise. Without it a lax region is a black hole rather than a lenient
    /// one. Iterative and depth first in document order, so the first error is
    /// the one go-xslt's recursion reports.
    /// </summary>
    private static void LaxAssessSubtree(XsdValidationRun run, IXdmNode root, Dictionary<XsdName, KeyTable> scopes)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (!LaxAssessOwn(run, root))
            return;
        List<LaxFrame> stack = new();
        stack.Add(new LaxFrame(root));
        while (stack.Count != 0)
        {
            LaxFrame frame = stack.Last();
            if (frame.next >= frame.node.ChildCount)
            {
                stack.RemoveLast();
                continue;
            }
            IXdmNode kid = frame.node.GetChildAtIndex(frame.next++);
            if (!kid.IsElement)
                continue;
            XsdElementDecl? global = run.Schema.elements.Get(NameOf(kid));
            if (global != null)
                ValidateAgainstGlobal(run, global, kid, scopes);
            else
                if (LaxAssessOwn(run, kid))
                    stack.Add(new LaxFrame(kid));
        }
    }

    /// <summary>
    /// Whether children that the content model matches also have a
    /// validation-path in it (XSD 1.1 section 3.8.4.2,
    /// XsdExplain.hasValidationPath): an element particle takes a child
    /// before a wildcard that competes with it, so (any?, a) does not take
    /// &lt;a/&gt;&lt;a/&gt;. Only a model with element and wildcard particles can
    /// fail it; XSD 1.0 lets no wildcard compete with an element particle (Unique
    /// Particle Attribution). A model with open content, an xs:all (whose matcher
    /// prefers the element particles itself) and a model whose automaton cannot
    /// be built are left to the matcher.
    /// </summary>
    private static bool HasValidationPathImpl(XsdValidationRun run, ChildModel model, List<IXdmNode> kids)
    {
        if (!run.IsXsd11 ||
            !model.elementsAndWildcards ||
            (model.openContent != null && model.openContent.wildcard != null))
            return true;
        if (!model.pathNfaTried)
        {
            model.pathNfa = XsdExplain.BuildValidationPathNfa(model.particle!)!;
            model.pathNfaTried = true;
        }
        return model.pathNfa == null ||
            XsdExplain.HasValidationPath(run.Schema, model.pathNfa, XsdContentMatcher.NamesOf(kids));
    }

    /// <summary>
    /// go-xslt <code>validateChildren</code>: check the child element sequence
    /// against the content model and validate each child against its governing
    /// declaration.
    /// </summary>
    private static void ValidateChildren(XsdValidationRun run, XsdComplexType type, IXdmNode element, List<IXdmNode> kids, Dictionary<XsdName, KeyTable> scopes)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdSchema schema = run.Schema;
        ChildModel model = run.ChildModelOf(type);
        XsdParticle? particle = model.particle;
        XsdOpenContent? oc = model.openContent;
        XsdMatchResult match = XsdContentMatcher.ContentMatchesOpen(schema, particle, kids, oc);
        if (!match.Decided)
            throw new XsdUnsupportedException("pathological content model - no verdict");
        if (!match.Matched || !HasValidationPathImpl(run, model, kids))
        {
            XsdInvalidException generic = InvalidAt("cvc-complex-type.2.4", "element " +
                NameOf(element) +
                ": content does not match its content model (" +
                DescribeChildren(kids) +
                "; allowed child elements: " +
                DescribeAllowedNames(model) +
                ")", element);
            if (!run.IsCollecting)
                throw generic;
            // Collecting: say precisely what is wrong when that can be worked out (no
            // open content, a model the explainer can express); the generic message
            // above is the fallback
            if (oc == null)
            {
                List<XsdErrorCollector.Entry> cards = XsdExplain.CardinalityErrors(schema, element, particle, kids);
                if (cards.Count != 0)
                {
                    foreach (var card in cards)
                        run.Collector!.Add(card);
                    throw new XsdErrorCollector.ModelMismatch();
                }
            }
            Soft(run, generic, element);
            throw new XsdErrorCollector.ModelMismatch();
        }
        // The children per name are counted only for the 1.1 dynamic EDC check
        // below, which needs a lax or strict wildcard in the model (go-xslt
        // 99bf54d): without one, nothing reads the counts
        bool checkEDC = run.IsXsd11 && (model.laxWc.Count != 0 || model.strictWc.Count != 0);
        Dictionary<XsdName, int>? elemUsed = null; // allocated on first use (1.1 EDC only)
            List<IXdmNode> pinned = kids; // lazily copied; wildcard-attributed children get probed out
            bool pinnedCopied = false;
        BitSet? openKids = null; // computed for the first child a skip wildcard may excuse
        // A name declared by several particles that differ: each child is
        // governed by the declaration of the particle it matched. Nearly every
        // model has none, and the lookup by name is the answer
        XsdElementDecl[]? attributed = null;
        if (model.split != null)
        {
            attributed = new XsdElementDecl[kids.Count];
            XsdDeclAttribution.AttributeDecls(schema, model, kids, attributed);
        }
        for (int i = 0; i < kids.Count; i++)
        {
            IXdmNode kid = kids[i];
            XsdName name = NameOf(kid);
            XsdElementDecl? decl = model.decls.GetValueOrDefault(name);
            List<string>? extraFixed = model.fixedsByName.GetValueOrDefault(name);
            if (attributed != null && attributed[i] != null)
            {
                // The particle the child matched decides, and no other fixed value
                // of its name is acceptable
                decl = attributed[i];
                extraFixed = null;
            }
            if (decl != null)
            {
                // XSD 1.1 dynamic Element Declarations Consistent: once the like-named
                // element particles are exhausted, a further same-named child is
                // attributed to a non-skip wildcard - its governing type (xsi:type,
                // else the global declaration's) must then be validly derived from the
                // like-named particle's type, and assessment runs against the global
                // declaration, not the local one
                if (checkEDC && (MatchesAnyWildcard(model.laxWc, name) || MatchesAnyWildcard(model.strictWc, name)))
                {
                    long cap = ElementCapacityFor(particle, name);
                    int? used = elemUsed == null ? null : elemUsed.Get(name);
                    long usedCount = used == null ? 0 : used.Value;
                    if (cap >= 0 && usedCount >= cap && WildcardParseExists(run, particle, oc, pinned, i))
                    {
                        AssessWildcardChild(run, decl.type, kid, name, scopes, model);
                        if (!pinnedCopied)
                        {
                            pinned = new(kids);
                            pinnedCopied = true;
                        }
                        pinned.Set(i, ProbeOf(kid));
                        continue;
                    }
                }
                if (checkEDC)
                {
                    if (elemUsed == null)
                        elemUsed = new();
                    int? used = elemUsed.Get(name);
                    elemUsed[name] = (used == null ? 1 : used.Value + 1);
                }
                int snap = run.Collected();
                Exception? failure = null;
                try
                {
                    ValidateElementAgainst(run, decl, kid, scopes, extraFixed);
                }
                catch (Exception ex) when (ex is XsdInvalidException or XsdUnsupportedException or XsdErrorCollector.Stopped)
                {
                    failure = ex;
                }
                if (failure != null || run.Collected() > snap)
                {
                    // Attribution is by name, but the model may also offer a
                    // processContents="skip" wildcard absorbing this child at this
                    // position - under that parse the child is not assessed at all. A
                    // child for which some parse validates is not an error; the errors
                    // it already recorded while collecting are withdrawn.
                    if (SkipWildcardParseExcuses(run, model, kids, i, name, ref openKids))
                    {
                        run.Uncollect(snap);
                        run.MarkUnassessed(kid);
                        continue;
                    }
                    if (failure is XsdInvalidException invalid)
                        Soft(run, invalid, kid);
                    else
                        if (failure != null)
                            throw failure;
                }
                continue;
            }
            // A child matched by a processContents="skip" wildcard is not assessed
            if (MatchesAnyWildcard(model.skipWc, name))
            {
                run.MarkUnassessed(kid);
                continue;
            }
            // Substitution-group member or a strict/lax wildcard match: its own
            // global declaration governs, if one exists
            XsdElementDecl? global = schema.elements.Get(name);
            if (global != null)
            {
                // Dynamic EDC also reaches a wildcard-attributed child whose
                // like-named particle lives only in the base chain - a restriction
                // dropped it, but the context-determined type survives. A child that
                // can arrive as a substitution-group member is exempt: that
                // attribution is not a wildcard match.
                if (checkEDC &&
                    (MatchesAnyWildcard(model.laxWc, name) || MatchesAnyWildcard(model.strictWc, name)) &&
                    !SubstMatchesAnyDecl(run, model, name))
                {
                    IXsdType? contextType = BaseChainContextType(run, type, name);
                    if (contextType != null)
                    {
                        IXsdType? governing = global.type;
                        string? xsiType = XsdNodes.AttrNS(kid, XsdConstants.NsXsi, "type");
                        if (xsiType != null)
                            try
                            {
                                governing = ResolveInstanceType(run, kid, xsiType);
                            }
                            catch (XsdInvalidException)
                            {
                                // keeps the global declaration's type
                            }
                        if (governing != null && !XsdDerivation.DerivesFrom(governing, contextType))
                            throw XsdCompiler.Invalid("cvc-assess-elt", "element " +
                                name +
                                ": governing type is not validly derived from its context-determined type");
                    }
                }
                try
                {
                    ValidateAgainstGlobal(run, global, kid, scopes);
                }
                catch (XsdInvalidException ex)
                {
                    Soft(run, ex, kid);
                }
                continue;
            }
            // A strict wildcard demands that the match be assessed, so a name with
            // no declaration (and no xsi:type to supply one) is invalid. Attribution
            // is positional: if a lax or skip wildcard in the model also admits the
            // name, some parse assigns the child there and no strict assessment is
            // demanded.
            bool hasXsiType = XsdNodes.AttrNS(kid, XsdConstants.NsXsi, "type") != null;
            if (!hasXsiType &&
                MatchesAnyWildcard(model.strictWc, name) &&
                !MatchesAnyWildcard(model.laxWc, name) &&
                !MatchesAnyWildcard(model.skipWc, name))
                throw XsdCompiler.Invalid("cvc-assess-elt", "element " + name + " has no declaration to assess it against");
            // An xsi:type governs an element that no declaration governs (XSD 1.1
            // section 3.3.4.1, 1.0 section 3.3.4 clause 1.2, as for a lax wildcard
            // below): the element is validated against that type
            if (hasXsiType && !MatchesAnyWildcard(model.laxWc, name))
            {
                try
                {
                    ValidateAsType(run, ResolveInstanceType(run, kid, XsdNodes.AttrNS(kid, XsdConstants.NsXsi, "type")!), kid);
                }
                catch (XsdInvalidException ex)
                {
                    Soft(run, ex, kid);
                }
                continue;
            }
            // Otherwise (skip/lax wildcard) accept as-is.
            // Accepting the element as-is is not the same as ignoring its contents:
            // XSD 1.0 section 3.3.4 clause 2 says an element a lax wildcard admits
            // but for which no declaration can be found is laxly assessed, and lax
            // assessment recurses. Only a processContents="skip" wildcard makes a
            // subtree opaque.
            if (MatchesAnyWildcard(model.laxWc, name) && !MatchesAnyWildcard(model.skipWc, name))
                LaxAssessSubtree(run, kid, scopes);
        }
    }

    /// <summary>
    /// go-xslt <code>assessDeclaredChildren</code>: validate the children of an
    /// element whose content model did not match, as far as their declarations
    /// can be told by name.
    /// </summary>
    private static bool AssessDeclaredChildren(XsdValidationRun run, XsdComplexType type, List<IXdmNode> kids, Dictionary<XsdName, KeyTable> scopes)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ChildModel model = run.ChildModelOf(type);
        // The children up to the defect are attributed to their particles
        XsdElementDecl[]? attributed = null;
        if (model.split != null)
        {
            attributed = new XsdElementDecl[kids.Count];
            XsdDeclAttribution.AttributeDecls(run.Schema, model, kids, attributed);
        }
        bool all = true;
        for (int i = 0; i < kids.Count; i++)
        {
            IXdmNode kid = kids[i];
            XsdName name = NameOf(kid);
            XsdElementDecl? decl = model.decls.GetValueOrDefault(name);
            List<string>? extraFixed = model.fixedsByName.GetValueOrDefault(name);
            if (attributed != null && model.split!.Contains(name))
            {
                // Past the defect the declaration cannot be told
                decl = attributed[i];
                extraFixed = null;
            }
            if (decl == null)
            {
                all = false;
                continue;
            }
            try
            {
                ValidateElementAgainst(run, decl, kid, scopes, extraFixed);
            }
            catch (XsdInvalidException ex)
            {
                Soft(run, ex, kid);
            }
        }
        return all;
    }

    /// <summary>
    /// go-xslt <code>afterModelError</code> around <code>validateChildren</code>:
    /// a content-model mismatch that was recorded still lets the declared children
    /// and - when every child could be assigned - the element's own assertions be
    /// checked.
    /// </summary>
    private static bool ValidateChildrenOrMismatch(XsdValidationRun run, XsdComplexType type, IXdmNode element, List<IXdmNode> kids, Dictionary<XsdName, KeyTable> scopes)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        try
        {
            ValidateChildren(run, type, element, kids, scopes);
            return false;
        }
        catch (XsdErrorCollector.ModelMismatch)
        {
            if (AssessDeclaredChildren(run, type, kids, scopes))
                CheckAssertsImpl(run, type, element, false);
            return true;
        }
    }

    /// <summary>
    /// go-xslt <code>validateComplexContent</code>: validate an element against
    /// a complex type. An abstract type is cvc-type.2. The attributes are
    /// validated first (an error is recorded, the content is still checked).
    /// Then, by content kind: empty content admits no children and no
    /// non-whitespace text (under 1.1 no text at all), unless open content lets
    /// wildcard children in; simple content admits no child elements, and the
    /// text (or the declaration's default or fixed value for an element without
    /// character or element children) is validated against the simple type;
    /// element-only content admits no non-whitespace text and the children are
    /// validated against the content model; mixed content validates the
    /// children only. Last, the type's assertions are evaluated (after a
    /// recorded content-model mismatch only if every child could still be
    /// assigned a declaration).
    /// </summary>
    private static void ValidateComplexContent(XsdValidationRun run, XsdComplexType type, IXdmNode element, Dictionary<XsdName, KeyTable> scopes, XsdElementDecl? decl)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (type.@abstract)
            throw XsdCompiler.Invalid("cvc-type.2", "type is abstract and cannot be used directly");
        try
        {
            XsdAttributeValidator.ValidateAttributes(run, type, element);
        }
        catch (XsdInvalidException ex)
        {
            Soft(run, ex, element);
        }
        List<IXdmNode> kids = ChildElements(element);
        switch (type.kind)
        {
            case XsdContentKind.Empty:
                // An empty content type opened by appliesToEmpty admits wildcard
                // children; character data stays forbidden
                if (run.Schema.EffectiveOpenContent(type) != null)
                {
                    if (HasNonWSText(element))
                        throw XsdCompiler.Invalid("cvc-complex-type.2.1", "open empty content admits no character data");
                    if (ValidateChildrenOrMismatch(run, type, element, kids, scopes))
                        return;
                    break;
                }
                if (kids.Count != 0 || HasNonWSText(element))
                    throw XsdCompiler.Invalid("cvc-complex-type.2.1", "element must be empty");
                // cvc-complex-type 2.1 (1.1: 1.1) forbids every character information
                // item in empty content, white space included, in both versions (no
                // 1.0 case of the W3C suite asks for tolerance)
                if (ElementHasAnyText(element))
                    throw XsdCompiler.Invalid("cvc-complex-type.2.1", "empty content admits no character data at all");
                break;
            case XsdContentKind.Simple:
                if (kids.Count != 0)
                    throw XsdCompiler.Invalid("cvc-complex-type.2.2", "simple content must not contain child elements");
                if (type.simpleType != null)
                {
                    string text = EffectiveSimpleText(run, decl, element, type.simpleType);
                    XsdSimpleTypeValidator.ValidateIn(type.simpleType, text, element, run.Schema.Version);
                    run.NoteSuppliedText(decl, element);
                    run.AnnotateAssertType(element, type.simpleType);
                    run.NoteIDValues(type.simpleType, text, IdBindingParent(element), element);
                }
                break;
            case XsdContentKind.ElementOnly:
                if (HasNonWSText(element))
                    throw XsdCompiler.Invalid("cvc-complex-type.2.3", "element-only content must not contain character data");
                // A model such as <xs:sequence/> is the empty {content type} per the
                // mapping rules (how it is written, not what it matches), so white
                // space is not allowed there either, in both versions. With element
                // children the model itself says no.
                if (kids.Count == 0 &&
                    ElementHasAnyText(element) &&
                    run.Schema.EffectiveOpenContent(type) == null &&
                    XsdComponentChecks.IsEmptyContentType(type))
                    throw XsdCompiler.Invalid("cvc-complex-type.2.1", "empty content admits no character data at all");
                if (ValidateChildrenOrMismatch(run, type, element, kids, scopes))
                    return;
                break;
            default:
                if (ValidateChildrenOrMismatch(run, type, element, kids, scopes))
                    return;
                break;
        }
        CheckAssertsImpl(run, type, element, false);
    }

    /// <summary>
    /// go-xslt <code>validateComplex</code> with its assertion bookkeeping:
    /// validate an element against a complex type (see
    /// ._validateComplexContent). For an XSD 1.1 schema with assertions,
    /// the run is told when an element with assertions is open, so that it can
    /// drop the recorded types of simple-typed nodes that no assertion can read
    /// any more.
    /// </summary>
    private static void ValidateComplex(XsdValidationRun run, XsdComplexType type, IXdmNode element, Dictionary<XsdName, KeyTable> scopes, XsdElementDecl? decl)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // Fast path: no types are recorded without assertions in the schema
        if (!run.IsAssertTypesRecorded)
        {
            ValidateComplexContent(run, type, element, scopes, decl);
            return;
        }
        bool asserted = run.ChildModelOf(type).asserts.Count != 0;
        if (asserted)
            run.EnterAssertedElement();
        try
        {
            ValidateComplexContent(run, type, element, scopes, decl);
        }
        finally
        {
            run.LeaveComplexElement(asserted);
        }
    }

    /// <summary>
    /// go-xslt <code>idBindingParent</code>: the element an ID carried as the
    /// content of an element binds to, or <code>null</code> for the document
    /// element: with no parent element the ID binds nothing at all - it
    /// establishes no binding an IDREF could resolve against.
    /// </summary>
    private static IXdmNode? IdBindingParent(IXdmNode element)
    {
        IXdmNode? parent = element.Parent;
        return parent != null && parent.IsElement ? parent : null;
    }

    /// <summary>
    /// go-xslt <code>validateAgainstType</code>: validate an element against its
    /// governing type (xsi:type, conditional type assignment and substitution
    /// already resolved) and record that type as the element's annotation. For
    /// a simple type, attributes other than the four xsi ones (xsi:type, xsi:nil
    /// and the two schema location hints) are cvc-type.3.1.1
    /// and child elements cvc-type.3.1.2; the text (or the declaration's default
    /// or fixed value for an element without character or element children) is
    /// validated against the type and its ID values are noted. A complex type is
    /// validated with ._validateComplex.
    /// </summary>
    private static void ValidateAgainstType(XsdValidationRun run, IXsdType? type, IXdmNode element, Dictionary<XsdName, KeyTable> scopes, XsdElementDecl? decl)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // Every element reaches its governing type here, with xsi:type,
        // conditional type assignment and substitution already resolved - the one
        // place the node annotation can learn what a node was actually assessed
        // against (a no-op unless phase V6 enabled it)
        run.NoteNodeType(element, type);
        if (type is XsdSimpleType st)
        {
            int attrs = element.AttributeCount;
            for (int i = 0; i < attrs; i++)
            {
                IXdmNode attr = element.GetAttributeAtIndex(i);
                // cvc-type.3.1.1: only the four xsi attributes, no xml:* attribute
                if (XsdAttributeValidator.IsExemptAttribute(attr.Name!.NamespaceUri, attr.Name.LocalName))
                    continue;
                throw XsdCompiler.Invalid("cvc-type.3.1.1", "attribute " + attr.Name.LocalName + " not allowed on a simple-typed element");
            }
            if (HasChildElements(element))
                throw XsdCompiler.Invalid("cvc-type.3.1.2", "simple-typed element must not have child elements");
            string text = EffectiveSimpleText(run, decl, element, st);
            XsdSimpleTypeValidator.ValidateIn(st, text, element, run.Schema.Version);
            run.NoteSuppliedText(decl, element);
            run.AnnotateAssertType(element, st);
            run.NoteIDValues(st, text, IdBindingParent(element), element);
            return;
        }
        if (type is XsdComplexType ct)
        {
            ValidateComplex(run, ct, element, scopes, decl);
            return;
        }
        throw new XsdUnsupportedException("element " + NameOf(element) + " has no type to be assessed against");
    }

    /// <summary>
    /// go-xslt <code>assessNilledComplex</code>: the complex type checks for a
    /// nilled element. XSD 1.1 cvc-complex-type (3.4.4.2) waives only its clause
    /// 1, the content: the attributes (clauses 2 to 4) and the assertions (clause
    /// 6) apply as to any element, with an empty <code>$value</code>
    /// (cvc-assertion 2.3.2). While the attributes are assessed the element counts
    /// as an open asserted element, so that the assertions see them typed; an
    /// attribute error is collected and the assertions are still evaluated, as on
    /// any element.
    /// </summary>
    private static void AssessNilledComplex(XsdValidationRun run, XsdComplexType type, IXdmNode element)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // Fast path: no assertions in the schema (always so in 1.0)
        if (!run.IsAssertTypesRecorded || run.ChildModelOf(type).asserts.Count == 0)
        {
            XsdAttributeValidator.ValidateAttributes(run, type, element);
            return;
        }
        run.EnterAssertedElement();
        try
        {
            try
            {
                XsdAttributeValidator.ValidateAttributes(run, type, element);
            }
            catch (XsdInvalidException ex)
            {
                Soft(run, ex, element);
            }
            CheckAssertsImpl(run, type, element, true);
        }
        finally
        {
            run.LeaveComplexElement(true);
        }
    }

    /// <summary>
    /// go-xslt <code>assessNilledElement</code>: the type checks that survive
    /// xsi:nil="true": the type must not be abstract (cvc-type.2), then the
    /// attribute assessment (cvc-type 3.1.1 for simple types, the full attribute
    /// rules for complex ones) and, in 1.1, the complex type's assertions. Content
    /// and value-constraint checks are waived.
    /// </summary>
    private static void AssessNilledElement(XsdValidationRun run, IXsdType? type, IXdmNode element)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // A nilled element keeps its declared type annotation - only the value
        // checks are waived, so the annotation is as real as any other element's
        run.NoteNodeType(element, type);
        if (type is XsdSimpleType)
        {
            int attrs = element.AttributeCount;
            for (int i = 0; i < attrs; i++)
            {
                IXdmNode attr = element.GetAttributeAtIndex(i);
                // cvc-type.3.1.1: only the four xsi attributes, no xml:* attribute
                if (XsdAttributeValidator.IsExemptAttribute(attr.Name!.NamespaceUri, attr.Name.LocalName))
                    continue;
                throw XsdCompiler.Invalid("cvc-type.3.1.1", "attribute " + attr.Name.LocalName + " not allowed on a simple-typed element");
            }
        }
        else
            if (type is XsdComplexType ct)
            {
                if (ct.@abstract)
                    throw XsdCompiler.Invalid("cvc-type.2", "type is abstract and cannot be used directly");
                AssessNilledComplex(run, ct, element);
            }
    }

    /// <summary>
    /// The body of .validateElementAgainst without the location stamp.
    /// In order:
    /// <ol>
    /// <li>The governing type: an <code>xsi:type</code> is resolved
    /// (cvc-elt.4.2) and must be validly derived from the declared type, by no
    /// method the element's {disallowed substitutions} or the declared complex
    /// type's {prohibited substitutions} block (cvc-elt.4.3). Without
    /// <code>xsi:type</code> an XSD 1.1 type alternative may replace the
    /// declared type.</li>
    /// <li><code>xsi:nil</code> (any value) on a non-nillable declaration is
    /// cvc-elt.3.1. A nilled element must have no content (cvc-elt.3.2.1;
    /// under 1.1 not even whitespace text) and no fixed value constraint
    /// (cvc-elt.3.2.2). Its type must not be abstract (cvc-type.2); its
    /// attributes and, in 1.1, its assertions (with an empty
    /// <code>$value</code>) are assessed instead of the type, it is recorded as
    /// nilled, and the identity constraints of the declaration still apply
    /// (cvc-elt clause 6).</li>
    /// <li>The key and unique tables of the declaration's identity constraints
    /// are built over the element and added to the scopes passed to the
    /// descendants.</li>
    /// <li>An element that is not nilled is validated against the governing
    /// type, one level deeper in the run's depth count.</li>
    /// <li>Value constraints: an element with a fixed value must have no element
    /// children (cvc-elt.5.2.2.1); the value constraint that supplies the content
    /// of an element with xsi:type must be a valid default for that type
    /// (cvc-elt.5.1.1); an element without element children
    /// but with character children (whitespace only included) must equal the
    /// fixed value in the value space of its simple content type, or that of one
    /// of <code>aExtraFixed</code> (cvc-elt.5.2.2.2). Absent content is not
    /// compared here.</li>
    /// <li>The declaration's keyrefs are checked against the tables whose scope
    /// is this element.</li>
    /// </ol>
    /// </summary>
    private static void ValidateElementAgainstImpl(XsdValidationRun run, XsdElementDecl decl, IXdmNode element, Dictionary<XsdName, KeyTable> scopes, List<string>? extraFixed)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        run.NoteNodeDeclaration(element, decl);
        IXsdType? type = decl.type;
        string? xsiTypeText = XsdNodes.AttrNS(element, XsdConstants.NsXsi, "type");
        if (xsiTypeText != null)
        {
            IXsdType xsiType = ResolveInstanceType(run, element, xsiTypeText);
            // The xsi:type overrides the selected type definition (1.1 cvc-elt.4):
            // the type that the XSD 1.1 type alternatives select, else the declared
            // type (1.0 cvc-elt.4.3)
            IXsdType? selected = decl.type;
            IXsdType? alternative = SelectAlternativeTypeImpl(run, decl, element);
            if (alternative != null)
                selected = alternative;
            // cvc-elt.4.3: an xsi:type must be validly derived from the selected
            // type
            if (selected != null && !XsdDerivation.DerivesFrom(xsiType, selected))
                throw XsdCompiler.Invalid("cvc-elt.4.3", "xsi:type is not derived from the declared type of " + decl.name);
            // @block on the element forbids xsi:type substitution by a blocked
            // derivation method (restriction/extension). cvc-elt.4.3 tests the
            // element's {disallowed substitutions} together with the selected
            // type's {prohibited substitutions} - a complex type's @block bars
            // substitution by that method just as the element's own @block does.
            HashSet<string> blocked = decl.blocked;
            if (selected is XsdComplexType selectedCT && selectedCT.block.Count != 0)
            {
                blocked = new(decl.blocked);
                blocked.UnionWith(selectedCT.block);
            }
            if (blocked.Count != 0 && xsiType != selected)
                foreach (var method in XsdDerivation.DerivationMethodsTo(xsiType, selected))
                    if (blocked.Contains(method))
                        throw XsdCompiler.Invalid("cvc-elt.4.3", "xsi:type substitution by " + method + " is blocked on " + decl.name);
            type = xsiType;
        }
        else
        {
            IXsdType? alternative = SelectAlternativeTypeImpl(run, decl, element);
            if (alternative != null)
                type = alternative; // XSD 1.1 conditional type assignment
        }
        bool nilled = false;
        if (XsdNodes.AttrNS(element, XsdConstants.NsXsi, "nil") != null)
        {
            // cvc-elt.3.1: xsi:nil may appear only on a nillable element - its value
            // does not matter
            if (!decl.nillable)
                throw XsdCompiler.Invalid("cvc-elt.3.1", "element " + decl.name + " is not nillable");
            // cvc-elt.3.2: on a nillable element xsi:nil is false or true, an
            // xs:boolean (white space collapsed); any other value satisfies none of
            // the clauses
            string nil = XsdWhiteSpace.CollapseText(XsdNodes.AttrNS(element, XsdConstants.NsXsi, "nil")!);
            if (!"true".Equals(nil) && !"1".Equals(nil) && !"false".Equals(nil) && !"0".Equals(nil))
                throw XsdCompiler.Invalid("cvc-elt.3.2", "xsi:nil " + XsdLexHelper.Quote(nil) + " is not a valid xs:boolean");
            if (IsNilled(element))
            {
                // cvc-elt.3.2.1 (1.1: 3.2.3.1) demands no character children at all,
                // white space included, in both versions
                if (HasValueConstraintContent(element))
                    throw XsdCompiler.Invalid("cvc-elt.3.2.1", "nilled element " + decl.name + " must be empty");
                // cvc-elt.3.2.2: a nilled element must not carry a fixed value constraint
                if (decl.hasFixed)
                    throw XsdCompiler.Invalid("cvc-elt.3.2.2", "nilled element " + decl.name + " has a fixed value constraint");
                nilled = true;
            }
        }

        // A keyref resolves against the node table of the referenced constraint
        // at this element: its own table, and those of the scope elements below,
        // which the run records while this element is open (section 3.11.5)
        int[]? firstRecorded = null;
        if (decl.constraints.Count != 0)
        {
            firstRecorded = new int[decl.constraints.Count];
            for (int i = 0; i < firstRecorded.Length; i++)
            {
                XsdIdentityConstraint constraint = decl.constraints[i];
                if ("keyref".Equals(constraint.kind))
                    firstRecorded[i] = run.OpenKeyrefHost(constraint.refer);
            }
        }
        try
        {
            Dictionary<XsdName, KeyTable> childScopes = scopes;
            Dictionary<XsdName, KeyTable> ownScopes = new();
            if (firstRecorded != null)
            {
                childScopes = new(scopes);
                foreach (var constraint in decl.constraints)
                {
                    if ("keyref".Equals(constraint.kind))
                        continue;
                    KeyTable table = XsdIdentityValidator.BuildKeyTable(run, constraint, element);
                    childScopes[constraint.name] = table;
                    ownScopes[constraint.name] = table;
                    run.RecordKeyTable(constraint.name, element, table);
                }
            }

            if (nilled)
            {
                // cvc-type still applies to a nilled element - only the value checks
                // are waived - and so do the identity constraints of its declaration
                // (cvc-elt clause 6), in 1.0 and 1.1. The fixed-value checks below do
                // not concern it: cvc-elt.3.2.2 left no fixed value.
                AssessNilledElement(run, type, element);
                // The element is nilled and its type accepts it: record the XDM
                // [nilled] property for the in-place annotation path. It keeps its type
                // annotation - nilled says the element has no value, not that it has no
                // type.
                run.NoteNodeNilled(element);
            }
            else
            {
                run.EnterElement();
                try
                {
                    ValidateAgainstType(run, type, element, childScopes, decl);
                }
                finally
                {
                    run.LeaveElement();
                }
            }

            // cvc-elt.5.2.2.2: an element with a fixed value constraint and simple
            // content must have that exact value (compared in the type's value space).
            // When the content model holds several same-named declarations with
            // different fixed values, matching any of them is enough. cvc-elt.5.2.2.1:
            // an element with a fixed value must have no element children at all,
            // whatever its type (an element-only one can govern it through xsi:type or
            // a type alternative) - the fixed value is the whole content.
            if (decl.hasFixed && HasChildElements(element))
                throw XsdCompiler.Invalid("cvc-elt.5.2.2.1", "element " + decl.name.Local + " has a fixed value and must have no element children");
            // cvc-elt.5.1.1: where the value constraint supplies the content and
            // xsi:type the type, the one must be a valid default for the other (a type
            // alternative is no instance-specified type)
            if (xsiTypeText != null &&
                (decl.hasFixed || decl.hasDefault) &&
                !nilled &&
                !HasValueConstraintContent(element) &&
                !IsValidDefaultFor(run, decl, type, element))
                throw XsdCompiler.Invalid("cvc-elt.5.1.1", "the value constraint of element " +
                    decl.name.Local +
                    " is not a valid default for its xsi:type");
            // The clause has a case for simple content (compared by value, white space
            // normalised as the type says) and one for mixed content (the initial value
            // must match as it is written); xsi:type can also bring in an element-only
            // type, whose white space is not compared with anything
            XsdSimpleType? st = XsdComponentParser.SimpleContentType(type);
            if (decl.hasFixed &&
                (st != null || (type is XsdComplexType ct && ct.kind == XsdContentKind.Mixed)) &&
                !HasChildElements(element) &&
                ElementHasAnyText(element))
            {
                string content = ElementText(element);
                bool equal = FixedMatches(st, content, element, decl.@fixed, decl.valueConstraintScope, run.Schema.Version);
                if (extraFixed != null)
                    foreach (var alt in extraFixed)
                        equal = equal || FixedMatches(st, content, null, alt, null, run.Schema.Version);
                if (!equal)
                    throw XsdCompiler.Invalid("cvc-elt.5.2.2.2", "element " + decl.name.Local + " must equal its fixed value");
            }

            if (firstRecorded != null)
                for (int i = 0; i < firstRecorded.Length; i++)
                {
                    XsdIdentityConstraint constraint = decl.constraints[i];
                    if ("keyref".Equals(constraint.kind))
                        XsdIdentityValidator.CheckKeyref(run, constraint, element, ownScopes, firstRecorded[i]);
                }
        }
        finally
        {
            if (firstRecorded != null)
                foreach (var constraint in decl.constraints)
                    if ("keyref".Equals(constraint.kind))
                        run.CloseKeyrefHost(constraint.refer);
        }
    }

    /// <summary>
    /// go-xslt <code>validDefaultFor</code>: whether the value constraint of a
    /// declaration is a valid default for the type the element names with
    /// xsi:type (Element Default Valid (Immediate): 1.0 3.3.6, 1.1 3.3.6.2), as far
    /// as validating the element against the type has not decided it: that the
    /// value is valid for simple content was checked there, and so was that the
    /// particle of a mixed type is emptiable, since the element matched it without
    /// children. Element-only and empty content are no valid default; an atomic
    /// value must be in the lexical space as it stands, without the normalisation
    /// the element's own content gets (" x " is no xs:token).
    /// </summary>
    private static bool IsValidDefaultFor(XsdValidationRun run, XsdElementDecl decl, IXsdType? type, IXdmNode element)
    {
        if (type is XsdComplexType ct && ct.kind != XsdContentKind.Simple)
            return ct.kind == XsdContentKind.Mixed;
        // For a list or union the answer of the validation is kept
        XsdSimpleType? st = XsdComponentParser.SimpleContentType(type);
        if (st == null || st == XsdSimpleType.Absent || st.variety != XsdVariety.Atomic)
            return true;
        string value = ConstraintText(run, decl, element);
        return XsdWhiteSpace.Apply(st.EffectiveWhiteSpace(), value).Equals(value);
    }

    /// <summary>
    /// Whether element content equals a fixed value: in the value space of the
    /// simple content type if there is one, otherwise (mixed content, cvc-elt
    /// 5.2.2.2.1) as written, without normalisation.
    /// </summary>
    private static bool FixedMatches(XsdSimpleType? type, string content, IXdmNode? contentAt, string @fixed, IXdmNode? fixedScope, XsdVersion version)
    {
        if (type != null)
            return XsdSimpleTypeValidator.FixedEqual(type, content, contentAt, @fixed, fixedScope, version);
        return content.Equals(@fixed);
    }

    /// <summary>
    /// go-xslt <code>validateElementAgainst</code>: validate an element against
    /// an element declaration, honouring xsi:type, xsi:nil and the declaration's
    /// identity constraints.
    /// </summary>
    internal static void ValidateElementAgainst(XsdValidationRun run, XsdElementDecl decl, IXdmNode element, Dictionary<XsdName, KeyTable> scopes, List<string>? extraFixed)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        try
        {
            ValidateElementAgainstImpl(run, decl, element, scopes, extraFixed);
        }
        catch (XsdInvalidException ex)
        {
            throw Stamp(ex, element);
        }
    }

    /// <summary>
    /// go-xslt <code>validateElement</code>: validate a top-level (document)
    /// element against its global declaration, or "as a type" when it has no
    /// declaration but an explicit xsi:type.
    /// </summary>
    internal static void ValidateElement(XsdValidationRun run, IXdmNode element)
    {
        try
        {
            XsdName name = NameOf(element);
            XsdElementDecl? decl = run.Schema.elements.Get(name);
            if (decl == null)
            {
                // A document element with no governing declaration may still be
                // assessed against an explicit xsi:type (validation "as a type")
                string? xsiType = XsdNodes.AttrNS(element, XsdConstants.NsXsi, "type");
                if (xsiType != null)
                {
                    IXsdType type = ResolveInstanceType(run, element, xsiType);
                    run.EnterElement();
                    try
                    {
                        ValidateAgainstType(run, type, element, new(), null);
                    }
                    finally
                    {
                        run.LeaveElement();
                    }
                    return;
                }
                throw XsdCompiler.Invalid("cvc-elt.1", "element " + name + " is not declared");
            }
            if (decl.@abstract)
                throw XsdCompiler.Invalid("cvc-elt.2", "abstract element " + name + " cannot appear directly");
            ValidateElementAgainstImpl(run, decl, element, new(), null);
        }
        catch (XsdInvalidException ex)
        {
            throw Stamp(ex, element);
        }
    }

    /// <summary>
    /// Validate an element against a type ("validation as a type", the
    /// <code>[xsl:]type</code> episode of the bridge), the same assessment
    /// .validateElement makes for an undeclared element with an
    /// <code>xsi:type</code>.
    /// </summary>
    internal static void ValidateAsType(XsdValidationRun run, IXsdType type, IXdmNode element)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        try
        {
            run.EnterElement();
            try
            {
                ValidateAgainstType(run, type, element, new(), null);
            }
            finally
            {
                run.LeaveElement();
            }
        }
        catch (XsdInvalidException ex)
        {
            throw Stamp(ex, element);
        }
    }

    /// <summary>
    /// go-xslt <code>checkLateHints</code>: enforce XSD 1.0's rule on where
    /// schema location hints may appear (Structures section 4.3.2): an
    /// xsi:schemaLocation or xsi:noNamespaceSchemaLocation on an element is an
    /// error when an element or attribute in a namespace it addresses already
    /// appeared before that element within the validation root. A hint that
    /// repeats a namespace and location given earlier names nothing new and is no
    /// error. XSD 1.1 dropped the rule, so it is a no-op there.
    /// </summary>
    internal static XsdError? CheckLateHints(XsdSchema schema, IXdmNode root)
    {
        if (schema.IsXsd11)
            return null;
        // Optimisation: a hint on the validation root itself comes before everything and is never an
        // error, so without any xsi attribute below the document element (recorded by the parser)
        // there is nothing to check
        if (root.Root is XdmDocumentNode doc &&
            doc.HasDescendantAttributeNamespace(XsdConstants.NsXsi) == false)
            return null;
        HashSet<string> seen = new(); // namespaces of the elements and attributes so far
            HashSet<string> hinted = new(); // {namespace, location} pairs hinted so far
            List<IXdmNode> stack = new();
        // The namespace added to aSeen last: most elements and attributes are in
        // the namespace of the previous one, which needs no second hash lookup
        string? lastSeen = null;
        stack.Add(root);
        while (stack.Count != 0)
        {
            IXdmNode el = stack.RemoveLast();
            string? schemaLocation = XsdNodes.AttrNS(el, XsdConstants.NsXsi, "schemaLocation");
            string? noNS = XsdNodes.AttrNS(el, XsdConstants.NsXsi, "noNamespaceSchemaLocation");
            // Fast path: the lists are only needed for an element with a hint
            List<string>? addressedNS = schemaLocation == null && noNS == null ? null
                : new();
            List<string>? addressedLoc = addressedNS == null ? null : new();
            if (schemaLocation != null)
            {
                List<string> fields = XsdLexHelper.XmlFields(schemaLocation);
                for (int i = 0; i + 1 < fields.Count; i += 2)
                {
                    addressedNS!.Add(fields[i]);
                    addressedLoc!.Add(fields[i + 1]);
                }
            }
            if (noNS != null)
            {
                addressedNS!.Add("");
                addressedLoc!.Add(XsdLexical.TrimWhitespace(noNS));
            }
            int addressed = addressedNS == null ? 0 : addressedNS.Count;
            for (int i = 0; i < addressed; i++)
            {
                string ns = addressedNS![i];
                bool first = hinted.Add(ns + "\u0000" + addressedLoc![i]);
                if (first && seen.Contains(ns))
                    return new XsdError(el.Line, el.Column, "", "a schema location hint for namespace " +
                        XsdLexHelper.Quote(ns) +
                        " comes after an element or attribute in that namespace (XSD 1.0 section 4.3.2)", "", ElementPath(el), "", "");
            }
            string elementNS = el.Name!.NamespaceUri;
            if (!elementNS.Equals(lastSeen))
            {
                seen.Add(elementNS);
                lastSeen = elementNS;
            }
            int attrs = el.AttributeCount;
            for (int i = 0; i < attrs; i++)
            {
                string attrNS = el.GetAttributeAtIndex(i).Name!.NamespaceUri;
                if (!attrNS.Equals(lastSeen))
                {
                    seen.Add(attrNS);
                    lastSeen = attrNS;
                }
            }
            for (int i = el.ChildCount - 1; i >= 0; i--)
            {
                IXdmNode child = el.GetChildAtIndex(i);
                if (child.IsElement)
                    stack.Add(child);
            }
        }
        return null;
    }

    /// <summary>
    /// go-xslt <code>hintDocs</code>: read the schema documents referenced by the
    /// document element's xsi:schemaLocation / xsi:noNamespaceSchemaLocation. A
    /// hint that cannot be read is ignored, and so is one that names a document
    /// of the compiled set (it adds nothing; a document the compile read is not
    /// read again). The locations resolve against the schema's base directory, or
    /// the instance's own directory when the schema has none (the empty schema
    /// set).
    /// </summary>
    private static List<XsdSchemaSource> HintDocs(XsdSchema schema, IXdmNode root, string? instanceDir)
    {
        List<XsdSchemaSource> ret = new();
        string? baseDir = schema.baseDir != null ? schema.baseDir : instanceDir;
        if (baseDir == null)
            return ret;
        List<string> locations = new();
        string? schemaLocation = XsdNodes.AttrNS(root, XsdConstants.NsXsi, "schemaLocation");
        if (schemaLocation != null)
        {
            List<string> fields = XsdLexHelper.XmlFields(schemaLocation);
            for (int i = 0; i + 1 < fields.Count; i += 2)
                locations.Add(fields[i + 1]); // a known namespace may still gain declarations
        }
        string? noNS = XsdNodes.AttrNS(root, XsdConstants.NsXsi, "noNamespaceSchemaLocation");
        if (noNS != null)
            locations.Add(XsdLexical.TrimWhitespace(noNS));
        foreach (var location in locations)
        {
            string? path = XsdFileAccess.ResolveLocation(baseDir, location);
            if (path == null)
                continue;
            // Fast path: a document the compile read itself is part of the compiled
            // set (not for the empty schema set, where it becomes the entry document)
            if (schema.sourceDocs.Count != 0 && schema.loadedDocs.ContainsKey(path))
                continue;
            byte[]? bytes = schema.fileAccess.ReadFile(path);
            if (bytes == null)
                continue; // hints are hints
                    XsdSchemaSource source = XsdSchemaSource.OfBytes(bytes, path, Path.GetDirectoryName(path));
            if (!schema.IsCompiledDocument(source.ContentKey))
                ret.Add(source);
        }
        return ret;
    }

    /// <summary>
    /// The number of nested element levels of a tree, the root counting as one,
    /// by an iterative depth-first walk over the elements: the stack holds the
    /// open elements and, per element, the index of the next child to look at, so
    /// nothing is allocated per element. The walk stops as soon as the depth
    /// exceeds XsdValidationRun.MAX_DEPTH_BIG_STACK, the largest depth
    /// that is validated at all.
    /// </summary>
    internal static int ElementDepth(IXdmNode root)
    {
        IXdmNode[] open = new IXdmNode[64];
        int[] nextChild = new int[64];
        int top = 0;
        open[0] = root;
        int maxDepth = 1;
        while (top >= 0)
        {
            IXdmNode cur = open[top];
            int count = cur.ChildCount;
            int i = nextChild[top];
            while (i < count && !cur.GetChildAtIndex(i).IsElement)
                i++;
            if (i >= count)
            {
                open[top] = null!;
                top--;
                continue;
            }
            nextChild[top] = i + 1;
            top++;
            if (top == open.Length)
            {
                open = Arith.CopyOf(open, top * 2);
                nextChild = Arith.CopyOf(nextChild, top * 2);
            }
            open[top] = cur.GetChildAtIndex(i);
            nextChild[top] = 0;
            if (top + 1 > maxDepth)
            {
                maxDepth = top + 1;
                if (maxDepth > XsdValidationRun.MaxDepthBigStack)
                    return maxDepth;
            }
        }
        return maxDepth;
    }

    /// <summary>
    /// The element depth of a subtree for the choice of the stack in
    /// BiConsumer), from the
    /// maximum element depth the tree builder recorded for the document where it
    /// is known (XdmDocumentNode.getMaxElementDepth()), else from
    /// .elementDepth(IXdmNode). The recorded value minus the element
    /// ancestors of the root is exact for the document element and an upper
    /// bound for a deeper root; such a bound is only used if it does not exceed
    /// XsdValidationRun.MAX_DEPTH, so the decision is the same as with
    /// the walk.
    /// </summary>
    internal static int ElementDepthForStack(IXdmNode root)
    {
        if (root.Root is XdmDocumentNode doc)
        {
            int docDepth = doc.MaxElementDepth;
            if (docDepth > 0)
            {
                int ancestors = 0;
                for (IXdmNode? cur = root.Parent; cur != null; cur = cur.Parent)
                    if (cur.IsElement)
                        ancestors++;
                int bound = docDepth - ancestors;
                if (ancestors == 0 || bound <= XsdValidationRun.MaxDepth)
                    return bound;
            }
        }
        return ElementDepth(root);
    }

    /// <summary>
    /// Validate the document element (or the root of a subtree) of an instance,
    /// on a thread with a big stack if it is nested deeper than
    /// XsdValidationRun.MAX_DEPTH levels. go-xslt relies on its growable
    /// stack for this; a Java thread has a fixed one.
    /// </summary>
    internal static void ValidateRoot(XsdValidationRun run, IXdmNode root)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ValidateRoot(run, root, XsdInstanceValidator.ValidateElement);
    }

    /// <summary>
    /// IXdmNode) with the assessment of
    /// the root given: its declaration (.validateElement) or a type
    /// (.validateAsType).
    /// </summary>
    internal static void ValidateRoot(XsdValidationRun run, IXdmNode root, Action<XsdValidationRun, IXdmNode> assess)
    {
        int depth = ElementDepthForStack(root);
        if (depth <= XsdValidationRun.MaxDepth)
        {
            run.SetMaxDepth(XsdValidationRun.MaxDepth);
            assess(run, root);
            return;
        }
        if (depth > XsdValidationRun.MaxDepthBigStack)
            throw new XsdUnsupportedException("instance elements nested deeper than " +
                XsdValidationRun.MaxDepthBigStack +
                " levels");
        run.SetMaxDepth(XsdValidationRun.MaxDepthBigStack);
        Wrapper<Exception> failure = new();
        var thread = new Thread(() =>
        {
            try
            {
                assess(run, root);
            }
            catch (Exception ex)
            {
                failure.Set(ex);
            }
        }, (int)BigStackBytes) { Name = "xsd-deep-instance" };
        thread.Start();
        try
        {
            thread.Join();
        }
        catch (ThreadInterruptedException ex)
        {
            Thread.CurrentThread.Interrupt();
            throw new XsdUnsupportedException("validation interrupted", ex);
        }
        if (failure.Get() is { } thrown)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(thrown);
    }

    /// <summary>Validate the validation root of an instance.</summary>
    private static XsdValidationResult ValidateDocument(XsdSchema schemaIn, IXdmNode? document, IXdmNode? root, string? instanceDir, XsdValidationOptions? options, Wrapper<XsdValidationRun>? runHolder)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        XsdSchema schema = schemaIn;
        if (root == null)
            return XsdValidationResult.CreateInvalid(XsdError.Of("", "no document element"));
        // xsi:schemaLocation hints on the document element may supply schema
        // documents beyond the compiled set; they can only add components, and a
        // broken hint never invalidates the instance. Only if asked for: the
        // instance decides which files they read. Hints that name only documents
        // of the compiled set cause no second compile (go-xslt withHints)
        bool followHints = options != null ? options.IsFollowSchemaLocationHints
            : XsdValidationOptions.DefaultFollowSchemaLocationHints;
        List<XsdSchemaSource> hinted = followHints ? HintDocs(schema, root, instanceDir)
                                                                                                                                : new();
        if (hinted.Count != 0)
        {
            List<XsdSchemaSource> merged = new(schema.sourceDocs);
            merged.AddRange(hinted);
            try
            {
                schema = new XsdCompiler(schema.version, new XsdCompileOptions().SetFileAccess(schema.fileAccess)).Compile(merged);
            }
            catch (Exception ex) when (ex is XsdInvalidException || ex is XsdUnsupportedException)
            {
                // keeps the schema without the hints
            }
        }
        XsdError? lateHint = CheckLateHints(schema, root);
        if (lateHint != null)
            return XsdValidationResult.CreateInvalid(lateHint);
        XsdValidationRun run = new XsdValidationRun(schema, document);
        if (runHolder != null)
        {
            run.EnableNodeTypes();
            run.EnableNodeDeclarations();
            runHolder.Set(run);
        }
        XsdErrorCollector? collector = options == null ? null : new XsdErrorCollector(options.MaxErrors);
        string language = options == null ? "" : options.Language;
        if (collector != null)
            run.SetCollector(collector);
        try
        {
            try
            {
                ValidateRoot(run, root);
            }
            catch (XsdInvalidException ex)
            {
                Soft(run, ex, root);
            }
            catch (XsdErrorCollector.Stopped)
            {
                // the limit is reached: the list is complete
            }
            catch (XsdUnsupportedException)
            {
                // Once an error is known, anything further the walk trips over must not
                // turn that verdict into "no verdict": the instance IS invalid, the
                // list just ends early
                if (collector == null || collector.Count == 0)
                    throw;
            }
            if (collector != null && collector.Count > 0)
                return new XsdValidationResult(false, collector.GetSorted(language));
            run.CheckIDRefs();
        }
        catch (XsdInvalidException ex)
        {
            return XsdValidationResult.CreateInvalid(ex.Error);
        }
        catch (XsdErrorCollector.Stopped)
        {
            return new XsdValidationResult(false, collector!.GetSorted(language));
        }
        return XsdValidationResult.CreateValid();
    }

    /// <summary>
    /// go-xslt <code>Schema.ValidateOpts</code> for an instance file. Not
    /// well-formed input is invalid.
    /// </summary>
    internal static XsdValidationResult Validate(XsdSchema schema, string instance, XsdValidationOptions options)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        IXdmNode document;
        try
        {
            document = ParseFile(instance);
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or IOException or UnauthorizedAccessException)
        {
            return XsdValidationResult.CreateInvalid(XsdError.Of("", "instance not well-formed: " + ex.Message));
        }
        var absolute = Path.GetFullPath(instance);
        return ValidateDocument(schema, document, XsdNodes.RootElement(document), Path.GetDirectoryName(absolute), options, null);
    }

    /// <summary>Read an instance file with the locations of its nodes, its system id the file's URI.</summary>
    private static IXdmNode ParseFile(string path)
    {
        var absolute = Path.GetFullPath(path);
        using var stream = File.OpenRead(absolute);
        return XdmParser.Parse(stream, true, new Uri(absolute).AbsoluteUri);
    }

    /// <summary>go-xslt <code>Schema.ValidateOpts</code> for instance text.</summary>
    internal static XsdValidationResult ValidateText(XsdSchema schema, string instance, XsdValidationOptions? options)
    {
        IXdmNode document;
        try
        {
            document = XdmParser.Parse(instance, true);
        }
        catch (System.Xml.XmlException ex)
        {
            return XsdValidationResult.CreateInvalid(XsdError.Of("", "instance not well-formed: " + ex.Message));
        }
        return ValidateDocument(schema, document, XsdNodes.RootElement(document), null, options, null);
    }

    private static void CollectNodeTypesRecursive(IXdmNode element, List<int> path, Dictionary<IXdmNode, IXsdType> types, Dictionary<IXdmNode, XsdElementDecl> decls, XsdSchemaView view, List<XsdNodeType> target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        IXsdTypeDefinitionView? type = view.TypeDef(types.GetValueOrDefault(element));
        if (type != null)
        {
            XsdElementDecl? decl = decls.GetValueOrDefault(element);
            target.Add(new XsdNodeType(path.Clone(), null, type, decl == null ? null : view.Element(decl)));
        }
        int attrs = element.AttributeCount;
        for (int i = 0; i < attrs; i++)
        {
            IXdmNode attr = element.GetAttributeAtIndex(i);
            IXsdTypeDefinitionView? attrType = view.TypeDef(types.GetValueOrDefault(attr));
            if (attrType != null)
                target.Add(new XsdNodeType(path.Clone(), NameOf(attr), attrType, null));
        }
        int elementIndex = 0;
        int count = element.ChildCount;
        for (int i = 0; i < count; i++)
        {
            IXdmNode child = element.GetChildAtIndex(i);
            if (child.IsElement)
            {
                path.Add((elementIndex++));
                CollectNodeTypesRecursive(child, path, types, decls, view, target);
                path.RemoveLast();
            }
        }
    }

    /// <summary>
    /// The 0-based element-only positions from the root of the tree down to an
    /// element, as XsdNodeType.elementPath() gives them: the document
    /// element is <code>[0]</code>, and so is a parentless element.
    /// </summary>
    private static List<int> ElementPositionPath(IXdmNode element)
    {
        List<int> reversed = new();
        IXdmNode cur = element;
        for (IXdmNode? parent = cur.Parent; parent != null; cur = parent, parent = cur.Parent)
        {
            int index = 0;
            int count = parent.ChildCount;
            for (int i = 0; i < count; i++)
            {
                IXdmNode sibling = parent.GetChildAtIndex(i);
                if (sibling == cur)
                    break;
                if (sibling.IsElement)
                    index++;
            }
            reversed.Add((index));
        }
        // A parentless element stands where the document element would
        if (cur.IsElement)
            reversed.Add((0));
        List<int> ret = new(reversed.Count);
        for (int i = reversed.Count - 1; i >= 0; i--)
            ret.Add(reversed[i]);
        return ret;
    }

    /// <summary>
    /// Validate the validation root of an instance and record the governing type
    /// of every element and attribute below it.
    /// </summary>
    private static XsdAssessment Assess(XsdSchema schema, IXdmNode? document, IXdmNode? root, string? instanceDir, XsdValidationOptions options)
    {
        Wrapper<XsdValidationRun> runHolder = new();
        XsdValidationResult result = ValidateDocument(schema, document, root, instanceDir, options, runHolder);
        List<XsdNodeType> nodeTypes = new();
        XsdValidationRun? run = runHolder.Get();
        // No run if the validation stopped before (e.g. a misplaced schema location hint)
        if (run != null && root != null)
            CollectNodeTypesRecursive(root, ElementPositionPath(root), run.NodeTypes!, run.NodeDeclarations!, run.Schema.View, nodeTypes);
        return new XsdAssessment(result, nodeTypes);
    }

    /// <summary>
    /// Validate instance text and record the governing type of every element
    /// and attribute.
    /// </summary>
    internal static XsdAssessment AssessText(XsdSchema schema, string instance, XsdValidationOptions options)
    {
        IXdmNode document;
        try
        {
            document = XdmParser.Parse(instance, true);
        }
        catch (System.Xml.XmlException ex)
        {
            return new XsdAssessment(XsdValidationResult.CreateInvalid(XsdError.Of("", "instance not well-formed: " +
                ex.Message)), new());
        }
        return Assess(schema, document, XsdNodes.RootElement(document), null, options);
    }

    /// <summary>
    /// The tree a validation of a caller's node reads: the node itself if its
    /// tree is numbered in document order, otherwise the copy of the node in a
    /// numbered copy of its tree. The validation reads the document order
    /// (identity constraints), and numbering the caller's tree on demand would
    /// write to it without synchronisation, while another thread may read it.
    /// </summary>
    private static IXdmNode GetReadableNode(IXdmNode node)
    {
        if (!node.IsDocument && !node.IsElement)
            throw new ArgumentException("Only a document or an element node can be validated, not a " +
                node.Kind +
                " node");
        if (node.IsDocumentOrderAssigned)
            return node;
        Wrapper<IXdmNode> copy = new();
        XsdNodes.CopyTreeOf(node, copy);
        return copy.Get()!;
    }

    /// <summary>
    /// The directory of an instance node for the schema location hints: that of
    /// its base URI if it is a <code>file:</code> URI.
    /// </summary>
    private static string? GetInstanceDir(IXdmNode? root)
    {
        if (root == null)
            return null;
        string? baseUri = FnAccessor.GetBaseUri(root);
        if (baseUri == null || !baseUri.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            return Path.GetDirectoryName(Path.GetFullPath(new Uri(baseUri).LocalPath));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Validate a parsed instance: a document node (from its document element) or
    /// an element (the validation root). The tree is only read.
    /// </summary>
    internal static XsdValidationResult ValidateNode(XsdSchema schema, IXdmNode node, XsdValidationOptions options)
    {
        IXdmNode own = GetReadableNode(node);
        IXdmNode? root = XsdNodes.RootElement(own);
        return ValidateDocument(schema, own.OwnerDocument, root, GetInstanceDir(root), options, null);
    }

    /// <summary>
    /// XsdValidationOptions) that also
    /// records the governing type of every element and attribute below the
    /// validation root.
    /// </summary>
    internal static XsdAssessment AssessNode(XsdSchema schema, IXdmNode node, XsdValidationOptions options)
    {
        IXdmNode own = GetReadableNode(node);
        IXdmNode? root = XsdNodes.RootElement(own);
        return Assess(schema, own.OwnerDocument, root, GetInstanceDir(root), options);
    }
}
