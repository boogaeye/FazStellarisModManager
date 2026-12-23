using System.ComponentModel;
using System.Windows;
using FazStellarisModmanager.Core.Install;
using FazStellarisModmanager.Core.Native;
using FazStellarisModmanager.Core.Session;
using FazStellarisModmanager.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FazStellarisModmanager;

public partial class MainWindow : Window
{
    readonly ServiceProvider _provider;

    public MainWindow()
    {
        var services = new ServiceCollection();
        services.AddWpfBlazorWebView();
#if DEBUG
        services.AddBlazorWebViewDeveloperTools();
#endif
        AppServices.Register(services, Environment.GetCommandLineArgs());
        _provider = services.BuildServiceProvider();
        // Developer mode never outlives the manager: if it crashed while that was on, the game's own check is still off.
        _provider.GetRequiredService<DeveloperMode>().CleanUp();
        Resources.Add("services", _provider);
        InitializeComponent();
        browser.BlazorWebViewInitialized += (_, e) =>
            FileDrop.Attach(e.WebView.CoreWebView2, files => _ = _provider.GetRequiredService<ZipInstallService>().DropAsync(files));
        Closing += OnClosing;
    }

    // Developer mode ends with the manager. Then tell the host (or clients) we are going away. The session code runs on the thread pool, so blocking briefly here is safe.
    void OnClosing(object? sender, CancelEventArgs e)
    {
        _provider.GetRequiredService<DeveloperMode>().TurnOff();
        try
        {
            var svc = _provider.GetService<SessionService>();
            if (svc is not null) Task.Run(() => svc.LeaveAsync()).Wait(TimeSpan.FromSeconds(3));
        }
        catch (Exception)
        {
            // closing must not fail because of the session
        }
    }
}
