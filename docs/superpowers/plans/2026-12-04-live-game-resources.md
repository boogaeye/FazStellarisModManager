# Live Game Resources Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Resources view in the Live Game tab: own stockpiles, nets and budget breakdown, plus a sortable Compare table when the host shares everyone's resources.

**Architecture:** The full save read also takes each country's stockpiles and last month's budget. `LiveFilter.For` applies the host's `ResourceSharing` per player. On each machine, names, icons and groups come from a `ResourceCatalog` built from the game's current mod list. The page logic (cards, breakdown, compare sorting and ranks, number formats) lives in Core and is unit tested; the Razor component only renders it.

**Tech Stack:** .NET 10, C#, xUnit, WPF + BlazorWebView (Razor components), System.Text.Json session messages.

**Spec:** `docs/superpowers/specs/2026-12-04-live-game-resources-design.md`

## Global Constraints
- **Build:** `dotnet build FazStellarisModmanager.sln -c Release --artifacts-path C:/Users/SCPFAZ~1/AppData/Local/Temp/claude/33a3597c2a0b3f4e/153d2094-5622-4356-8c72-a06263024945/scratchpad/art`
- **Test:** `dotnet test FazStellarisModmanager.Tests -c Release --artifacts-path <same path> --no-build`.
  - Filter with `--filter "FullyQualifiedName~<Class>"`.
  - `HelperProcessWorkshopServiceTests` is timing-flaky: rerun once before treating it as a failure.
- **Script text in tests:** raw strings holding Paradox script go through `MarketFixture.LfText(...)` when line endings matter.
- **Editing files:** many files are CRLF. Edit them with an editor tool or Python, never `sed`.
- **Commits:**
  - Stage explicit paths only: never `git add -A` or `git add .`.
  - Never stage anything under `native-loader/`.
  - Every message ends with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **Never launch or kill** `FazStellarisModmanager.exe`.
- **Never write** to the real `Documents\Paradox Interactive\Stellaris` or Steam folders.
- **Protocol:** `SessionProtocol.Version` is **9**.
- **Settings defaults:** `StreamResources = true`, `StreamResourcesEveryone = false`.
- **Numbers:** formatted with `CultureInfo.InvariantCulture`. Negative signs are `−` (U+2212).

## Review Focus
1. **A country without `modules`, `standard_economy_module` or `budget`** (monsters, primitives, a new empire): it gets an empty `Resources` and no crash. Test: Task 1, `Country_without_modules_or_budget_has_empty_resources`.
2. **The resource catalog not loaded yet, or failing to load** (no game folder, broken mod): the page shows readable keys without icons and never throws. Test: Task 4, `Unknown_key_falls_back_to_mods_with_a_readable_name` and `Empty_catalog_names_categories_from_keys`.
3. **A snapshot with no resource data**, such as one read before this change: the view shows a notice, not empty cards. Test: Task 5, `State_reports_each_reason_there_is_nothing_to_show`.
4. **Nets that round to zero, and negative values:** "±0" and "−…", never "-0" or "+0.0". Test: Task 5, `Net_formats_signs_and_zero`.
5. **A viewer with no contacts, and Players only with no other players:** Compare shows just the viewer, ranked #1. Test: Task 6, `Viewer_alone_ranks_first`.

---

### Task 1: Read stockpiles and budgets from the save

**Files:**
- Modify: `FazStellarisModmanager.Core/Saves/GameSnapshot.cs`
- Modify: `FazStellarisModmanager.Core/Saves/GamestateScanner.cs`
- Test: create `FazStellarisModmanager.Tests/GamestateScannerResourcesTests.cs`

**Interfaces:**
- Produces, in `GameSnapshot.cs` (namespace `FazStellarisModmanager.Core.Saves`):
  - `public sealed record ResourceAmounts(double? Stockpile, double Net);`
  - `public sealed record BudgetLine(string Category, string Resource, double Amount);`
  - `public sealed record CountryBudget(IReadOnlyList<BudgetLine> Income, IReadOnlyList<BudgetLine> Expenses);`
  - `SaveCountry` gets two optional parameters, after `Ethics`:
    - `IReadOnlyDictionary<string, ResourceAmounts>? Resources = null`
    - `CountryBudget? Budget = null`

