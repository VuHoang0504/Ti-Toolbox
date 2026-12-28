using Microsoft.Win32;
using TiToolbox.Core.Tweaks;

namespace TiToolbox.Core.Tests;

[Collection("Registry")]
public sealed class TweakTests : IDisposable
{
    private readonly string _path = $@"Software\TiToolbox.Tests\{Guid.NewGuid():N}";
    private readonly TweakEngine _engine = new();

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);
        using (RegistryKey? parent = Registry.CurrentUser.OpenSubKey(@"Software\TiToolbox.Tests"))
        {
            if (parent is null || parent.SubKeyCount > 0) return;
        }
        Registry.CurrentUser.DeleteSubKey(@"Software\TiToolbox.Tests", throwOnMissingSubKey: false);
    }

    private object? Value(string name)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_path);
        return key?.GetValue(name);
    }

    private Tweak Make(params TweakOperation[] operations) => new("Test", "Test", "", TweakGroup.General, operations);

    [Fact]
    public async Task Policy_toggle_goes_off_and_back_on()
    {
        Tweak tweak = Make(new RegistryOperation(Hive.User, _path, "Policy", null, 1));
        Assert.True(_engine.IsOn(tweak));

        Assert.True((await _engine.SetAsync(tweak, false)).Succeeded);
        Assert.Equal(1, Value("Policy"));
        Assert.False(_engine.IsOn(tweak));

        Assert.True((await _engine.SetAsync(tweak, true)).Succeeded);
        Assert.Null(Value("Policy"));
        Assert.True(_engine.IsOn(tweak));
    }

    [Fact]
    public async Task Failure_restores_every_earlier_value()
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(_path)) key.SetValue("First", "original");
        Tweak tweak = Make(
            new RegistryOperation(Hive.User, _path, "First", null, 1),
            new RegistryOperation(Hive.User, _path, "Second", null, 1),
            new FailingOperation());

        TweakResult result = await _engine.SetAsync(tweak, false);

        Assert.False(result.Succeeded);
        Assert.Contains("broken", result.Error);
        Assert.Equal("original", Value("First"));
        Assert.Null(Value("Second"));
    }

    [Fact]
    public async Task Change_that_does_not_stick_is_reported()
    {
        TweakResult result = await _engine.SetAsync(Make(new IgnoredOperation()), false);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public void Any_deciding_operation_that_is_off_means_off()
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(_path)) { key.SetValue("A", 1); key.SetValue("Extra", 1); }
        Assert.False(_engine.IsOn(Make(
            new RegistryOperation(Hive.User, _path, "A", null, 1),
            new RegistryOperation(Hive.User, _path, "B", null, 1))));
        Assert.True(_engine.IsOn(Make(
            new RegistryOperation(Hive.User, _path, "B", null, 1),
            new RegistryOperation(Hive.User, _path, "Extra", null, 1) { Decides = false })));
    }

    [Fact]
    public void Catalog_keys_are_unique_and_every_state_can_be_read()
    {
        Assert.Equal(TweakCatalog.All.Count, TweakCatalog.All.Select(t => t.Key).Distinct().Count());
        foreach (Tweak tweak in TweakCatalog.All)
        {
            Assert.Contains(tweak.Operations, o => o.Decides);
            _engine.IsOn(tweak); // reads only
        }
    }

    private sealed class FailingOperation : TweakOperation
    {
        public override bool Matches(bool on) => true;
        public override void Apply(bool on) => throw new InvalidOperationException("broken");
        public override Action Capture() => () => { };
    }

    private sealed class IgnoredOperation : TweakOperation
    {
        public override bool Matches(bool on) => on;
        public override void Apply(bool on) { }
        public override Action Capture() => () => { };
    }
}
