using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using DWSIM.Localization;

namespace DWSIM.UI.Shared.Avalonia;

/// <summary>
/// Translates the texts of the interface as the controls show them: when a control is loaded, and
/// whenever one of its texts changes afterwards, a text that has an entry of its own in the catalogs
/// (an entry without a key, which only the interface sources produce) is replaced by its
/// translation. The windows and editors keep their English literals, and the catalogs carry them.
/// The value is set with SetCurrentValue, so a binding stays in place.
/// Text boxes, the cells of data grids and every control under one marked with
/// <see cref="NoTranslateProperty"/> keep their texts: they show what the user typed or the
/// names of the user's objects.
/// </summary>
public static class UiTranslator
{
    /// <summary>
    /// Leaves the texts of this control and of everything under it as they are (lists of object
    /// names, compound names, user notes).
    /// </summary>
    public static readonly AttachedProperty<bool> NoTranslateProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("NoTranslate", typeof(UiTranslator), inherits: true);

    public static bool GetNoTranslate(Control control) => control.GetValue(NoTranslateProperty);

    public static void SetNoTranslate(Control control, bool value) => control.SetValue(NoTranslateProperty, value);

    private static bool _installed;
    private static readonly List<Action<Control>> _extraHandlers = new();
    [ThreadStatic] private static bool _busy;

    /// <summary>True once <see cref="Install"/> has hooked the controls.</summary>
    public static bool Installed => _installed;

    /// <summary>
    /// Hooks the controls of the whole application. It does nothing when the interface is in
    /// English, so the English interface doesn't change at all.
    /// </summary>
    public static void Install()
    {
        if (_installed || L10n.Language == L10n.SourceLanguage) return;
        _installed = true;

        Control.LoadedEvent.AddClassHandler<Control>((c, _) => TranslateLoaded(c), RoutingStrategies.Direct, handledEventsToo: true);

        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((c, _) => OnChanged(c, TextBlock.TextProperty));
        ContentControl.ContentProperty.Changed.AddClassHandler<ContentControl>((c, _) => OnChanged(c, ContentControl.ContentProperty));
        HeaderedContentControl.HeaderProperty.Changed.AddClassHandler<HeaderedContentControl>((c, _) => OnChanged(c, HeaderedContentControl.HeaderProperty));
        HeaderedItemsControl.HeaderProperty.Changed.AddClassHandler<HeaderedItemsControl>((c, _) => OnChanged(c, HeaderedItemsControl.HeaderProperty));
        HeaderedSelectingItemsControl.HeaderProperty.Changed.AddClassHandler<HeaderedSelectingItemsControl>((c, _) => OnChanged(c, HeaderedSelectingItemsControl.HeaderProperty));
        Window.TitleProperty.Changed.AddClassHandler<Window>((c, _) => OnChanged(c, Window.TitleProperty));
        TextBox.WatermarkProperty.Changed.AddClassHandler<TextBox>((c, _) => OnChanged(c, TextBox.WatermarkProperty));
        ToolTip.TipProperty.Changed.AddClassHandler<Control>((c, _) => OnChanged(c, ToolTip.TipProperty));
    }

    /// <summary>
    /// Runs for every control that is loaded, after the texts of the control itself are translated:
    /// the application uses it for the controls this library doesn't reference (the columns of the
    /// data grids).
    /// </summary>
    public static void AddHandler(Action<Control> handler) => _extraHandlers.Add(handler);