- [ ] **Step 1: Write the failing tests.**
  - Use a `State` raw string in the style of `GamestateScannerRosterTests`:
    - `player={ { name="Host" country=0 } }`.
    - **Country 0:**
      - `modules={ standard_leader_module={ leaders={ 1 2 } } standard_economy_module={ resources={ energy=100.5 minerals=50 acot_sr_dark_energy=9.5 } } }`
      - `budget={ current_month={ income={ country_base={ energy=999 } } } last_month={ income={ country_base={ energy=20 physics_research=12 } planet_buildings={ energy=133.9 } } expenses={ planet_buildings={ energy=317.9 } none={ energy=3 } } balance={ country_base={ energy=20 } } trade_income={ monthly_trades={ trade=6 } } trade_expenses={ monthly_trades={ energy=22 } } } }`
      - `victory_rank=1`
    - **Country 1** (AI): `modules={ standard_economy_module={ resources={ energy=5 } } }`, `budget={ last_month={ income={ x={ energy=2 } } expenses={ } } }`.
    - **Country 2:** only `victory_rank=3`.
  - Scan with `GamestateScanner.ScanAll(Encoding.UTF8.GetBytes(State))`.
  - The tests:
    - `Stockpiles_come_from_the_economy_module`:
      - `energy.Stockpile == 100.5`
      - `acot_sr_dark_energy.Stockpile == 9.5`
      - `minerals == new ResourceAmounts(50, 0)`
    - `Net_is_last_month_income_minus_expenses_with_monthly_trades`:
      - `energy.Net` equals −189.0 to 6 places (20 + 133.9 − 317.9 − 3 − 22). The 999 in `current_month` is not counted.
      - `trade == new ResourceAmounts(null, 6)`
      - `physics_research == new ResourceAmounts(null, 12)`
    - `Player_country_keeps_budget_lines_with_monthly_trades`:
      - `Budget.Income` is exactly, in any order: `("country_base","energy",20)`, `("country_base","physics_research",12)`, `("planet_buildings","energy",133.9)`, `("monthly_trades","trade",6)`.
      - `Budget.Expenses` is exactly: `("planet_buildings","energy",317.9)`, `("none","energy",3)`, `("monthly_trades","energy",22)`.
    - `Other_countries_get_resources_but_no_budget`: country 1 has `energy == new ResourceAmounts(5, 2)` and `Budget == null`.
    - `Country_without_modules_or_budget_has_empty_resources`: country 2 has an empty, non-null `Resources` and a null `Budget`.
    - `Tech_scan_reads_no_resources`: `GamestateScanner.ScanTechs(...)` gives country 0 a null `Resources`.

- [ ] **Step 2: Run the tests and see them fail.**
  - Run: `dotnet build …` then `dotnet test … --filter "FullyQualifiedName~GamestateScannerResourcesTests"`.
  - Expected: build errors (no `Resources` member).

- [ ] **Step 3: Implement in `GamestateScanner`.**
  - In `ScanCountry`, handle the keys `modules` and `budget` with nested `Reader`s over their body ranges. Do not add them to `CountryBlocks`.
    - In `modules`, `Parse` only `standard_economy_module`.
    - In `budget`, walk only `last_month` and parse only its `income`, `expenses`, `trade_income` and `trade_expenses` blocks.
  - Pass the stockpiles and budget lines into `Build`. There, `Resources` gets every key from the stockpile or the lines, with `Net` = sum of income lines − sum of expense lines for that key.
  - In `ScanWithGlobals`, after `AttachRosters`, set `Budget = null` on countries that are not player countries (`with`).

- [ ] **Step 4: Run the new tests, then the whole suite.**
  - Expected: all pass. That includes `GamestateScannerTests`, `GamestateScannerHoldingsTests`, `GamestateScannerRosterTests` and `SaveReaderTests`.

- [ ] **Step 5: Commit.**
  - Message: `feat: live game reads each empire's stockpiles and last month's budget`

### Task 2: Resource sharing in the per-player filter

**Files:**
- Modify: `FazStellarisModmanager.Core/Saves/GameSnapshot.cs`
- Modify: `FazStellarisModmanager.Core/Saves/LiveFilter.cs`
- Test: `FazStellarisModmanager.Tests/LiveFilterTests.cs`

**Interfaces:**
- Consumes: `SaveCountry.Resources` and `SaveCountry.Budget` (Task 1).
- Produces:
  - `public enum ResourceSharing { Off, Own, Everyone }` in `LiveFilter.cs`, namespace `FazStellarisModmanager.Core.Saves`.
  - `GameSnapshot` gets a last optional parameter, `ResourceSharing? Sharing = null`. Null means an unfiltered local snapshot.
  - `public static GameSnapshot For(GameSnapshot snapshot, int? viewerId, ResourceSharing sharing = ResourceSharing.Off)`.
    - It sets `Sharing = sharing`, including when `viewerId` is null.
  - `TechOnly` sets `Sharing = ResourceSharing.Off`, and its country carries no `Resources` or `Budget`.

- [ ] **Step 1: Write the failing tests.**
  - Add a helper `Economy(GameSnapshot s)` to `LiveFilterTests`:
    - every country gets `Resources = { ["energy"] = new ResourceAmounts(10 * (id + 1), id) }`;
    - players 0 and 1 get `Budget = new CountryBudget([new("country_base", "energy", 1)], [])`.
  - In the existing `S()`, viewer 1 has contacted 0 only. Country 2 is unknown to 1.
  - The tests:
    - `Off_strips_every_resource_and_budget`: `For(Economy(S()), 1, ResourceSharing.Off)`. Every country has null `Resources` and null `Budget`, and `Sharing == Off`.
    - `Own_keeps_only_the_viewers_resources_and_budget`:
      - country 1 has non-null `Resources` and `Budget`;
      - country 0 has null for both;
      - `Sharing == Own`.
    - `Everyone_shares_contacted_resources_but_never_another_budget`:
      - country 1 keeps both;
      - country 0 has `Resources["energy"].Stockpile == 10` and a null `Budget`;
      - country 2 has null `Resources`;
      - `Sharing == Everyone`.
    - `Tech_only_view_carries_no_resources`: the single country has null `Resources` and `Budget`, and `Sharing == Off`.
    - `Unfiltered_snapshot_has_no_sharing_mark`: `Economy(S()).Sharing` is null.
    - `No_viewer_marks_the_sharing`: `For(Economy(S()), null, ResourceSharing.Everyone)` has no countries and `Sharing == Everyone`.

- [ ] **Step 2: Build and run the `LiveFilterTests`.** Expected: compile failure.

