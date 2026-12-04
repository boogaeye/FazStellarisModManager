using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FazStellarisModmanager.Core;
using FazStellarisModmanager.Core.Saves;
using FazStellarisModmanager.Core.Technology;

namespace FazStellarisModmanager.Services;

/// <summary>
/// The names, icons and groups of the resources of the game's current mod list. Loading is slow, so it runs in the background and is
/// repeated only when the content paths change; until the first load finishes <see cref="Current"/> is <see cref="ResourceCatalog.Empty"/>.
/// <see cref="Changed"/> fires on a background thread.
/// </summary>
public sealed class LiveResourceService(ModManagerService manager)
{
    readonly object _gate = new();
    volatile ResourceCatalog _current = ResourceCatalog.Empty;
    string? _key; // only touched by the running refresh, and only one runs at a time
    bool _running;

    public ResourceCatalog Current => _current;

    /// <summary>True while a load runs.</summary>
    public bool IsLoading { get { lock (_gate) return _running; } }

    public event Action? Changed;

    /// <summary>
    /// Returns at once. In the background, works out the content paths and loads the catalog when they differ from the last load's.
    /// Does nothing while a refresh is running.
    /// </summary>
    public void EnsureLoaded()
    {
        lock (_gate)
        {
            if (_running) return;
            _running = true;
        }
        Task.Run(Refresh);
    }

    void Refresh()
    {
        try
        {
            if (manager.Library.Count == 0) manager.RefreshLibrary();
            var paths = LiveContentPaths.For(manager);
            var key = string.Join("|", paths.Select(p => p.Path));
            if (key != _key)
            {
                _key = key; // set up front, so a failed load is not retried until the paths change
                _current = Load(paths);
            }
        }
        catch (Exception) { /* keep the previous catalog */ }
        finally
        {
            lock (_gate) _running = false;
        }
        // Outside the try: a throwing subscriber is not a failed load.
        // Also when nothing changed, so a view showing the loading line drops it.
        Changed?.Invoke();
    }

    ResourceCatalog Load(List<(string Name, string Path, bool IsBase)> paths)
    {
        var sources = new List<ContentSource>();
        try
        {
            foreach (var p in paths)
            {
                try { sources.Add(ContentSource.FromPath(p.Name, p.Path, p.IsBase)); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { }
            }
            return ResourceCatalog.Load(sources, new IconCache(manager.Paths.Icons), new List<string>());
        }
        finally
        {
            foreach (var s in sources) s.Dispose();
        }
    }
}
