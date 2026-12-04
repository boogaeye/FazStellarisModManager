# Live Game — Resources (design)

## Goal
The Live Game tab gets a **Resources** view next to the scoreboard. It shows every resource the empire has, **modded resources included**, with:
- stockpiles;
- last month's net income;
- where each resource came from and went.

The **host chooses** what players get through the session with a new **Resources** switch, and picks one of two scopes:
- **Each player's own:** each player sees only their own empire.
- **Everyone's:** players also get a **Compare** view: a scoreboard of resources across the empires they have met, which they can sort by stockpile or by income.

Why: in multiplayer the user wants to keep an eye on the economy, their own and, when the host allows it, everyone's, the way the scoreboard already does for power and score. Modded resources (ACOT, Gigastructures, …) matter as much as the base game's.

Mockups (approved):
- `.superpowers/brainstorm/1449-1796418097/content/live-resources.html` (v1): the My empire view, the breakdown panel and the host switch.
- `.superpowers/brainstorm/1449-1796418097/content/live-resources-v2.html` (v2): the host's scope choice and **layout A** of Compare, which the user picked. Layout B (one resource at a time) was rejected.

## Goals, non-goals, anti-goals
- **Goals**
  - Own empire: every visible resource with its stockpile and last month's net.
  - Own empire: a breakdown of last month's income and expenses per resource, with the game's line names.
  - Compare (when allowed): one row per empire and one column per resource. Resource groups, a Stockpile / Income switch, sorting and ranks work like the scoreboard.
  - The host decides: resources off, each player's own, or everyone's.
  - Modded resources get their real names and icons.
- **Non-goals**
  - History or graphs over time.
  - Market prices.
  - Breakdowns of other empires' budgets.
  - Resources in the Technology-only stream.
- **Anti-goals** (failure even if it works)
  - The full Live game read getting noticeably slower: it already "can make the game stutter on big saves".
  - The stream sending a client another country's budget breakdown, or any resource of an empire the client's chosen country hasn't met.
  - Pictures or localisation sent over the session.
- **Known limits (accepted by the user):** the host's choice controls what the **stream** sends for the country a client views as. It is not anti-cheat.
  - **"Viewing as"** stays as today: a client may pick any player's country (`SessionHost` accepts any country in `live.Players`) and then gets that country's view, budget included. The user chose not to add rules for one player per empire.
  - A client can still read their own local autosave with the mod manager outside a session.

## Research findings (the user's 2405.02.25 MP save, 325 MB gamestate)

### Stockpiles
Each country has a block:
```
modules={ … standard_economy_module={ resources={ energy=166030.7604 … acot_sr_dark_energy=9898.19296 giga_sr_sentient_metal=92687.40109 } } … }
```
- It holds every stockpiled resource, base game and mods.
- Research is never in it.
- `modules` also holds big unrelated blocks (exploration, leaders, diplomacy, casus belli lists).

### Budget
```
budget={ current_month={…} last_month={ income={ <category>={ <resource>=x … } … } expenses={ … } balance={ … } } }
```
- Expenses are stored as positive numbers.
- Per resource, the sum of `income` minus the sum of `expenses` equals the sum of `balance`. Checked for energy: 56,283.4 − 17,121.3 = 39,162.0.
- Research income is only here.
- There is a `none` category (energy=3 in expenses).
- `last_month` also has `trade_income`, `trade_expenses` and `trade_balance`. Each holds one category, `monthly_trades`, which is the Galactic Market's automatic monthly trades.
  - For country 0, `trade_balance` is energy −22,000 and trade +6,199.
  - The base game localises it as `monthly_trades:0 "Monthly Trades"`.
  - The stockpile follows it: energy went from 148,971 (autosave 2405.01.01) to 166,031 (2405.02.25), one monthly tick apart. That is +17,059, close to 39,162 − 22,000.
- Country 0 has 46 income categories, 67 expense categories and 84 balance categories in last_month.