- [ ] **Step 3: Implement the rules in `LiveFilter.For`.**
  - The viewer's country keeps `Resources` and `Budget` unless `sharing == Off`.
  - Contacted countries keep `Resources` only under `Everyone`. `Budget` is always null for them.
  - Uncontacted countries are already rebuilt bare.

- [ ] **Step 4: Run the `LiveFilterTests`, then the full suite.** Expected: pass.

- [ ] **Step 5: Commit.**
  - Message: `feat: per-player filter applies the host's resource sharing`

### Task 3: Host setting, stream state and protocol 9

**Files:**
- Modify: `FazStellarisModmanager.Core/AppSettings.cs`
- Modify: `FazStellarisModmanager.Core/Session/SessionMessages.cs`
- Modify: `FazStellarisModmanager.Core/Session/SessionProtocol.cs`
- Modify: `FazStellarisModmanager.Core/Session/SessionHost.cs`
- Modify: `FazStellarisModmanager.Core/Session/SessionService.cs`
- Test: `SessionProtocolTests.cs`, `AppSettingsTests.cs`, `SessionServiceTests.cs`

**Interfaces:**
- Consumes: `ResourceSharing` and `LiveFilter.For(snapshot, viewer, sharing)` (Task 2).
- Produces:
  - **`AppSettings`** gets two parameters, appended: `bool StreamResources = true, bool StreamResourcesEveryone = false`.
  - **`StreamingState`** becomes `public sealed record StreamingState(bool LiveGame, bool Technology, bool Resources = false, bool EveryoneResources = false)`.
  - **`StreamModes`:**
    - `public static ResourceSharing SharingFor(bool resources, bool everyone)` returns Off when `!resources`, otherwise Everyone when `everyone`, otherwise Own.
    - `public static ResourceSharing SharingFor(AppSettings s)`.
    - `public static StreamingState StateFor(StreamMode mode, ResourceSharing sharing)`. `Resources` is true only when `mode == LiveGame && sharing != Off`. `EveryoneResources` is true only when `Resources && sharing == Everyone`.
    - The one-argument `StateFor` is removed.
  - **`SessionHost`:**
    - `public ResourceSharing Sharing { get; }`, read under `_gate`. It starts at Off.
    - `public void SetResourceSharing(ResourceSharing sharing)`, which mirrors `SetMode`:
      - no-op when unchanged;
      - bump the generation and reset the last-sent figures;
      - enqueue `StateFor(_mode, sharing)` and `SendLive` to every peer.
    - `SetMode` and the join path send `StateFor(_mode, _sharing)`.
    - `SendLive` uses `LiveFilter.For(live, p.LiveCountry, _sharing)`.
  - **`SessionService`:**
    - `public Task SetResourceSharingAsync(bool resources, bool everyone)`:
      - under `_streamGate`, saves `StreamResources` and `StreamResourcesEveryone`;
      - while hosting, calls `host.SetResourceSharing(StreamModes.SharingFor(resources, everyone))`;
      - then `RaiseChanged()`.
    - `ConfigureStreaming` calls `host.SetResourceSharing(StreamModes.SharingFor(manager.Settings))` before `host.UpdateLive`.
    - `HostStreaming` returns `StreamModes.StateFor(h.Mode, h.Sharing)`.

- [ ] **Step 1: Write the failing tests.**
  - **`SessionProtocolTests`:**
    - `Protocol_is_version_8` becomes `Protocol_is_version_9`.
    - In the theory `Live_game_wins_and_includes_the_techs`, the last assert becomes `StateFor(mode, ResourceSharing.Off)`.
    - New theory `Resources_are_shared_only_with_the_live_game` over `(mode, sharing) → expected`:
      - `(LiveGame, Own) → (true,true,true,false)`
      - `(LiveGame, Everyone) → (true,true,true,true)`
      - `(LiveGame, Off) → (true,true,false,false)`
      - `(Technology, Everyone) → (false,true,false,false)`
      - `(Off, Own) → (false,false,false,false)`
    - New theory `Sharing_follows_the_two_switches`:
      - `(false,false)` and `(false,true)` → Off;
      - `(true,false)` → Own;
      - `(true,true)` → Everyone;
      - plus `SharingFor(new AppSettings()) == ResourceSharing.Own`.
  - **`AppSettingsTests`:** `Resource_streaming_defaults_and_round_trips`.
    - `new AppSettings()` has `StreamResources == true` and `StreamResourcesEveryone == false`.
    - Saving `(false, true)` with `SettingsStore` and loading it back gives `(false, true)`.
  - **`SessionServiceTests`:**
    - Update every `new StreamingState(true, true)` that describes a live game stream under default settings to `new StreamingState(true, true, true, false)`. Technology-only and off states keep their two-argument form.
    - New `Resource_sharing_persists_resends_and_filters_per_player`:
      - Use a local helper `EconomySaveAt(path)`, a copy of `SaveAt(path, false)` with:
        - `Cli`'s country 1 `ContactedIds = [0]`;
        - every country `Resources = { ["energy"] = new(id + 1, 1) }`;
        - countries 0 and 1 with a one-line `Budget`.
      - The host streams the live game with this reader, and `Cli` joins.
      - Defaults: wait for the client's view. Country 1 has non-null `Resources` and `Budget`. Country 0 has null `Resources`. `client.Session.HostStreaming == new StreamingState(true, true, true, false)`.
      - `SetResourceSharingAsync(true, true)`:
        - `host.SavedSettings` has `(StreamResources, StreamResourcesEveryone) == (true, true)`;
        - wait until country 0 has `Resources["energy"].Stockpile == 1` and a null `Budget`;
        - the client's `HostStreaming == (true,true,true,true)`.
      - `SetResourceSharingAsync(false, true)`: wait until no country in the client's view has `Resources`, and `HostStreaming == (true,true,false,false)`.

