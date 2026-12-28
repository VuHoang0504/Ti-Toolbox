using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Tweaks;

public sealed record TweakResult(bool Succeeded, string? Error = null);

/// <summary>Reads and changes toggles. A change is applied completely or undone.</summary>
public sealed class TweakEngine
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>A feature is off when any deciding operation is off.</summary>
    public bool IsOn(Tweak tweak) => !tweak.Operations.Any(o => o.IsOff);

    public Task<bool> IsOnAsync(Tweak tweak) => Task.Run(() => IsOn(tweak));

    public async Task<TweakResult> SetAsync(Tweak tweak, bool on)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { return await Task.Run(() => Set(tweak, on)).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    private static TweakResult Set(Tweak tweak, bool on)
    {
        Log.Info($"{tweak.Key} -> {(on ? "on" : "off")}");
        Stack<Action> undo = new();
        try
        {
            foreach (TweakOperation operation in tweak.Operations)
            {
                undo.Push(operation.Capture());
                operation.Apply(on);
                if (!operation.Matches(on))
                    throw new InvalidOperationException(Loc.T("Windows did not keep the change. A policy or another program may control this setting."));
            }
            Log.Info($"{tweak.Key} done");
            return new TweakResult(true);
        }
        catch (Exception ex)
        {
            Log.Error($"{tweak.Key} failed, undoing", ex);
            bool undone = true;
            while (undo.TryPop(out Action? restore))
            {
                try { restore(); }
                catch (Exception undoError)
                {
                    undone = false;
                    Log.Error($"{tweak.Key} undo step failed", undoError);
                }
            }
            string note = undone ? Loc.T("Your previous setting was restored.") : Loc.T("Some values could not be restored. See the log for details.");
            return new TweakResult(false, $"{ex.Message} {note}");
        }
    }
}