### Resource definitions
`common/strategic_resources/00_strategic_resources.txt` defines each resource's `category`:
- **basic:** energy, minerals, food.
- **advanced:** trade, consumer_goods, alloys, biomass.
- **strategic:** volatile_motes, exotic_gases, rare_crystals.
- **rare:** sr_living_metal, sr_zro, sr_dark_matter, nanites, minor_artifacts, astral_threads.
- **other:** physics/society/engineering_research, influence, unity, menace, integrity, willpower, advanced_logic, feral_insight, entropy_crystals.

Other facts:
- `visibility_prerequisite = { always = no }` marks a hidden resource (`ResourceInfo.Hidden`).
- `MarketCatalog` already reads every resource of the current list, base game and mods, with:
  - its localised name;
  - its category;
  - its winning source (`ResourceInfo.SourceName`);
  - its icon (`LoadIcons`).

### Budget line names
The localisation key is the economic category key itself:
- `country_base:0 "Base"`
- `planet_buildings:0 "Buildings"`
- `subject_tax:0 "Subject Taxes"`
- `ships:0 "Ships"`
- `orbital_mining_deposits:0 "Mining Deposits"`
- `trade_policy: "Trade Policy"`

Mod categories come with their mod's localisation.

## Approaches
1. **Ride on the Live game stream (picked by the user).**
   - The full save read also takes each country's stockpiles and last month's budget.
   - The per-player filter applies the host's resource choice.
   - Names and icons are resolved on each player's own machine from the current list. A session keeps everyone's list the same.
   - Trade-offs: resources need Live game on, and the full read gets a little heavier.
2. **A separate resources-only reader**, like the light Technology reader, so resources work without Live game.
   - Rejected: "Everyone's" needs names, flags and contacts for every empire, which is most of the full read anyway. It would be a third save reader and would duplicate the contact rules.
3. **The host sends names and icons.**
   - Rejected: pictures would make the stream heavy, and players already have the same mods.

## Design

### 1. Reading (Core, `Saves/`)
- **`SaveCountry` gets two optional members** (shapes are a suggestion; the builder may adjust):
  - `IReadOnlyDictionary<string, ResourceAmounts>? Resources`: per resource key, `ResourceAmounts(double? Stockpile, double Net)`.
    - `Stockpile` is null when the key isn't in the stockpile block (research).
    - `Net` is last month's income minus expenses for that key, **including the market's monthly trades** (`trade_income` minus `trade_expenses`), or 0.
      - My call: the stockpile really moves by that amount (see Research findings), and the game lists Monthly Trades in its budget.
    - Every key in the stockpile block or the budget is included.
  - `CountryBudget? Budget`: last month's lines, as `CountryBudget(IReadOnlyList<BudgetLine> Income, IReadOnlyList<BudgetLine> Expenses)` with `BudgetLine(string Category, string Resource, double Amount)`.
    - The lines come from `income` and `expenses` as saved, plus `monthly_trades` from `trade_income` and `trade_expenses`.
    - Amounts are positive, as saved.
    - A category can appear on both sides (for example Buildings +133.9 and −317.9 energy), as in the game's own budget.
      - My call: this differs from the v1 mockup, which netted each category. The breakdown is about where a resource came from and went, and netting would hide upkeep such as Gigastructures' megastructures (+47,840 and −82.75). The card totals are the same either way.
    - Read for **player countries only**, like rosters.
- **`GamestateScanner`**
  - Fills `Resources` for every country, and `Budget` for player countries, in the full read (`ScanWithGlobals`).
  - `ScanTechs` and the tech-only reader do not change.
- **Performance constraints**
  - Do not `Parse` the whole `modules` block. Walk it with the byte reader and parse only `standard_economy_module`.
  - In `budget`, skip `current_month` and `last_month.balance`; read `income`, `expenses`, `trade_income` and `trade_expenses`.
  - For non-player countries only per-resource totals are needed, so no line lists are kept.
  - The real-data check measures the full read of the user's save before and after. The target is under 10% slower.

