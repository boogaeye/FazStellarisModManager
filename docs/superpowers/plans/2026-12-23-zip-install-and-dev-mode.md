# Zip Install and Developer Mode Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Drop-in zip installs, open-folder links and buttons, fairer session differences, approval from Match host, and a developer mode that stops the approve pop-ups.

**Architecture:** Everything that decides something is plain Core code with tests (`IgnoredPaths`, `UnapprovedMods`, `ExplorerArguments`, `LoaderConfig`, `DeveloperMode`, `ModZip`, `ZipInstaller`, `ZipInstallService`). The app project only adds Razor markup, one script that hands dropped files' paths to WPF, and thin wrappers for Explorer and the Recycle Bin.

**Tech Stack:** .NET 10, WPF + BlazorWebView (WebView2 1.0.3179.45), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-23-zip-install-and-dev-mode-design.md`

## Global Constraints

- `SessionProtocol.Version` stays 9; no session message changes shape.
- Never stage `native-loader/`; `git add` explicit paths only.
- Never start or stop `FazStellarisModmanager.exe`, and never write to the real Stellaris or game folders from tests or tools.
- Ignored in mods: files inside a folder whose name starts with `.` (any depth), `.gitignore`, `.gitattributes`. Every other file counts, including `...MECR_x.txt`.
- Developer mode is never written to settings.
- `SessionService` never approves code.
- Commits end with `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`.

Build: `dotnet build FazStellarisModmanager.sln -c Release --artifacts-path <scratchpad>/art`. Test: `dotnet test FazStellarisModmanager.Tests -c Release --artifacts-path <scratchpad>/art --no-build --filter "FullyQualifiedName~<Class>"`.

## Review Focus

- A friend zips their whole mod folder, `ugc_1.mod` and `faz_addons.mod` included: those two are skipped with a reason, the rest installs (Task 5).
- The installed mod is a developer's own folder (descriptor points outside `mod/`, or has `.git`): never replaced, descriptor untouched (Task 5).
- A replace fails half way because a file is in use: the old mod still works and nothing is left half swapped (Task 5).
- The user's own `snl.cfg` (their own `approve_all`, CRLF or no final newline) comes back byte for byte (Task 4).
- Approval withheld at Match host: the result says "Needs attention", never "Matches the host" (Task 2).

---

### Task 1: Session differences ignore "." folders and DLC

**Files:**
- Create: `FazStellarisModmanager.Core/Snapshots/IgnoredPaths.cs`
- Modify: `Core/Snapshots/SnapshotScanner.cs`, `Core/Diff/ModDiffer.cs`, `Core/Diff/ModMatcher.cs` (`Fingerprint`), `Core/Session/MatchPlan.cs` (`IsComplete`), `Core/Session/SessionMessages.cs` (`DiffSummary.ToString`), `Core/Session/SessionView.cs` (`Short`), `Components/DiffView.razor`, `Pages/SessionPage.razor`
- Test: `IgnoredPathsTests.cs` (new), `ModDifferTests.cs`, `SnapshotScannerTests.cs`, `MatchPlanTests.cs`, `SessionViewTests.cs`

**Interfaces:**
- Produces: `public static class IgnoredPaths { public static bool IsIgnored(string relativePath); }` (either slash)

- [ ] **Step 1: Failing tests**
  - `IsIgnored` true: `.git/config`, `a/.idea/x.xml`, `Tools\.venv\p.py`, `.gitignore`, `sub/.gitattributes`. False: `common/a.txt`, `...MECR_x.txt`, `common/traits/...MECR_x.txt`, `.editorconfig`, `a.b/c.txt`.
  - `ModDifferTests`: a target mod with `.git/HEAD` and `.gitignore` that mine lacks is `UnitStatus.Ok` with `Files == null`; two mods with different keys and names but the same real files still pair by `MatchKind.Files` when only one has `.git/HEAD`; `IsMatch` is true when only `Dlcs` differ.
  - `SnapshotScannerTests`: a folder mod and a zip mod holding `.git/HEAD` and `.gitignore` snapshot without them.
  - `MatchPlanTests`: the existing `NeedsDlc` test expects `IsComplete` true. `SessionViewTests`: `Short` and `DiffSummary.ToString` give "matches" when only `DlcDiffs` is set.
- [ ] **Step 2: Run them; they fail** (missing type, then wrong values)
- [ ] **Step 3: Implement.** Filter in `ScanModAsync` (folder and zip), in `DiffUnits` for mods only (base game and DLC are not filtered), and in `Fingerprint`. Drop DLC from `IsMatch`, `IsComplete` and both summary texts; keep `DlcDiffs`.
- [ ] **Step 4: Markup.** DLC tile tone `""`; `DiffView` section title "DLC differences (for information)"; the result card's DLC line loses `error` and reads "For information, DLC the host uses that you don't have enabled or own:".
- [ ] **Step 5: Tests pass; commit** `feat: session differences ignore "." folders, git files and DLC`

### Task 2: Match host asks to approve native mods

**Files:**
- Create: `FazStellarisModmanager.Core/Session/UnapprovedMods.cs`
- Modify: `Core/ModManagerService.cs`, `Core/Session/MatchPlan.cs`, `Core/Session/SessionService.cs` (`MatchCoreAsync`), `Components/NativeApprovalDialog.razor`, `Components/DiffView.razor`, `Pages/SessionPage.razor`, `Pages/Mods.razor`
- Test: `UnapprovedModsTests.cs` (new), `NativeModTests.cs`, `SessionServiceTests.cs`

**Interfaces:**
- Produces:
  - `ApplyResult(..., string? NativeWarning = null, IReadOnlyList<NativeModStatus>? NativeOff = null)` with `int NativeLeftOut => NativeOff?.Count ?? 0`
  - `MatchPlan.NativeOff`: `public IReadOnlyList<NativeModStatus> NativeOff { get; init; } = [];`, part of `IsComplete`
  - `ModManagerService.NativeToApprove(ModList list) : List<NativeModStatus>` (status `NeedsApproval` only)
  - `UnapprovedMods.In(DiffResult diff, IReadOnlyList<InstalledMod> library, IReadOnlyList<NativeApproval> approvals, bool userDirIsDefault) : IReadOnlySet<string>`: keys of `Missing` units whose library partner (key, Workshop id, name) has status `NeedsApproval`
  - `NativeApprovalDialog` parameter `string Action = "apply"`

- [ ] **Step 1: Failing tests**
  - `SessionServiceTests`: extend `Match_host_never_approves_code_and_reports_the_mod_it_left_out` with `Assert.False(plan.IsComplete)` and `Assert.Equal("Nat", Assert.Single(plan.NativeOff).Entry.Name)`. New `Approving_first_lets_match_host_complete`: `PlanAsync`, `NativeToApprove(plan.ToApply)` holds Nat, `ApproveNative`, `MatchHostAsync`, then `plan.IsComplete` and `MyDiff.IsMatch`.
  - `UnapprovedModsTests`: installed and unapproved gives the host's key; approved, not installed, and Workshop-status mods give nothing; a partner found by name under another file name still gives the host's key.
- [ ] **Step 2: Run them; they fail**
- [ ] **Step 3: Implement Core.** The approval hint in the warning becomes "Approve it with Apply on the Mods tab, or with Match host in a session."
- [ ] **Step 4: Session page.** `PlanNeeds` also returns `NativeToApprove(plan.ToApply)`. When it is not empty, both buttons open `NativeApprovalDialog` with `Action="match"` and carry on after confirm; closing does nothing else. Leaving the session closes the dialog. Dialog buttons: "Approve N and match" / "Match without them" (and the same with "apply").
- [ ] **Step 5: Hint.** `DiffView` gets `IReadOnlySet<string>? Unapproved` (part of `ShouldRender`); a listed missing unit shows "Installed, but its code isn't approved. Click Match host to approve it." Only the client's own comparison passes it.
- [ ] **Step 6: Tests pass; commit** `fix: Match host asks to approve native mods instead of reporting them missing`

### Task 3: Open folders

**Files:**
- Create: `FazStellarisModmanager.Core/IO/ExplorerArguments.cs`, `FazStellarisModmanager/Services/Explorer.cs`
- Modify: `Pages/Settings.razor`, `Pages/Mods.razor`, `wwwroot/css/site.css`
- Test: `ExplorerArgumentsTests.cs`

**Interfaces:**
- Produces: `ExplorerArguments.For(string path) : string?` (folder gives `"<full path>"`, file gives `/select,"<full path>"`, both with backslashes; missing or blank gives null); `Explorer.Open(string path) : string?` (an error text, or null)

- [ ] **Step 1: Failing tests** for the four cases, one with forward slashes
- [ ] **Step 2: Run; fail. Step 3: Implement. Step 4: Run; pass**
- [ ] **Step 5: Markup.** Settings lists Game, Workshop, Documents, App data as link buttons (plain text when not found). Each installed row gets `📂` with title "Open this mod's folder". A failure shows in the page's status line.
- [ ] **Step 6: Commit** `feat: open the game, Workshop, documents, app data and mod folders from the manager`

### Task 4: Developer mode

**Files:**
- Create: `FazStellarisModmanager.Core/Native/LoaderConfig.cs`, `FazStellarisModmanager.Core/Native/DeveloperMode.cs`
- Modify: `AppServices.cs`, `MainWindow.xaml.cs`, `MainLayout.razor`, `Pages/Settings.razor`, `Pages/Mods.razor`, `wwwroot/css/site.css`
- Test: `DeveloperModeTests.cs`

**Interfaces:**
- Consumes: `ModManagerService.NativeToApprove`, `ApproveNative`, `NativeLoaderInstalled`
- Produces:
  - `LoaderConfig.Line` = `approve_all = 1 ; added by Faz Stellaris Mod Manager (developer mode)`; `ApprovesAll(string text) : bool` (the loader's rule: the first `approve_all = <number>` line, non-zero); `TurnCheckOff(string gameDir)` (nothing when already off, else adds `Line` as the first line); `Restore(string gameDir)` (removes `Line`; deletes the file if that leaves it empty)
  - `DeveloperMode(ModManagerService manager)`: `bool IsOn`, `string? GameStillChecks` (why, or null), `event Action? Changed`, `TurnOn()`, `TurnOff()`, `CleanUp()`, `List<NativeModStatus> ToAsk(ModList list)` (off: `NativeToApprove`; on: approves those and returns none)

- [ ] **Step 1: Failing tests**
  - `ApprovesAll`: true for `approve_all = 1`, `  approve_all=1`, `managed = 0\r\napprove_all = 1`; false for empty, `approve_all = 0\napprove_all = 1`, `# approve_all = 1`, `xapprove_all = 1`.
  - Round trip is byte for byte for: no file, `managed = 0` without a final newline, `approve_all = 0\r\nmanaged = 0\r\n`, a file starting with a UTF-8 BOM. In between, `ApprovesAll` is true. A file with the user's own `approve_all = 1` never changes.
  - `TurnOn` without the loader files writes nothing and sets `GameStillChecks`; `CleanUp` removes a line left by a crash; `TurnOn` twice adds one line; after the game folder setting changes, `TurnOn` again moves the line.
  - `ToAsk` on: returns none and `CheckNative` then says `Ok`; off: returns the mod and writes no approvals.