- [ ] **Step 2: Build and run the three test classes.** Expected: compile failures.

- [ ] **Step 3: Implement the interfaces above.**
  - The XML doc on `SessionProtocol.Version` stays.
  - The doc on `StreamingState` mentions the two resource values.

- [ ] **Step 4: Run the three classes, then the full suite.** Expected: pass.

- [ ] **Step 5: Commit.**
  - Message: `feat: host chooses resource sharing (own or everyone's) for the live game stream; protocol 9`

### Task 4: Resource catalog (names, icons, groups) for the current list

**Files:**
- Create: `FazStellarisModmanager.Core/Saves/ResourceCatalog.cs`
- Create: `FazStellarisModmanager/Services/LiveContentPaths.cs`
- Create: `FazStellarisModmanager/Services/LiveResourceService.cs`
- Modify: `FazStellarisModmanager/Services/DiploEnricher.cs`, to use `LiveContentPaths`
- Modify: `FazStellarisModmanager/AppServices.cs`
- Test: create `FazStellarisModmanager.Tests/ResourceCatalogTests.cs`

**Interfaces:**
- Produces, in Core (namespace `FazStellarisModmanager.Core.Saves`):
  ```csharp
  public enum ResourceGroup { Economy, Research, Strategic, Mods }
  public sealed record ResourceDef(string Key, string Name, ResourceGroup Group, string? IconUri, string? ModName, bool Hidden, int Order);
  public sealed class ResourceCatalog
  {
      public static ResourceCatalog Empty { get; }
      public static ResourceCatalog Of(IEnumerable<ResourceDef> defs, IReadOnlyDictionary<string, string>? categoryNames = null);
      public static ResourceCatalog From(MarketCatalog market, IReadOnlySet<string> baseKeys, IReadOnlyDictionary<string, string> categoryNames);
      public static ResourceCatalog Load(IReadOnlyList<ContentSource> sources, IconCache icons, ICollection<string> warnings, CancellationToken ct = default);
      public ResourceDef Find(string key);         // unknown → (key, Pretty(key), Mods, null, null, false, int.MaxValue)
      public string CategoryName(string category); // localised name; "none" → "Other"; else Pretty
      public static bool IsResearch(string key);   // physics_research, society_research, engineering_research
      public static string Pretty(string key);     // "subject_tax" → "Subject tax"
  }
  ```
- **Group rule in `From`:**
  1. `IsResearch(key)` → Research.
  2. Else, a key not in `baseKeys` → Mods, with `ModName = info.SourceName`.
  3. Else, category basic or advanced → Economy; strategic or rare → Strategic; anything else → Economy.
  - `Order` is the index in `market.Resources`. `Name` and `IconUri` come from `ResourceInfo`. `Hidden` comes from `ResourceInfo.Hidden`. Keys match case-insensitively.
- **`Load`:**
  - Calls `Localisation.Load`, `MarketCatalog.Build(sources, loc, warnings, ct)`, `SpriteIndex.Build` and `.LoadIcons(sources, sprites, icons)`.
  - `baseKeys` are the top-level block keys of `common/strategic_resources` files in sources with `IsBaseGame`.
  - `categoryNames` maps each top-level key of `common/economic_categories` (from all sources, via `MarketCatalog.Winners`) to `loc.Get(key)` when it is non-empty.
- **App:**
  - `internal static class LiveContentPaths { public static List<(string Name, string Path, bool IsBase)> For(ModManagerService manager) }` holds the body of `DiploEnricher.ContentPaths` moved there unchanged. `DiploEnricher` calls it.
  - `public sealed class LiveResourceService(ModManagerService manager)`:
    - `ResourceCatalog Current` (`Empty` until loaded);
    - `event Action? Changed`;
    - `void EnsureLoaded()`. It starts a background load when the content paths differ from the last load's and no load is running.
    - Loading opens a `ContentSource` per path, as `DiploEnricher.Load` does, and builds with `new IconCache(manager.Paths.Icons)`. It disposes the sources, sets `Current` and raises `Changed`.
    - Any exception keeps the previous catalog and is not retried until the paths change.
  - Register it in `AppServices` as a singleton, next to `DiploEnricher`.