### 2. Sharing and filtering (Core)
- **`enum ResourceSharing { Off, Own, Everyone }`**
- **`LiveFilter.For(snapshot, viewerId, sharing)`**
  - **Off:** no country keeps `Resources` or `Budget`.
  - **Own:** the viewer keeps both. Everyone else keeps neither.
  - **Everyone:**
    - the viewer keeps both;
    - contacted countries keep `Resources` but never `Budget`;
    - uncontacted countries stay rank only, as today.
  - In every mode, any country other than the viewer has `Budget` stripped. Other player countries have one.
- **`LiveFilter.TechOnly`** carries no resources (unchanged in effect).
- **The snapshot says what it holds**, so the page knows without asking the session:
  - add a `GameSnapshot` member set by `LiveFilter.For` to the sharing it applied;
  - an unfiltered local snapshot leaves it unset, which means "local: everything, contact rules apply".
  - The representation is the builder's call.

### 3. Host setting and stream (Core `Session/`, Session tab)
- **`AppSettings`** gets `StreamResources` (default **true**) and `StreamResourcesEveryone` (default **false**).
  - My call: on with "Each player's own" by default. It only shares the player's own data, and only once the host turns Live game on.
- **`StreamingState`** gains `Resources` and `EveryoneResources`.
  - These are effective values: `Resources` is only true while Live game is on.
- **`SessionHost`**
  - Holds the current `ResourceSharing` and passes it to `LiveFilter.For` in `SendLive`. The Technology mode stays `TechOnly`.
  - Changing the sharing tells every peer the new `StreamingState` and resends the current save, the same way `SetMode` does.
- **`SessionService.SetStreamingAsync`** takes the two new values, saves them, and applies them while hosting. It starts no new reader: resources come with the full one.
- **Protocol:** `SessionProtocol.Version` goes from 8 to **9**.
- **Session tab, host's "Streaming to players" panel:** a third switch, **Resources**, styled like the others (`tog`, `sw`, `tog-body`, `st`).
  - Description: "Stockpiles and last month's net, modded resources included. Needs Live game."
  - Under it, a two-way choice **Each player's own | Everyone's**, with the line "Everyone's: players also see the empires they've met, like the scoreboard."
  - With Live game off, the switch and the choice are disabled and the status reads "Needs Live game".
  - With both on, the status reads "Sent with <date>". It reuses `LastLiveSentDate`; resources are part of the live game bytes.
- **Session tab, client:** the "Host streams:" pills get a third one:
  - "resources: own ✓", "resources: everyone's ✓" or "resources off".

### 4. Names, icons and groups (Core, client side)
- **A resource catalog for the current list**, built in the background the first time the Resources view opens and cached per list. It holds:
  - every resource from `MarketCatalog` with name, icon, category, source and hidden flag;
  - the localised names of the budget categories found in the snapshot.
  - Until it's ready, resources show prettified keys and no icons.
  - `AddonService` already builds the same pieces (`TechSources.Build`, `Localisation.Load`, `MarketCatalog.Build`, `SpriteIndex.Build`, `LoadIcons`). Whether to share that work or build a lighter resource-only catalog is the builder's call. Opening Resources must not block the page or rebuild the tech and vassal catalogs every time.
- **Groups**, each in the game's load order:
  - **Economy:** base-game resources of category basic or advanced, plus base-game category "other" resources that aren't research (influence, unity, …).
  - **Research:** physics_research, society_research, engineering_research.
  - **Strategic:** base-game category strategic or rare.
  - **From mods:** resources the base game doesn't define, tagged with the winning definition's mod name (full name on hover).
  - Keys in the save that the catalog doesn't know go in **From mods**, with a prettified key and no icon.
- **Hidden resources** (`visibility_prerequisite = { always = no }`) never show.
- **What shows:**
  - In My empire, a resource with stockpile 0 (or none) and net 0 is left out.
  - In Compare, a column shows when any shown row has a non-zero value for it.
- **Budget line names:** the localised category key, else a prettified key. `none` reads "Other".

### 5. Live Game page
- **View tabs** under the live bar: **Scoreboard | Resources**.
  - Scoreboard is today's grid, unchanged.
  - The chosen tab is kept while the page is open.
