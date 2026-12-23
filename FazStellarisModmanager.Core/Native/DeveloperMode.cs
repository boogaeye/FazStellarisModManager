using FazStellarisModmanager.Core.Lists;

namespace FazStellarisModmanager.Core.Native;

/// <summary>
/// For people building native mods: while on, Apply approves the list's code without asking and the game's own check is off, so a rebuilt
/// mod runs right away. Never saved; it ends when it is switched off or the manager closes. Matching a host's list is not part of it:
/// those mods come from someone else, so the Session page asks as always. For the UI thread only.
/// </summary>
public sealed class DeveloperMode(ModManagerService manager)
{
    string? _writtenTo; // the game folder whose check is turned off

    public bool IsOn { get; private set; }

    /// <summary>While on: why the game still checks approvals, so that a rebuild needs another Apply; null when it does not.</summary>
    public string? GameStillChecks { get; private set; }

    /// <summary>While off: why the game's check could not be turned back on; null when all is well.</summary>
    public string? GameStillUnchecked { get; private set; }

    public event Action? Changed;

    /// <summary>Switches it on. Call again when the game folder setting may have changed.</summary>
    public void TurnOn()
    {
        IsOn = true;
        TurnGameCheckOff();
        Changed?.Invoke();
    }

    public void TurnOff()
    {
        IsOn = false;
        GameStillChecks = null;
        GameStillUnchecked = Restore(_writtenTo);
        if (GameStillUnchecked is null) _writtenTo = null;
        Changed?.Invoke();
    }

    /// <summary>At start: turns the game's check back on if the manager could not when it last ended.</summary>
    public void CleanUp()
    {
        if (IsOn) return;
        GameStillUnchecked = Restore(_writtenTo ?? GameDir());
        if (GameStillUnchecked is null) _writtenTo = null;
        Changed?.Invoke();
    }

    /// <summary>The mods an Apply of this list must ask about first. While on there are none: their code is approved here instead.</summary>
    public List<NativeModStatus> ToAsk(ModList list)
    {
        var pending = manager.NativeToApprove(list);
        if (!IsOn || pending.Count == 0) return pending;
        manager.ApproveNative(pending);
        return [];
    }

    void TurnGameCheckOff()
    {
        var dir = GameDir();
        if (_writtenTo is not null && !string.Equals(_writtenTo, dir, StringComparison.OrdinalIgnoreCase)) Restore(_writtenTo);
        (_writtenTo, GameStillUnchecked) = (null, null);
        if (dir is null) GameStillChecks = "the Stellaris install was not found";
        else if (!ModManagerService.NativeLoaderInstalled(dir)) GameStillChecks = "the native loader is not installed in the game folder";
        else
        {
            try
            {
                LoaderConfig.TurnCheckOff(dir);
                (_writtenTo, GameStillChecks) = (dir, null);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GameStillChecks = e.Message; }
        }
    }

    // Returns what went wrong, or null.
    static string? Restore(string? gameDir)
    {
        if (gameDir is null) return null;
        try
        {
            LoaderConfig.Restore(gameDir);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{Path.Combine(gameDir, LoaderConfig.FileName)}: {e.Message}";
        }
    }

    string? GameDir()
    {
        try { return manager.Resolve().GameDir; }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException) { return null; }
    }
}