- [ ] **Step 1: Write the failing tests** in `ResourceCatalogTests`.
  - Use `MarketFixture`. Follow the localisation fixture format in `MarketCatalogTests.cs` near line 179.
  - **Fixture content:**
    - Base `common/strategic_resources/00_r.txt` defines:
      - `energy` (category basic), `trade` (advanced), `unity` (other), `physics_research` (other);
      - `volatile_motes` (strategic), `nanites` (rare);
      - `secret` (category other, `visibility_prerequisite = { always = no }`).
    - Mod `Gigastructural Engineering` `common/strategic_resources/giga.txt` defines `giga_sr_negative_mass` (rare) and redefines `energy`.
    - Base `common/economic_categories/00_c.txt` has `subject_tax = { }` and `planet_jobs = { }`.
    - Base English localisation: `subject_tax:0 "Subject Taxes"` and `giga_sr_negative_mass:0 "Negative Mass"`.
  - The tests:
    - `Groups_follow_category_and_source`:
      - with `ResourceCatalog.Load(fx.Sources, new IconCache(<temp dir>), fx.Warnings)`:
        - `energy` is Economy with `ModName == null` (the base defines it, even though a mod overrides it);
        - `trade` and `unity` are Economy;
        - `physics_research` is Research;
        - `volatile_motes` and `nanites` are Strategic;
        - `giga_sr_negative_mass` is Mods, named "Negative Mass", with `ModName == "Gigastructural Engineering"`;
        - `secret.Hidden` is true;
      - `Find("trade").Order < Find("volatile_motes").Order`.
    - `Categories_use_their_localised_names`:
      - `CategoryName("subject_tax") == "Subject Taxes"`
      - `CategoryName("planet_jobs") == "Planet jobs"` (no localisation)
      - `CategoryName("none") == "Other"`
    - `Unknown_key_falls_back_to_mods_with_a_readable_name`: `ResourceCatalog.Empty.Find("acot_sr_dark_energy")` has:
      - `Group == Mods`
      - `Name == "Acot sr dark energy"`
      - `IconUri == null`
      - `Hidden == false`
    - `Empty_catalog_names_categories_from_keys`: `ResourceCatalog.Empty.CategoryName("subject_tax") == "Subject tax"`.

- [ ] **Step 2: Build and run `ResourceCatalogTests`.** Expected: compile failure.

- [ ] **Step 3: Implement the Core class, then the app service, `LiveContentPaths` and the registration.**

- [ ] **Step 4: Run `ResourceCatalogTests`, then the full suite, and build the solution.** Expected: pass, with a clean build.

- [ ] **Step 5: Commit.**
  - Message: `feat: resource catalog for the live game: names, icons and groups from the current list`

### Task 5: My empire logic and number formats

**Files:**
- Create: `FazStellarisModmanager.Core/Saves/ResourceView.cs`
- Create: `FazStellarisModmanager.Core/Saves/ResourceFormat.cs`
- Test: create `FazStellarisModmanager.Tests/ResourceViewTests.cs`

**Interfaces:**
- Consumes: `ResourceCatalog`, `ResourceDef` and `ResourceGroup` (Task 4); `ResourceAmounts`, `CountryBudget` and `GameSnapshot.Sharing` (Tasks 1 and 2).
- Produces:
  ```csharp
  public enum ResourcePanel { TechOnly, NoViewer, NotShared, NoData, Ready }
  public sealed record ResourceCard(ResourceDef Def, double? Stockpile, double Net);
  public sealed record ResourceCardGroup(ResourceGroup Group, IReadOnlyList<ResourceCard> Cards);
  public sealed record BreakdownLine(string Name, double Amount);
  public sealed record ResourceBreakdown(double IncomeTotal, IReadOnlyList<BreakdownLine> Income, double ExpenseTotal, IReadOnlyList<BreakdownLine> Expenses);
  public static class ResourceView
  {
      public static ResourcePanel State(GameSnapshot snapshot, SaveCountry? me);
      public static bool CanCompare(GameSnapshot snapshot);           // Sharing is null or Everyone
      public static IReadOnlyList<ResourceCardGroup> Cards(SaveCountry me, ResourceCatalog catalog);
      public static string? DefaultSelection(IReadOnlyList<ResourceCardGroup> groups);
      public static ResourceBreakdown? Breakdown(SaveCountry me, string resource, ResourceCatalog catalog);
      public static bool IsZero(double value);                        // |value| < 0.05
  }
  public static class ResourceFormat
  {
      public static string Compact(double v); // stockpiles
      public static string Net(double v);     // signed monthly net
      public static string Exact(double v);   // hover text, "N1"
  }
  ```
- **`State`**, checked in this order:
  1. `snapshot.TechOnly` → TechOnly;
  2. `me` null → NoViewer;
  3. `snapshot.Sharing == Off` → NotShared;
  4. `me.Resources` null → NoData;
  5. otherwise Ready.
- **`Cards`:**
  - Groups come in enum order, and empty groups are left out.
  - Cards are ordered by `Def.Order`, then key.
  - Hidden definitions are dropped.
  - A card with `(Stockpile is null or IsZero(Stockpile)) && IsZero(Net)` is dropped.
- **`DefaultSelection`:** "energy" when present, else the first card's key, else null.
- **`Breakdown`:**
  - Null when `me.Budget` is null.
  - Only the lines for `resource`. Lines with the same category are summed. Names come from `catalog.CategoryName`.
  - Each side is sorted by amount (descending), then name. Totals are the sums.

