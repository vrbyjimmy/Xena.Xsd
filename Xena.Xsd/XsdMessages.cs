// Licensed under the Apache License, Version 2.0 (see LICENSE and NOTICE): a .NET port of phoxtrot, Copyright 2026 Philip Helger.
using Xena.XPath.Xdm;

namespace Xena.Xsd;

/// <summary>
/// Reading of the <code>msg:message</code> convention (go-xslt
/// <code>assertMessages</code> in <code>messages.go</code>) and the choice of
/// the wording of an error by language. The convention affects
/// XsdError.message() and XsdError.rule() only, never the
/// verdict; appinfo content in any other namespace is ignored.
/// </summary>
sealed class XsdMessages
{
    private static readonly XsdMessages Instance = new XsdMessages();

    private XsdMessages()
    {}



    internal static List<XsdMessage> MessagesOf(IXdmNode node)
    {
        List<XsdMessage> ret = new();
        foreach (var ann in XsdNodes.Children(node))
        {
            if (!XsdNodes.IsXS(ann, "annotation"))
                continue;
            foreach (var info in XsdNodes.Children(ann))
            {
                if (!XsdNodes.IsXS(info, "appinfo"))
                    continue;
                foreach (var msg in XsdNodes.Children(info))
                {
                    if (!msg.IsElement ||
                        !XsdConstants.NsMessages.Equals(XsdNodes.NamespaceUri(msg)) ||
                        !"message".Equals(XsdNodes.LocalName(msg)))
                        continue;
                    string lang = XsdNodes.AttrNS(msg, XsdConstants.NsXml, "lang");
                    ret.Add(new XsdMessage(XsdNodes.AttrOrEmpty(msg, "rule"), lang == null ? "" : lang.Strip(), msg.StringValue .Strip(), XsdNodes.AttrOrEmpty(msg, "on")));
                }
            }
        }
        return ret;
    }

    /// <summary>
    /// go-xslt <code>pickMessage</code>: replace the generic text of an error by
    /// the best <code>msg:message</code>: the one in the language (exact, then
    /// primary subtag), else one without <code>xml:lang</code>, else the first.
    /// </summary>
    internal static XsdError PickMessage(XsdError error, List<XsdMessage> messages, string language)
    {
        if (messages.IsEmpty)
            return error;
        string lang = language.ToLowerInvariant(CultureInfo.Root);
        XsdMessage pick = null;
        if (!lang.IsEmpty)
        {
            int dash = lang.IndexOf('-');
            string primary = dash < 0 ? lang : lang[0..dash];
            foreach (var msg in messages)
                if (msg.Lang .ToLowerInvariant(CultureInfo.Root).Equals(lang))
                {
                    pick = msg;
                    break;
                }
            if (pick == null)
                foreach (var msg in messages)
                {
                    string msgLang = msg.Lang .ToLowerInvariant(CultureInfo.Root);
                    if (msgLang.Equals(primary) || (!msgLang.IsEmpty && msgLang.StartsWith(primary + "-", StringComparison.Ordinal)))
                    {
                        pick = msg;
                        break;
                    }
                }
        }
        if (pick == null)
            foreach (var msg in messages)
                if (msg.Lang .IsEmpty)
                {
                    pick = msg;
                    break;
                }
        if (pick == null)
            pick = messages.FirstOrNull;
        return new XsdError(error.Line, error.Column, error.Code, pick.Text().IsEmpty ? error.Message : pick.Text(), pick.Rule, error.Path(), error.Kind, error.Particle());
    }
}
