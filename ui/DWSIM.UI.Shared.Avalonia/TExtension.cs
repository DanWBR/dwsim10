using System;
using Avalonia.Markup.Xaml;
using DWSIM.Localization;

namespace DWSIM.UI.Shared.Avalonia;

/// <summary>
/// <c>{l:T 'Pressure'}</c> in AXAML (with <c>xmlns:l="using:DWSIM.UI.Shared.Avalonia"</c>): the
/// translation of the text in the language of the interface. A quote inside the text is written
/// twice ('Don''t save'). Plain literals are translated too when the window loads
/// (<see cref="UiTranslator"/>); the extension is for the places that the translator leaves
/// alone, such as a property it doesn't watch.
/// </summary>
public class TExtension : MarkupExtension
{
    public TExtension() { }

    public TExtension(string text) { Text = text; }

    public string Text { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => L10n.T(Text);
}