- [ ] **Step 2: Run; fail. Step 3: Implement** (read and write `snl.cfg` as Latin-1 so unknown bytes survive). **Step 4: Run; pass**
- [ ] **Step 5: Wire up.** Singleton; `CleanUp()` after the provider is built; `TurnOff()` first in `OnClosing`. Settings switch with "Apply stops asking you to approve native mods, and the game stops checking them, until you switch this off or close the manager. Match host still asks." and `GameStillChecks` below it; saving the paths while on calls `TurnOn()` again. `ApproveThen` on the Mods page uses `ToAsk`. An unapproved row shows "approved on Apply" while on. The tab bar shows "Developer mode" while on.
- [ ] **Step 6: Commit** `feat: developer mode: no approve pop-ups and no game check until the manager closes`

### Task 5: Read and install mods from a zip

**Files:**
- Create: `FazStellarisModmanager.Core/Install/ModZip.cs`, `FazStellarisModmanager.Core/Install/ZipInstaller.cs`
- Test: `ModZipTests.cs`, `ZipInstallerTests.cs`

**Interfaces:**
- Produces:
  - `ZipMod(string File, string Folder, string Name, string? Version, bool HasCode, string Prefix, string DescriptorText)`; `File` is the descriptor's name without `.mod`, `Prefix` the content folder in the zip ("" for the whole zip)
  - `ZipContents(string ZipPath, IReadOnlyList<ZipMod> Mods, IReadOnlyList<string> Skipped, int OtherFiles)`
  - `ModZip.Read(string zipPath) : ZipContents`, throws `InvalidDataException` with a one-line reason
  - `enum InstallState { New, Replaces, Kept }`; `ZipInstaller.StateOf(ZipMod mod, string userDir) : (InstallState State, string? Reason)`
  - `ZipInstaller.Install(string zipPath, ZipMod mod, string userDir, Action<string> recycle) : string?` (a note, or null)