- [ ] **Step 1: Write the failing tests.**
  - `State_reports_each_reason_there_is_nothing_to_show`: one assert per row of the state list above, plus Ready.
  - `Cards_group_order_and_leave_out_hidden_and_empty`. Build the catalog with `ResourceCatalog.Of`:
    - energy (Economy, Order 0), minerals (Economy, 1), physics_research (Research, 2), giga_x (Mods, 3, ModName "Giga"), hidden_r (Economy, 4, Hidden).
    - Give `me` these resources:
      - energy `(100, 5)`, minerals `(0, 0.01)`, physics_research `(null, 12)`, giga_x `(10, 0)`, hidden_r `(5, 1)`, mystery `(3, 0)`.
    - Expected groups:
      - `[Economy: energy]`
      - `[Research: physics_research]`
      - `[Mods: giga_x, mystery]`
    - `DefaultSelection == "energy"`.
  - `Breakdown_sums_categories_and_sorts_each_side`. The budget has:
    - Income: `("subject_tax","energy",4547.7)`, `("planet_buildings","energy",133.9)`, `("planet_buildings","energy",10)`, `("country_base","minerals",21)`.
    - Expenses: `("ships","energy",1623.2)`, `("none","energy",3)`.
    - The catalog names `subject_tax` as "Subject Taxes".
    - For "energy":
      - Income is `[("Subject Taxes",4547.7), ("Planet buildings",143.9)]`, with `IncomeTotal` 4691.6.
      - Expenses is `[("Ships",1623.2), ("Other",3)]`, with `ExpenseTotal` 1626.2.
    - Use 6-place precision.
  - `Compact_formats_stockpiles`:
    - `Compact(560.24) == "560"`
    - `Compact(1441) == "1,441"`
    - `Compact(10000) == "10.0K"`
    - `Compact(166030.7604) == "166.0K"`
    - `Compact(1234567) == "1.2M"`
    - `Compact(2.5e9) == "2.5B"`
    - `Compact(-1500) == "−1,500"`
  - `Net_formats_signs_and_zero`:
    - `Net(28.5) == "+28.5"`
    - `Net(11.5) == "+11.5"`
    - `Net(5) == "+5"`
    - `Net(471.2) == "+471"`
    - `Net(39162.04) == "+39.2K"`
    - `Net(-12908.2) == "−12.9K"`
    - `Net(-3) == "−3"`
    - `Net(0) == "±0"`
    - `Net(0.04) == "±0"`
    - `Net(-0.04) == "±0"`
  - `Exact_shows_one_decimal`: `Exact(166030.7604) == "166,030.8"` and `Exact(-22000) == "−22,000.0"`.

- [ ] **Step 2: Build and run `ResourceViewTests`.** Expected: compile failure.

- [ ] **Step 3: Implement.** The format rules:
  - `Compact`: `|v| < 10,000` → "N0". Otherwise K, M or B (1e3, 1e6, 1e9) with "0.0".
  - `Net`: `IsZero` → "±0". Otherwise a sign, then:
    - `|v| < 100` → "0.#";
    - `|v| < 10,000` → "N0";
    - else the `Compact` suffix form.
  - All formatting uses the invariant culture, with "−" for negatives.

- [ ] **Step 4: Run `ResourceViewTests`, then the full suite.** Expected: pass.

- [ ] **Step 5: Commit.**
  - Message: `feat: live game resources: cards, breakdown and number formats`

### Task 6: Compare logic

**Files:**
- Create: `FazStellarisModmanager.Core/Saves/ResourceCompare.cs`
- Test: create `FazStellarisModmanager.Tests/ResourceCompareTests.cs`

**Interfaces:**
- Consumes: `LiveBoard.Build` and `BoardRow` (existing); `ResourceCatalog`, `ResourceGroup` and `ResourceView.IsZero` (Tasks 4 and 5).
- Produces:
  ```csharp
  public sealed record CompareRow(BoardRow Board, IReadOnlyDictionary<string, ResourceAmounts>? Resources);
  public static class ResourceCompare
  {
      public static IReadOnlyList<CompareRow> Rows(GameSnapshot snapshot, int viewerId, bool playersOnly);
      public static IReadOnlyList<string> Columns(IReadOnlyList<CompareRow> rows, ResourceGroup? group, ResourceCatalog catalog); // null group = All
      public static double? Value(CompareRow row, string key, bool income);
      public static IReadOnlyList<CompareRow> Sort(IReadOnlyList<CompareRow> rows, string key, bool income, bool worstFirst);
      public static IReadOnlyDictionary<int, IReadOnlyDictionary<string, int>> Ranks(IReadOnlyList<CompareRow> rows, IReadOnlyList<string> columns, bool income);
  }
  ```
- **`Rows`:**
  - Built from `LiveBoard.Build(snapshot, viewerId)`. Known rows take their country's `Resources`; unknown rows get null, even when the unfiltered snapshot has data.
  - `playersOnly` keeps only rows with `IsViewer` or a non-null `PlayerName`.
- **`Columns`:**
  - Keys from the known rows' `Resources`, excluding hidden definitions and keys outside `group`.
  - A key is kept when any known row has a non-zero stockpile **or** net for it, so columns don't jump when switching Stockpile and Income.
  - Ordered by group (enum order), then `Order`, then key.
- **`Value`:**
  - Null for unknown rows.
  - A missing key gives 0.
  - With `income` or `ResourceCatalog.IsResearch(key)`, it is `Net`; otherwise `Stockpile ?? 0`.
- **`Sort`:**
  - Known rows by `Value`, descending (ascending when `worstFirst`).
  - Ties go by `Board.Rank`, then `Board.Id`.
  - Unknown rows go last, by `Rank` and then `Id`, in both directions.
- **`Ranks`:**
  - For each column, among the known rows passed in: 1 + the number of strictly greater values.
  - Unknown rows have no entry.

