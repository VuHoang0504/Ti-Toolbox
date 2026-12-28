using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

namespace TiToolbox.Controls;

/// <summary>
/// A clickable settings card that screen readers can activate too. The toolkit's own
/// card fails with an invalid cast when it is invoked through UI Automation.
/// </summary>
public sealed partial class LinkCard : SettingsCard
{
    public event EventHandler? Activated;

    public LinkCard()
    {
        IsClickEnabled = true;
        Click += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed partial class Peer(LinkCard owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => nameof(LinkCard);
        protected override string GetNameCore() => owner.Header as string ?? base.GetNameCore();
        protected override object GetPatternCore(PatternInterface pattern) =>
            pattern == PatternInterface.Invoke ? this : base.GetPatternCore(pattern);

        public void Invoke() => owner.DispatcherQueue.TryEnqueue(() => owner.Activated?.Invoke(owner, EventArgs.Empty));
    }
}
