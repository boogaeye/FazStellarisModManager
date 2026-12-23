// Files dropped anywhere on the window go to the app, which installs mods from zips (Services/FileDrop.cs). The browser may not see
// where a file is on disk, but WebView2 tells the app when it is given the file itself.
// Reordering the mod list uses pointer events, not drag and drop, so the two never meet.
(() => {
    const hasFiles = e => e.dataTransfer?.types?.includes('Files') === true;
    let hide = 0;

    function show(on) {
        clearTimeout(hide);
        document.body.classList.toggle('dropping', on);
        // dragover repeats while files are held over the window; there is no reliable event for them leaving it.
        if (on) hide = setTimeout(() => show(false), 500);
    }

    window.addEventListener('dragover', e => {
        if (!hasFiles(e)) return;
        e.preventDefault(); // without this the browser refuses the drop
        e.dataTransfer.dropEffect = 'copy';
        show(true);
    });

    window.addEventListener('drop', e => {
        if (!hasFiles(e)) return;
        e.preventDefault(); // or the browser opens the file in place of the app
        show(false);
        window.chrome?.webview?.postMessageWithAdditionalObjects('faz:drop', e.dataTransfer.files);
    });
})();
