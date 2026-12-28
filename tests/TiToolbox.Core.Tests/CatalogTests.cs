using Microsoft.Win32;
using TiToolbox.Core.Platform;
using TiToolbox.Core.Tweaks;

namespace TiToolbox.Core.Tests;

/// <summary>Switches the real toggles, with a temporary key standing in for the registry.</summary>
[Collection("Registry")]
public sealed class CatalogTests : IDisposable
{
    private readonly string _sandbox = $@"Software\TiToolbox.Tests\{Guid.NewGuid():N}";
    private readonly TweakEngine _engine = new();

    public CatalogTests() => RegistryRoot.Sandbox = _sandbox;

    public void Dispose()
    {
        RegistryRoot.Sandbox = null;
        Registry.CurrentUser.DeleteSubKeyTree(_sandbox, throwOnMissingSubKey: false);
    }

    private static bool OnlyRegistry(Tweak tweak) =>
        tweak.Operations.All(o => o is RegistryOperation or RegistryKeyOperation or AnimationOperation);

    private static Tweak Find(string key) => TweakCatalog.All.Single(t => t.Key == key);

    public static TheoryData<string> Keys() => new(TweakCatalog.All.Where(OnlyRegistry).Select(t => t.Key));

    /// <summary>Every value in the sandbox, as text.</summary>
    private List<string> Values()
    {
        List<string> found = [];
        using RegistryKey? root = Registry.CurrentUser.OpenSubKey(_sandbox);
        if (root is not null) Read(root);
        return found;

        void Read(RegistryKey key)
        {
            foreach (string name in key.GetValueNames())
            {
                object value = key.GetValue(name)!;
                found.Add($"{key.Name}[{name}]={key.GetValueKind(name)}:{(value is byte[] bytes ? Convert.ToHexString(bytes) : value)}");
            }
            foreach (string name in key.GetSubKeyNames())
            {
                using RegistryKey child = key.OpenSubKey(name)!;
                Read(child);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task Toggle_switches_both_ways_and_repeats(string key)
    {
        Tweak tweak = Find(key);
        List<string>? off = null, on = null;
        for (int round = 0; round < 3; round++)
        {
            Assert.Null((await _engine.SetAsync(tweak, false)).Error);
            Assert.False(_engine.IsOn(tweak));
            Assert.Equal(off ??= Values(), Values());

            Assert.Null((await _engine.SetAsync(tweak, true)).Error);
            Assert.True(_engine.IsOn(tweak));
            Assert.Equal(on ??= Values(), Values());
        }
        Assert.NotEqual(off, on);
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task Failed_change_leaves_every_value_as_it_was(string key)
    {
        Tweak tweak = Find(key);
        foreach (bool start in new[] { true, false })
        {
            Assert.Null((await _engine.SetAsync(tweak, start)).Error);
            List<string> before = Values();
            Tweak failing = tweak with { Operations = [.. tweak.Operations, new FailingOperation()] };
            Assert.False((await _engine.SetAsync(failing, !start)).Succeeded);
            Assert.Equal(before, Values());
            Assert.Equal(start, _engine.IsOn(tweak));
        }
    }

    [Fact]
    public async Task Interface_toggles_do_not_change_each_other()
    {
        Tweak[] tweaks = [.. TweakCatalog.All.Where(t => t.Group >= TweakGroup.Interface)];
        Assert.All(tweaks, t => Assert.True(OnlyRegistry(t)));
        foreach (bool on in new[] { true, false })
        {
            foreach (Tweak tweak in tweaks) await _engine.SetAsync(tweak, on);
            Assert.All(tweaks, t => Assert.Equal(on, _engine.IsOn(t)));
        }
    }

    [Fact]
    public void Untouched_Windows_shows_its_own_defaults()
    {
        string[] offByDefault = ["VerboseStatus", "StartMostUsed", "ClassicMenu", "FileExtensions", "HiddenFiles", "CompactView", "ItemCheckBoxes", "OpenToThisPc"];
        IEnumerable<string> off = TweakCatalog.All.Where(t => t.Group >= TweakGroup.Interface && !_engine.IsOn(t)).Select(t => t.Key);
        Assert.Equal(offByDefault.Order(), off.Order());
    }

    [Fact]
    public async Task Animations_keep_the_other_visual_effects()
    {
        const string desktop = @"User\Control Panel\Desktop";
        using RegistryKey key = Registry.CurrentUser.CreateSubKey($@"{_sandbox}\{desktop}");
        key.SetValue("UserPreferencesMask", Convert.FromHexString("9012038010000000"), RegistryValueKind.Binary);
        Assert.False(_engine.IsOn(Find("Animations")));

        await _engine.SetAsync(Find("Animations"), true);
        Assert.Equal("9E1E038012000000", Convert.ToHexString((byte[])key.GetValue("UserPreferencesMask")!));
        await _engine.SetAsync(Find("Animations"), false);
        Assert.Equal("9012038010000000", Convert.ToHexString((byte[])key.GetValue("UserPreferencesMask")!));
    }

    [Fact]
    public async Task Turning_recent_items_off_does_not_erase_them()
    {
        await _engine.SetAsync(Find("RecentItems"), false);
        Assert.DoesNotContain(Values(), v => v.Contains("ClearRecentDocsOnExit"));
    }

    private sealed class FailingOperation : TweakOperation
    {
        public override bool Matches(bool on) => true;
        public override void Apply(bool on) => throw new InvalidOperationException("broken");
        public override Action Capture() => () => { };
    }
}