- [ ] **Step 1: Write the failing tests.**
  - Build snapshots with `SaveCountry` constructors, as `LiveBoardTests` does. Set:
    - type "default";
    - victory ranks 1 to 4;
    - players `("Host",0)` and `("Guest",1)`;
    - viewer 0 with `ContactedIds = [1, 2]`; country 3 uncontacted.
  - Every country, country 3 included, has `Resources`.
  - The tests:
    - `Rows_follow_the_scoreboard_and_hide_unknown_resources`: 4 rows in victory order. Country 3's row is unknown, with null `Resources`.
    - `Players_only_keeps_you_and_other_players`: ids `[0, 1]`.
    - `Research_always_compares_income`: `Value(row, "physics_research", income: false) == Net`.
    - `Missing_resource_counts_as_zero`: `Value(row, "energy", false) == 0` when that row lacks energy.
    - `Sort_best_first_flips_and_keeps_unknown_last`:
      - energy stockpiles `0:100, 1:300, 2:300`;
      - best first gives `[1, 2, 0, 3]` (the tie goes by victory rank);
      - worst first gives `[0, 1, 2, 3]`.
    - `Ranks_share_ties_and_skip_unknown`: the same values give ranks `1:1, 2:1, 0:3`. Country 3 has no entry.
    - `Columns_skip_hidden_and_all_zero_and_follow_group_order`. The catalog has:
      - energy (Economy), minerals (Economy, all zero), volatile_motes (Strategic), giga_x (Mods), hidden_r (Hidden).
      - `Columns(rows, null, cat)` gives `[energy, volatile_motes, giga_x]`.
      - `Columns(rows, ResourceGroup.Strategic, cat)` gives `[volatile_motes]`.
    - `Viewer_alone_ranks_first`: a viewer with no contacts, and `playersOnly: true`. One known row, and `Ranks[0]["energy"] == 1`.

- [ ] **Step 2: Build and run `ResourceCompareTests`.** Expected: compile failure.

- [ ] **Step 3: Implement.**

- [ ] **Step 4: Run `ResourceCompareTests`, then the full suite.** Expected: pass.

- [ ] **Step 5: Commit.**
  - Message: `feat: live game resources compare: rows, columns, sorting and ranks`

### Task 7: Live Game page: Resources view

**Files:**
- Create: `FazStellarisModmanager/Components/LiveFlags.cs`
- Create: `FazStellarisModmanager/Components/LiveResources.razor`
- Modify: `FazStellarisModmanager/Pages/LiveGamePage.razor`
- Modify: `FazStellarisModmanager/wwwroot/css/site.css`

**Interfaces:**
- Consumes: `LiveResourceService` (Task 4); `ResourceView`, `ResourceFormat` and `ResourcePanel` (Task 5); `ResourceCompare` (Task 6).
- Produces:
  - `public static class LiveFlags { public static string Color(CountryFlag? flag); public static string Initial(string name); }`. These are `LiveGamePage`'s `FlagColor`, `Initial` and the `Colors` table, moved unchanged. `LiveGamePage` uses them.
  - The `LiveResources` component, with parameters `[Parameter] GameSnapshot Snapshot` and `[Parameter] SaveCountry Me`.

- [ ] **Step 1: Build `LiveGamePage`'s view tabs.**
  - Where the page now renders `live-grid` (a snapshot and `me` known), render tabs **Scoreboard | Resources** above it.
  - Keep the choice in a field for the page's lifetime.
  - Scoreboard renders today's `live-grid` unchanged. Resources renders `<LiveResources Snapshot="snap2" Me="me" />`.
  - The tech-only note and the "Choose who you are" prompt stay as they are, before the tabs.

- [ ] **Step 2: Build the `LiveResources` component.**
  - **Setup:** inject `LiveResourceService`. On init call `EnsureLoaded()` and subscribe to `Changed` (`InvokeAsync(StateHasChanged)`). Unsubscribe on dispose.
  - **`ResourceView.State`:**
    - NotShared shows: "The host isn't sharing resources. Ask the host to turn on Resources in the Session tab."
    - NoData shows: "This save has no resource data."
  - **Ready:** a switch **My empire | Compare**. Compare shows only when `ResourceView.CanCompare(Snapshot)`.
  - **My empire** (mockup v1, `.superpowers/brainstorm/1449-1796418097/content/live-resources.html`):
    - Group headings: "Economy", "Research" (with "monthly only, never stockpiled"), "Strategic", "From mods".
    - Each card: the icon (when `IconUri` is set), the name, `Compact(stockpile)` with an `Exact` title, and `Net(net)` coloured `pos`, `neg` or `zero`.
    - Research cards show only the net. Mod cards show a tag with `ModName` (full name as the title).
    - Clicking a card selects it; the first selection is `DefaultSelection`. The side panel shows:
      - the name;
      - "Stockpile" (`Exact`) and "Last month" (`Net`);
      - "Income" with its total and the 5 biggest lines, plus "+ N more", which expands the rest;
      - "Expenses" the same way, with amounts shown as negatives.
    - Footnote: "Values from the latest save: stockpiles as saved, nets over the whole of last month. Resources at 0 with no income are left out. Hover a stockpile for the exact number."
  - **Compare** (mockup v2, layout A, `.superpowers/brainstorm/1449-1796418097/content/live-resources-v2.html`):
    - Chips "Economy", "Research", "Strategic", "From mods" and "All". All maps to a null group.
    - A switch "Stockpile" | "Income / month", and a checkbox "Players only".
    - Table header: "#", "Empire", then one button per column: icon, name, " / month" for research, and ▼ or ▲ on the active column.
      - Title: "Click to sort; click again to flip best/worst".
      - Clicking the active column flips it; clicking another sorts it best first.
    - The sort key resets to the first column when the group changes, or when the key isn't among the columns.
    - **Rows:**
      - "#" is the row's 1-based place in the current order;
      - the flag uses `LiveFlags`, or "?" for unknown rows;
      - the name is `Board.Name`, with a "YOU" or player tag like the scoreboard's;
      - the viewer's row gets class `me`, and unknown rows `unknown`.
    - **Cells:**
      - `Compact` (stockpile) or `Net` (income or research), with an `Exact` title;
      - the rank as `<span class="r">#n</span>`, plus class `top` for #1;
      - "?" for unknown rows.
    - The table scrolls sideways when "All" is chosen.