- **Resources tab states**
  - Technology-only stream: today's note, shown on both tabs.
  - Host not sharing resources: "The host isn't sharing resources. Ask the host to turn on Resources in the Session tab."
  - No viewer chosen: today's "Choose who you are" prompt.
  - Otherwise: a **My empire | Compare** switch. Compare appears only when the snapshot allows it (Everyone's, or local).
- **My empire** (mockup v1)
  - Grouped cards: Economy, Research, Strategic, From mods.
  - Each card has the icon, the name, the stockpile in compact form and the net, coloured green or red, with "±0" for zero.
  - Research cards show only the net ("monthly only, never stockpiled").
  - Hovering a stockpile shows the exact number.
  - Clicking a card selects it. The side panel then shows:
    - the exact stockpile and the net;
    - **Income**: the total, then the 5 biggest lines and a "+ N more" that expands;
    - **Expenses**: the same, shown as negatives.
  - Energy is selected first, or else the first card.
  - The footnote from v1 stays: values come from the latest save, nets cover the whole of last month, and empty resources are left out.
- **Compare** (mockup v2, layout A)
  - **Rows:** the scoreboard's rows (`LiveBoard.Build`): ranked empires as the viewer knows them, with the same flags and names, the **YOU** and player tags, and your row highlighted. Unmet empires show "?" and are listed last.
  - **Group chips:** Economy, Research, Strategic, From mods, All. "All" shows every column in group order and scrolls sideways.
  - **Stockpile | Income / month switch.** Research columns always show income, with the header marked "/ month", because research has no stockpile.
  - **Players only** checkbox: hides AI rows.
  - **Sorting:**
    - click a column header to sort by it, best first; click again to flip, as on the scoreboard;
    - the sorted column stays when switching Stockpile and Income;
    - the default is the group's first column, best first;
    - ties go by victory rank, then id.
  - **Numbering:**
    - "#" is the row's place in the current order;
    - each cell shows its rank in that column among the shown known rows (highest first, ties share a rank), with #1 in gold;
    - ranks count only the rows shown, so Players only re-ranks.
- **Numbers:**
  - compact: below 10,000 with thousands separators, and one decimal for nets below 100 (+28.5);
  - from 10,000 up in K, M or B with one decimal (166.0K);
  - nets are always signed;
  - the exact value shows on hover.
- **Local mode** (no session, or "Use my own saves"): everything is available. Compare follows the contact rules through `LiveBoard.Build`, like the scoreboard.

### 6. Tests (xUnit, TDD)
- **Scanner:** stockpiles, nets from income − expenses with monthly trades, research with no stockpile, modded keys, budget lines for player countries only, `current_month` ignored.
- **`LiveFilter.For`:**
  - each sharing mode;
  - Budget stripped from other player countries in every mode;
  - contacted vs uncontacted under Everyone's;
  - TechOnly carries nothing.
- **Host:** changing the sharing resends and sends `StreamingState`; settings round-trip; protocol 9.
- **Grouping and visibility:** groups from category and source, unknown keys in From mods, hidden resources left out, empty resources left out, the column rule.
- **Compare sort and rank logic,** in Core like `LiveBoard`: the flip, ties, Players only re-ranking, unknown rows last.
- **Number formatting.**

### 7. Real-data check (before the user tests)
- Read the user's 2405.02.25 save. Country 0's figures must match the save:
  - energy 166,030.8 stockpile, about +17,162 net (39,162.0 − 22,000 monthly trades);
  - trade net about +6,947 (748 + 6,199 monthly trades);
  - Sentient Metal 92,687.4, +471;
  - Dark Energy 9,898.2.
- Check the energy net against the stockpile change from autosave 2405.01.01 (+17,059).
- Time the full read before and after the change.
- Check the per-player view sizes for Own and for Everyone's.

## Left to the builder
- Exact record shapes and names.
- How the snapshot marks its sharing.
- Whether the resource catalog shares `AddonService`'s work.
- CSS details within the app's existing styles.
- How to fit the view tabs into `LiveGamePage.razor`. Splitting the Resources view into its own component is encouraged: the page is already about 300 lines.
