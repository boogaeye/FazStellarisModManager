using System;
using System.Collections.Generic;
using System.Linq;
using FazStellarisModmanager.Core;

namespace FazStellarisModmanager.Services;

/// <summary>The content folders (game, then the live mod list in load order) the live game services read definitions from.</summary>
internal static class LiveContentPaths
{
    public static List<(string Name, string Path, bool IsBase)> For(ModManagerService manager)
    {
        var list = new List<(string, string, bool)>();
        if (manager.Resolve().GameDir is { } g) list.Add(("game", g, true));
        var byRel = manager.Library.GroupBy(m => m.DescriptorRel, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var e in manager.ImportCurrent("live").Mods)
            if (byRel.TryGetValue(e.DescriptorRel, out var mod)) list.Add((mod.Name, mod.ContentPath, false));
        return list;
    }
}
