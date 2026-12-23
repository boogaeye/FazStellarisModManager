using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using FazStellarisModmanager.Core;
using FazStellarisModmanager.Core.Addons;
using FazStellarisModmanager.Core.Conflicts;
using FazStellarisModmanager.Core.Library;
using FazStellarisModmanager.Core.Events;
using FazStellarisModmanager.Core.Install;
using FazStellarisModmanager.Core.Lists;
using FazStellarisModmanager.Core.Native;
using FazStellarisModmanager.Core.Saves;
using FazStellarisModmanager.Core.Session;
using FazStellarisModmanager.Core.Technology;
using FazStellarisModmanager.Core.Updates;
using FazStellarisModmanager.Core.Workshop;
using FazStellarisModmanager.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FazStellarisModmanager;

public static class AppServices
{
    /// <summary>
    /// Registers app services. "--data-dir &lt;path&gt;" replaces %AppData%\FazStellarisModmanager,
    /// which lets two instances run side by side with different settings (used for session testing).
    /// </summary>
    public static void Register(IServiceCollection services, string[] args)
    {
        var dataDir = ArgValue(args, "--data-dir");
        var paths = dataDir is null ? AppPaths.Default() : new AppPaths(Path.GetFullPath(dataDir));
        services.AddSingleton(paths);
        services.AddSingleton(new ModIconCache(paths.ModIcons, ImageShrinker.ToSmallPng));
        services.AddSingleton(new ModFileCache());
        services.AddSingleton(new EditedModList());
        services.AddSingleton(new DefinitionScanService());
        // Steam client calls run in this exe started as a helper process: Steam treats whichever process connected as the
        // running game until it exits, so connecting from the app itself would block launching Stellaris until it closes.
        services.AddSingleton<IWorkshopService>(_ => new HelperProcessWorkshopService(
            () => new ProcessStartInfo(Environment.ProcessPath!, WorkshopHelperProtocol.Argument) { WorkingDirectory = AppContext.BaseDirectory }));
        services.AddSingleton(sp =>
        {
            var workshop = sp.GetRequiredService<IWorkshopService>();
            return new ModManagerService(paths)
            {
                LaunchBlockedReason = () => workshop.IsActive ? "Wait for the Workshop downloads to finish before launching Stellaris." : null,
                // Resolved on each Apply, once all singletons exist: both services take this one, so constructor injection would be a cycle.
                EffectiveAddons = () => sp.GetRequiredService<AddonService>().EffectiveFor(sp.GetRequiredService<SessionService>()),
            };
        });
        services.AddSingleton(sp => new DeveloperMode(sp.GetRequiredService<ModManagerService>()));
        services.AddSingleton(sp => new AddonService(sp.GetRequiredService<ModManagerService>()));
        services.AddSingleton(sp => new ZipInstallService(sp.GetRequiredService<ModManagerService>(), RecycleBin.Send)
        {
            ApprovesCode = () => sp.GetRequiredService<DeveloperMode>().IsOn,
            AfterInstall = () =>
            {
                sp.GetRequiredService<ModIconCache>().Refresh();
                sp.GetRequiredService<ModFileCache>().Clear();
                sp.GetRequiredService<AddonService>().InvalidateCatalog();
            },
        });
        services.AddSingleton(sp => new DiploEnricher(sp.GetRequiredService<ModManagerService>()));
        services.AddSingleton(sp => new LiveResourceService(sp.GetRequiredService<ModManagerService>()));
        services.AddSingleton(sp =>
        {
            var manager = sp.GetRequiredService<ModManagerService>();
            var enricher = sp.GetRequiredService<DiploEnricher>();
            return new LiveGameService(manager.SaveGamesDir, enrich: enricher.Enrich);
        });
        services.AddSingleton(new LiveViewerStore(paths.LiveGame));
        services.AddSingleton(sp =>
        {
            var addons = sp.GetRequiredService<AddonService>();
            // Hosting sends this PC's saved addon settings (SessionService sends none while they are off).
            return new SessionService(sp.GetRequiredService<ModManagerService>(), sp.GetRequiredService<IWorkshopService>(), sp.GetRequiredService<LiveGameService>(),
                hostAddons: () => addons.Settings);
        });
        services.AddSingleton(new PublicAddressLookup());
        services.AddSingleton(sp => new LiveFeed(
            sp.GetRequiredService<LiveGameService>(),
            sp.GetRequiredService<SessionService>(),
            sp.GetRequiredService<LiveViewerStore>(),
            () => [sp.GetRequiredService<ModManagerService>().Settings.PlayerName, Environment.UserName]));
        services.AddSingleton(sp => new TechTreeService(sp.GetRequiredService<ModManagerService>()));
        services.AddSingleton(sp => new EventGraphService(sp.GetRequiredService<TechTreeService>()));
        services.AddSingleton(sp => new UpdateService(
            sp.GetRequiredService<ModManagerService>(),
            // No overall timeout: the download has its own stall timeout and the checker its own 15 s limit.
            new HttpClient { Timeout = Timeout.InfiniteTimeSpan },
            UpdateService.VersionOf(typeof(AppServices).Assembly),
            AppContext.BaseDirectory,
            StartAndExit));
    }

    // Starts the update script, then closes the app so the script can replace its files.
    static void StartAndExit(ProcessStartInfo script)
    {
        Process.Start(script)?.Dispose();
        System.Windows.Application.Current.Dispatcher.BeginInvoke(() => System.Windows.Application.Current.Shutdown());
    }

    static string? ArgValue(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