- [ ] **Step 1: Failing `ModZip` tests**, one per shape: `x.mod` beside `x/`; the same inside a wrapper folder with README and loader files beside it (`OtherFiles` counts them); `x.mod` whose `path` is `C:/Users/friend/.../mod/y` beside `y/` gives File `x`, Folder `y`; a folder with only `descriptor.mod`; `descriptor.mod` at the top of `My Mod.zip` gives Folder `My Mod`; a collection's inner `descriptor.mod` files are not separate mods; `ugc_1.mod` and `faz_addons.mod` land in `Skipped`; no mod throws "No mod was found in this zip."; not a zip throws; `../evil.txt`, `C:/evil.txt` and `/evil.txt` throw; `native/mod.json` sets `HasCode`; backslash entry names work.
- [ ] **Step 2: Run; fail. Step 3: Implement. Step 4: Run; pass**
- [ ] **Step 5: Failing `ZipInstaller` tests:** a new mod's files and descriptor (`path="mod/<Folder>"`, `replace_path` and `remote_file_id` kept, a stray `archive` gone); `ModLibrary.Scan` then finds it with its content; `.git/HEAD` in the zip is not unpacked; `Replaces` removes files the new copy lacks and hands the old folder, still named `<Folder>`, to `recycle`; `Kept` for `.git` (folder or file) and for a descriptor pointing outside `<user>/mod`, and `Install` then throws and changes nothing; with a file of the old folder held open, `Install` throws `IOException` and the old files and descriptor are unchanged with no `.faz_install_*` left; a failing `recycle` still installs and returns a note naming where the old copy is.
- [ ] **Step 6: Run; fail. Step 7: Implement**: unpack to `mod/.faz_install_<guid>/new`, move the old folder to `…/old/<Folder>`, move the new one in, write the descriptor with `AtomicFile`, undo in reverse on any failure, then recycle. **Step 8: Run; pass**
- [ ] **Step 9: Commit** `feat: read and install mods from a zip`

