using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TiToolbox.Core.Language;

namespace TiToolbox.Services;

public static class Dialogs
{
    // WinUI throws when a second dialog opens over another.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<bool> ConfirmAsync(string title, object content, string action)
    {
        ContentDialog dialog = Create(title, content);
        dialog.PrimaryButtonText = action;
        dialog.CloseButtonText = Loc.T("Cancel");
        dialog.DefaultButton = ContentDialogButton.Close;
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>Asks for a password to confirm. Null when cancelled.</summary>
    public static async Task<string?> AskPasswordAsync(string title, string text, string action)
    {
        PasswordBox password = new() { Header = Loc.T("Password") };
        StackPanel content = new() { Spacing = 16, Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, password } };
        return await ConfirmAsync(title, content, action) ? password.Password : null;
    }

    public static Task ShowAsync(string title, string text)
    {
        ContentDialog dialog = Create(title, text);
        dialog.CloseButtonText = Loc.T("OK");
        return ShowAsync(dialog);
    }

    private static ContentDialog Create(string title, object content) => new()
    {
        Title = title,
        Content = content is string text ? new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } : content,
        Language = Loc.Tag,
        XamlRoot = App.Window.Content.XamlRoot,
        RequestedTheme = ((FrameworkElement)App.Window.Content).RequestedTheme,
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
    };

    private static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        await Gate.WaitAsync();
        try { return await dialog.ShowAsync(); }
        finally { Gate.Release(); }
    }
}
