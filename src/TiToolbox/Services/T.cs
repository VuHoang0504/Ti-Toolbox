using Microsoft.UI.Xaml.Markup;
using TiToolbox.Core.Language;

namespace TiToolbox.Services;

/// <summary>Translated text in XAML: {services:T Key='Sign out'}.</summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class T : MarkupExtension
{
    public string Key { get; set; } = "";
    protected override object ProvideValue() => Loc.T(Key);
}