### Task 6: Drop a zip on the window

**Files:**
- Create: `FazStellarisModmanager.Core/Install/ZipInstallService.cs`, `FazStellarisModmanager/Components/InstallPrompt.razor`, `FazStellarisModmanager/Services/FileDrop.cs`, `FazStellarisModmanager/Services/RecycleBin.cs`, `FazStellarisModmanager/wwwroot/js/drop.js`
- Modify: `AppServices.cs`, `MainWindow.xaml(.cs)`, `MainLayout.razor`, `Pages/Mods.razor`, `wwwroot/index.html`, `wwwroot/css/site.css`
- Test: `ZipInstallServiceTests.cs`

**Interfaces:**
- Consumes: Task 5's types, `ModManagerService.RefreshLibraryAsync`
- Produces: `ZipInstallService(ModManagerService manager, Action<string> recycle)` with
  - `ZipChoice(ZipContents Zip, ZipMod Mod, InstallState State, string? Reason)`
  - `IReadOnlyList<ZipChoice>? Asking`, `bool IsBusy`, `string? Message`, `bool IsError`, `IReadOnlyList<InstalledMod> Installed`, `int Version` (goes up with every finished install), `event Action? Changed`
  - `Task DropAsync(IReadOnlyList<string> paths)`, `Task InstallAsync(IReadOnlyCollection<ZipChoice> chosen)`, `void Dismiss()`

- [ ] **Step 1: Failing tests:** a new mod installs at once and is in `Installed` and `Manager.Library`; one that is installed sets `Asking` and writes nothing until `InstallAsync`; a zip with only `Kept` mods says why and does not ask; a `.rar` or folder gives "Only .zip files can be installed."; a bad zip beside a good one installs the good one and names the bad one; the same mod in two zips is installed once; a drop while busy or asking gives "Finish the current install first." and changes nothing; `UnauthorizedAccessException` gives a message with the mod folder's path; the message counts files left out.
- [ ] **Step 2: Run; fail. Step 3: Implement. Step 4: Run; pass**
- [ ] **Step 5: Hand-off.** `drop.js`: on `dragover`/`drop` with files, `preventDefault`; on drop `chrome.webview.postMessageWithAdditionalObjects("faz:drop", files)`; `body.dropping` shows an overlay "Drop a mod .zip to install it". `FileDrop.Attach(CoreWebView2, Action<IReadOnlyList<string>>)` reads `AdditionalObjects` as `CoreWebView2File`. Dragging rows in the mod list must still work.
- [ ] **Step 6: `InstallPrompt`** in `MainLayout`: the choice window (ticked by default; `Kept` rows greyed with the reason; "runs code" badge; "The old copy goes to the Recycle Bin."), then a bar with the message, **Add to my list** (only when `EditedModList.Loaded` and something is not in it) and ✕. After an install: clear `ModIconCache`, `ModFileCache` and the addon catalog, and rescan the session when in one and not busy. The Mods page rebuilds its lookups when `Version` changes.
- [ ] **Step 7: Prove the hand-off** in a throwaway WPF window in the scratchpad that uses the real `drop.js` and `FileDrop`: a DevTools `Input.dispatchDragEvent` drop of a zip arrives with its full path, and Blazor still answers a click afterwards.
- [ ] **Step 8: Commit** `feat: drop a mod zip on the window to install it`

### Task 7: Whole-branch check

- [ ] Full suite in Release, in parallel halves; no new warnings.
- [ ] Real data, read-only: `ModZip.Read` on every mod zip in the user's Downloads finds the mods seen by hand; `IgnoredPaths` leaves 86 of SlumberingAncients' 1,709 files.
- [ ] The changed pages rendered and looked at.
- [ ] README: drag and drop, developer mode.