- [ ] **Step 3: Add the CSS to `site.css`,** using the app's existing variables and the mockups' look.
  - Keep the new selectors under a `.live-res` root class and the tabs under `.live-views`.

- [ ] **Step 4: Build the solution and run the full suite.**
  - Expected: a clean build and all tests passing.
  - The app is not launched: the user checks the screen.

- [ ] **Step 5: Commit.**
  - Message: `feat: Live Game Resources view: my empire cards and breakdown, compare table`

### Task 8: Session tab: Resources switch and client pill

**Files:**
- Modify: `FazStellarisModmanager.Core/Session/SessionView.cs`
- Modify: `FazStellarisModmanager/Pages/SessionPage.razor`
- Modify: `FazStellarisModmanager/wwwroot/css/site.css`
- Test: `FazStellarisModmanager.Tests/SessionViewTests.cs`

**Interfaces:**
- Consumes: `StreamingState.Resources` and `EveryoneResources`, and `SessionService.SetResourceSharingAsync` (Task 3).
- Produces:
  - `public static string ResourceStatus(bool liveGame, bool resources, string? lastSentDate)`
  - `public static string ResourcePill(StreamingState s)`

- [ ] **Step 1: Write the failing tests** in `SessionViewTests`.
  - `Resource_status_needs_the_live_game`:
    - `ResourceStatus(false, true, "2405.02.25") == "Needs Live game"`
    - `ResourceStatus(true, false, null) == "Off"`
    - `ResourceStatus(true, true, null) == "On · waiting for the next save"`
    - `ResourceStatus(true, true, "2405.02.25") == "Sent with 2405.02.25"`
  - `Resource_pill_names_the_scope`:
    - `(true,true,true,true)` → "resources: everyone's ✓"
    - `(true,true,true,false)` → "resources: own ✓"
    - `(true,true,false,false)` → "resources off"

- [ ] **Step 2: Build and run `SessionViewTests`.** Expected: compile failure.

- [ ] **Step 3: Implement the two methods.** Then change `SessionPage.razor`:
  - **Fields:** `streamRes` and `streamResEveryone`, loaded with `streamLive` and `streamTech` from `settings.StreamResources` and `settings.StreamResourcesEveryone`.
  - **A third `tog` button** in the host's "Streaming to players" panel:
    - title "Resources";
    - description "Stockpiles and last month's net, modded resources included. Needs Live game.";
    - status `SessionView.ResourceStatus(streamLive, streamRes, Session.LastLiveSentDate)`;
    - disabled while `!streamLive`.
  - **Under it, a two-option segment** "Each player's own" | "Everyone's":
    - disabled unless `streamLive && streamRes`;
    - the hint "Everyone's: players also see the empires they've met, like the scoreboard."
  - **Behaviour:** toggling or picking calls `Session.SetResourceSharingAsync(streamRes, streamResEveryone)`, with the same busy handling as the existing toggles (`streamBusy`).
  - **Client "Host streams:" row:** a third pill with `SessionView.ResourcePill(streams)`, with class `off` when `!streams.Resources`.
  - **CSS:** add the segment styles (`.seg`, `.seg .on`, disabled state) to `site.css`, next to the stream panel's styles.

- [ ] **Step 4: Run `SessionViewTests`, then the full suite, and build the solution.** Expected: pass.

- [ ] **Step 5: Commit.**
  - Message: `feat: Session tab Resources switch with own or everyone's, and the client's resources pill`

### Task 9: Real-data check (controller; nothing committed)

- [ ] **Step 1: Write a throwaway xUnit test in the scratchpad.** It runs `SaveReader.Read` on a copy of the user's 2405.02.25 save; the gamestate is already extracted at `scratchpad/save/gamestate`, so `GamestateScanner.ScanWithGlobals` can run on its bytes. Assert for country 0:
  - energy stockpile 166,030.8 and net about +17,162;
  - trade net about +6,947;
  - Sentient Metal 92,687.4, net +471;
  - Dark Energy 9,898.2.
  - The energy net is within a few hundred of the +17,059 stockpile change from `scratchpad/jan` (autosave 2405.01.01).
- [ ] **Step 2: Time `ScanWithGlobals`** on that gamestate, 3 runs each, at `master` and on the branch.
  - Expected: the branch is under 10% slower.
- [ ] **Step 3: Serialise per-player views with the session's JSON options** (`Framing`): `LiveFilter.For(snapshot, 0, Own)` and `LiveFilter.For(snapshot, 0, Everyone)`.
  - Report both sizes against `Off`.
- [ ] **Step 4: Report the figures to the user** before they test. Nothing from this task is committed.