    /// <summary>The translation of an interface text, or null when the catalogs don't have one.</summary>
    public static string? Lookup(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        // the code translated it already: "Data" is the translation of "Date", not the English "Data"
        if (L10n.IsTranslation(text!) || L10n.IsTranslation(text!.Trim())) return null;
        if (L10n.TryTranslate(text!, out var t) && !string.IsNullOrEmpty(t) && t != text) return t;
        // a label often comes with the colon or the spaces of its layout: "Pressure:" or " Pressure "
        var trimmed = text!.Trim();
        var colon = trimmed.EndsWith(":", StringComparison.Ordinal);
        var core = colon ? trimmed.Substring(0, trimmed.Length - 1).TrimEnd() : trimmed;
        if (core.Length == 0 || (core == text && !colon) || L10n.IsTranslation(core)) return null;
        if (!L10n.TryTranslate(core, out t) || string.IsNullOrEmpty(t) || t == core) return null;
        var start = text.IndexOf(trimmed, StringComparison.Ordinal);
        return text.Substring(0, start) + t + (colon ? ":" : "") + text.Substring(start + trimmed.Length);
    }

    private static void OnChanged(Control c, AvaloniaProperty property)
    {
        if (_busy || !c.IsLoaded) return;
        TranslateProperty(c, property);
    }

    private static void TranslateLoaded(Control c)
    {
        switch (c)
        {
            case TextBox tb:
                TranslateProperty(tb, TextBox.WatermarkProperty);
                break;
            case TextBlock t:
                TranslateProperty(t, TextBlock.TextProperty);
                if (t.Inlines != null)
                    foreach (var inline in t.Inlines)
                        if (inline is Run run && Lookup(run.Text) is string rt && !Excluded(t)) run.Text = rt;
                break;
            case Window w:
                TranslateProperty(w, Window.TitleProperty);
                break;
        }
        if (c is HeaderedContentControl hc) TranslateProperty(hc, HeaderedContentControl.HeaderProperty);
        if (c is HeaderedItemsControl hi) TranslateProperty(hi, HeaderedItemsControl.HeaderProperty);
        if (c is HeaderedSelectingItemsControl hs) TranslateProperty(hs, HeaderedSelectingItemsControl.HeaderProperty);
        if (c is ContentControl cc) TranslateProperty(cc, ContentControl.ContentProperty);
        TranslateProperty(c, ToolTip.TipProperty);
        foreach (var h in _extraHandlers)
        {
            try { h(c); } catch { /* a handler mustn't break the window */ }
        }
    }

    private static void TranslateProperty(Control c, AvaloniaProperty property)
    {
        if (c.GetValue(property) is not string text) return;
        var translated = Lookup(text);
        if (translated == null || Excluded(c)) return;
        _busy = true;
        try { c.SetCurrentValue(property, translated); }
        finally { _busy = false; }
    }

    /// <summary>
    /// True when the control shows the user's data: a text box, a data grid cell, a marked control,
    /// or an item of a list whose items aren't all interface texts (a list of object names or
    /// compounds, as opposed to the options of a setting).
    /// </summary>
    public static bool Excluded(Control c)
    {
        if (c.GetValue(NoTranslateProperty)) return true;
        foreach (var v in c.GetSelfAndVisualAncestors())
        {
            if (v is TextBox && !ReferenceEquals(v, c)) return true;
            var name = v.GetType().Name;
            if (name == "DataGridCell" || name == "DataGridRow") return true;
            if (v is Control vc && vc.GetValue(NoTranslateProperty)) return true;
            if (v is ItemsControl ic && !ReferenceEquals(v, c) && HoldsData(ic)) return true;
        }
        // the items of a drop-down live in a popup: their way up to the list is the logical tree
        foreach (var l in c.GetLogicalAncestors())
            if (l is ItemsControl ic && HoldsData(ic)) return true;
        return false;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemsControl, Tuple<int, bool>> _lists = new();

    /// <summary>True when a string item of the list isn't an interface text.</summary>
    private static bool HoldsData(ItemsControl ic)
    {
        var count = ic.ItemCount;
        if (_lists.TryGetValue(ic, out var known) && known.Item1 == count) return known.Item2;
        var data = false;
        foreach (var item in ic.Items)
        {
            if (item is string s && !string.IsNullOrWhiteSpace(s) && Lookup(s) == null) { data = true; break; }
        }
        _lists.Remove(ic);
        _lists.Add(ic, Tuple.Create(count, data));
        return data;
    }
}
