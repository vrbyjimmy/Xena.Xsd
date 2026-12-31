// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
namespace Xena.Xsd;

/// <summary>
/// Options of an instance validation (go-xslt <code>ValidateRequest.Language</code>
/// and <code>ValidateRequest.MaxErrors</code>, which do not change the verdict), and
/// whether the <code>xsi:schemaLocation</code> hints of the instance are followed.
/// </summary>
public sealed class XsdValidationOptions
{
    /// <summary>
    /// The default of .setFollowSchemaLocationHints(boolean): hints are not followed, so that
    /// an untrusted instance cannot make the validator read files.
    /// </summary>
    public const bool DefaultFollowSchemaLocationHints = false;

    private string language = "";
    private int maxErrors = 0;
    private bool followSchemaLocationHints = DefaultFollowSchemaLocationHints;

    /// <summary>Create options with the default settings.</summary>
    public XsdValidationOptions()
    {}

    /// <summary>Get the preferred language of messages.</summary>
    public string Language => this.language;

    /// <summary>
    /// Select the wording of the diagnostics that carry <code>msg:message</code>
    /// entries (failed assertions, content-model errors of declarations and
    /// groups, missing required attributes): the entry in that language (exact,
    /// then its primary subtag), else one without <code>xml:lang</code>, else the
    /// first. The language only selects wording; it never changes the verdict.
    /// </summary>
    public XsdValidationOptions SetLanguage(string language)
    {
        ValueEnforcer.NotNull(language, "Language");
        this.language = language;
        return this;
    }

    /// <summary>Get the maximum number of errors reported.</summary>
    public int MaxErrors => this.maxErrors;

    /// <summary>Stop the validation after that many errors.</summary>
    public XsdValidationOptions SetMaxErrors(int maxErrors)
    {
        ValueEnforcer.IsGE0(maxErrors, "MaxErrors");
        this.maxErrors = maxErrors;
        return this;
    }

    /// <summary>Check whether schema location hints are followed.</summary>
    public bool IsFollowSchemaLocationHints => this.followSchemaLocationHints;

    /// <summary>
    /// Follow the schema location hints on the document element of the instance
    /// (XSD 1.0 section 4.3.2): the schema documents they name are added to the
    /// compiled schema for this validation. They are read through the
    /// XsdFileAccess the schema was compiled with (local files only,
    /// never the network), so the instance decides which files are read; switch
    /// this on only for trusted instances or with a confined file access. The
    /// position rule of hints is checked either way.
    /// </summary>
    public XsdValidationOptions SetFollowSchemaLocationHints(bool followSchemaLocationHints)
    {
        this.followSchemaLocationHints = followSchemaLocationHints;
        return this;
    }
}
