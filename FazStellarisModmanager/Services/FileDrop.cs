using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Web.WebView2.Core;

namespace FazStellarisModmanager.Services;

/// <summary>
/// The app's side of wwwroot/js/drop.js: the paths of files dropped on the page. (The browser control covers the window, so WPF's own
/// drop events never come.)
/// </summary>
public static class FileDrop
{
    const string Message = "faz:drop";

    /// <summary>Calls <paramref name="dropped"/> on the UI thread for every drop, folders included.</summary>
    public static void Attach(CoreWebView2 browser, Action<IReadOnlyList<string>> dropped) =>
        // Blazor listens to the same event and ignores messages that don't start with its own prefix.
        browser.WebMessageReceived += (_, e) =>
        {
            string message;
            try { message = e.TryGetWebMessageAsString(); }
            catch (ArgumentException) { return; } // not text
            if (message == Message) dropped(e.AdditionalObjects.OfType<CoreWebView2File>().Select(f => f.Path).Where(p => p.Length > 0).ToList());
        };
}
