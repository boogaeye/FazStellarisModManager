# Tech Variables, Requirements, Perks in the Tech Tree and Fewer Question Marks: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Conditions the save can answer show ✓/✗, ascension perks that give technologies appear in the Tech Tree as the game draws them, and custom technologies can change event variables and require perks, traditions, civics and origins.

**Architecture:** Everything that decides something is Core code with tests: `CountryStanding` (new save facts), `ConditionEvaluator` with `ConditionData` (what the game files say), `AscensionPerk` (perk model), and additions to `CustomTech`, `TechAddonCatalog`, `TechValidator` and `AddonBuilder`. The app project adds Razor components on top.

**Tech Stack:** .NET 10, WPF + BlazorWebView, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-30-tech-variables-perks-and-conditions-design.md`

## Global Constraints

- A wrong mark is worse than a "?". Whatever cannot be read for certain stays `Truth.Unknown`.
- New facts are sent for the player's own country only. `LiveFilter.TechOnly` sends none.
- A custom technology without any new setting builds exactly the same bytes as before.
- `SessionProtocol.Version` goes from 9 to 10, once.
- No game picture is put in the repository.
- Never stage `native-loader/`, `LICENSE` or `README.md`'s license section; `git add` explicit paths only.
- Never start or stop `FazStellarisModmanager.exe`; never write to the real Stellaris, Steam or app data folders.
- Commits end with `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`.

Test: `bash <scratchpad>/t.sh <TestClass>…`; everything: `bash <scratchpad>/t.sh all`.

## Review Focus

- An older host sends no standing: every new condition is "?", nothing throws (Task 2).
- A variable the save doesn't list: `check_variable` is "?", `is_variable_set` is ✗ (Task 2).
- A planet or leader event with `has_trait` or `is_variable_set`: "?" (Task 2).
- A mod's perk without icon, description or `possible`: the card and panel still show (Tasks 3, 4).
- A custom technology made with one mod list, then built with a list that lacks its perk or civic: left out with an error, the others are built (Task 6).

---

### Task 1: The save's standing of a country

**Files:**
- Create: `FazStellarisModmanager.Core/Saves/CountryStanding.cs`
- Modify: `Core/Saves/GamestateScanner.cs`, `Core/Saves/GameSnapshot.cs` (`SaveCountry.Standing`), `Core/Saves/LiveFilter.cs`
- Test: `GamestateScannerStandingTests.cs` (new), `LiveFilterTests.cs`

**Interfaces:**
- Produces:
```csharp
public sealed record CountryStanding(
    string? GraphicalCulture, bool IsNomadic, IReadOnlyDictionary<string, double> Variables,
    IReadOnlyList<string> PolicyFlags, IReadOnlyList<string> CrisisLevels,
    bool IsSubject, bool HasSubjects, bool InFederation, bool IsCustodian, bool IsEmperor,
    string? FounderClass, IReadOnlyList<string> Megastructures);
// SaveCountry(..., CountryStanding? Standing = null)
```
- Founder traits stay in `CountryRoster.FounderTraits`.

- [ ] **Step 1: Failing tests** on a small gamestate with a player country 0 and a computer country 1:
  - country 0 with `graphical_culture="psionic_01"`, `is_nomadic=yes`, `variables={ can_ehof_supermassive=2 my_var=-3.5 }`, `policy_flags={ "slavery_allowed" }`, `crisis_progression={ path="nemesis_path" level="crisis_level_1" level="crisis_level_2" }`, `subjects={ 6 }`, `federation=2`, founder species with `class="MAM"`, a megastructure owned by 0, and `galactic_community={ leader=0 members={ 0 1 } }` gives exactly those values, `IsCustodian` true and `IsEmperor` false; with `empire=yes` the two swap.
  - without those fields: culture null, not nomadic, empty lists, all flags false. `subjects={ }` gives `HasSubjects` false; `overlord=1` gives `IsSubject` true.
  - country 1 (not a player) has `Standing` null.
  - `LiveFilterTests`: `For` keeps the viewer's `Standing` and drops it for a contacted country; `TechOnly` drops it.
- [ ] **Step 2: Run; they fail to compile, then fail**
- [ ] **Step 3: Implement.** `policy_flags`, `crisis_progression` and `subjects` join `CountryBlocks`. The standing is attached in the same final pass as the rosters, players only. `federation`/`overlord` count when they are a number other than 4294967295.
- [ ] **Step 4: Tests pass; commit** `feat: read a player country's variables, policies, crisis level and standing from the save`

### Task 2: The checker answers them

**Files:**
- Create: `FazStellarisModmanager.Core/Conditions/ConditionData.cs`
- Modify: `Core/Conditions/ConditionEvaluator.cs`, `Core/Technology/TechDatabase.cs`, `Core/Events/EventGraph.cs`, `Core/Events/EventGraphScanner.cs`, `Core/Events/WeightedChance.cs`, `Components/CondBlock.razor`, `WeightView.razor`, `EventConditions.razor`, `EventCallers.razor`, `EventCallList.razor`, `EventText.cs`, `TechSidebar.razor`
- Test: `ConditionEvaluatorTests.cs`, `ConditionDataTests.cs` (new), `WeightedChanceTests.cs`

**Interfaces:**
- Consumes: Task 1's `CountryStanding`.
- Produces:
```csharp
public sealed record ConditionData(
    Func<string, PdxBlock?> ScriptedTrigger,
    IReadOnlyDictionary<string, string>? Constants = null,                       // @name -> value
    IReadOnlyDictionary<string, IReadOnlySet<string>>? ShipCategories = null,    // graphical culture -> ship_kinds
    IReadOnlyDictionary<string, string>? Archetypes = null,                      // species class -> archetype
    Func<string, PdxBlock?>? TechPotential = null)
{ public static ConditionData From(IReadOnlyList<ContentSource> sources, …); }
public sealed class ConditionEvaluator(ConditionData data)   // the Func constructor stays
{ public ConditionNode Evaluate(PdxBlock block, EmpireFacts facts, bool aboutEmpire = true); }
// EmpireFacts gains: CountryStanding? Standing, IReadOnlySet<string> Relics, IReadOnlySet<string> FounderTraits, int? DaysPassed
// TechDatabase.Conditions : ConditionEvaluator;  EventInfo.IsAboutEmpire : bool (Type is "country_event")
```

- [ ] **Step 1: Failing tests**, one per line of the spec's table, each with a ✓, a ✗ and a "?" case, plus:
  - standing null: every new condition is "?"; the old ones answer as before;
  - `check_variable = { which = x value >= 2 }` with x = 2 is ✓ with note "now 2"; not listed: "?" with note "not set yet"; `value > @limit` uses the constant; `value > other_var` uses the other variable; `which = from.x` is "?" without a note;
  - `is_variable_set = x` ✓/✗;
  - `founder_species = { is_archetype = LITHOID }`, `founder_species?`, `owner_species`; `OR`/`NOT` and scripted triggers inside; an unknown key inside is "?";
  - `has_global_flag = @f` with `f = my_flag`; an unknown constant is "?";
  - `if = { limit = { A } B } else_if = { limit = { C } D } else = { E }`: the first holding limit decides; no branch holds and no `else` is ✓; an unknown limit is "?" unless every branch still possible gives the same answer; a lone `else` is "?";
  - `can_research_technology = tech_x` uses that potential, no potential is ✓, unknown tech is "?", a loop ends in "?";
  - `aboutEmpire: false`: `has_trait`, `is_variable_set`, `check_variable`, `exists` and `if` are "?", `has_technology` and `has_country_flag` answer as before.
  - `ConditionDataTests`: `ship_kinds` and `archetype` from game and mod files, the last definition wins; a culture without `ship_kinds` is not listed.
- [ ] **Step 2: Run; they fail**
- [ ] **Step 3: Implement.** A small internal context carries the facts, the scope (empire, species, other) and the depth. `aboutEmpire: false` switches off everything new, so those events show what they show today.
- [ ] **Step 4: Wire it.** The Tech sidebar and the event graph use the tree's `Conditions`. Event triggers, options and calls pass `aboutEmpire` from the event the condition stands in; calls from anything else pass false.
- [ ] **Step 5: Tests pass; commit** `feat: answer more conditions from the save`

### Task 3: Perks that give technologies

**Files:**
- Create: `FazStellarisModmanager.Core/Technology/AscensionPerks.cs`
- Modify: `Core/Technology/TechDatabase.cs`, `Core/Technology/GrantScanner.cs` (`GrantIndex` without hidden perks), `Core/Technology/TechTreeService.cs` (icons)
- Test: `AscensionPerksTests.cs` (new), `TechTreeServiceTests.cs`

**Interfaces:**
- Consumes: `GrantIndex`, `ConditionEvaluator`.
- Produces:
```csharp
public sealed record PerkTech(string TechKey, GrantSource Grant);
public sealed record VariableChange(string Variable, bool IsSet, string Value);   // "+1", "−2" or "2"
public sealed record AscensionPerk(string Key, string Name, string? Description, TechSourceRef Source, string? Icon,
    IReadOnlyList<PerkTech> Gives, IReadOnlyList<StatBonus> Bonuses, IReadOnlyList<VariableChange> Variables,
    IReadOnlyList<string> NeedsTechs, IReadOnlyList<string> NeedsPerks, PdxBlock? Possible, PdxBlock? Potential);
public sealed record PerkRequirement(string Text, Truth? Mark, IReadOnlyList<PerkRequirement> Children);
public static class AscensionPerks {
    public static IReadOnlyList<PerkRequirement> Requirements(AscensionPerk perk, TechDatabase db, EmpireFacts? facts);
    public static Truth? Offered(AscensionPerk perk, TechDatabase db, EmpireFacts? facts);
    public static IEnumerable<AscensionPerk> Search(TechDatabase db, string text); }
// TechDatabase: IReadOnlyList<AscensionPerk> Perks; AscensionPerk? Perk(string key);
//               IReadOnlyList<AscensionPerk> PerksGiving(string techKey); string PerkName(string key)
// TechTreeService: string? PerkIconUri(AscensionPerk perk); string? PerkArt(string name)
```

- [ ] **Step 1: Failing tests** on fixture perks:
  - a perk with `add_research_option` in `on_enabled` is listed with its technology; one without grants is not; one with `potential = { always = no }` is neither in `Perks` nor in `GrantSources`;
  - the same key in two mods is one perk with the later source; sorted by name;
  - `modifier` gives the bonuses, `@` values resolved; `change_variable`/`set_variable` inside `if`, `else` and `hidden_effect` are found; a `set_variable` that only starts the variable next to a `change_variable` of the same name and value counts as the change;
  - `NeedsTechs`/`NeedsPerks` come from `possible`, also through scripted triggers and `OR`, not from `NOT`;
  - `Requirements`: a `custom_tooltip` with `fail_text` shows that text with the mark of what is inside; `OR` gives "One of" with children; without facts the marks are null;
  - `Offered` ignores the perk's own `NOT = { has_ascension_perk = <itself> }` and the same line in a `NOR`;
  - `Search` matches the name, the key and the names of the technologies given.
- [ ] **Step 2: Run; they fail**
- [ ] **Step 3: Implement**
- [ ] **Step 4: Icons.** The icon is the perk's `icon`, else `gfx/interface/icons/ascension_perks/<key>.dds`, loaded with the other icons. The tile, frame and line art is loaded by path from the same sources; missing art is null.
- [ ] **Step 5: Tests pass; commit** `feat: ascension perks that give technologies`

### Task 4: Perks in the Tech Tree, Focus view

**Files:**
- Create: `Components/PerkHex.razor`, `Components/PerkTile.razor`, `Components/PerkFocusView.razor`, `Components/PerkPanel.razor`, `Core/Technology/PerkFocusLayout.cs`
- Modify: `Pages/TechPage.razor`, `Components/TechGraphView.razor`, `Components/TechSidebar.razor`, `wwwroot/css/site.css`
- Test: `PerkFocusLayoutTests.cs` (new)

**Interfaces:**
- Consumes: Task 3.
- Produces: `PerkFocusLayout.Build(AscensionPerk perk, TechDatabase db)` → positions of the "Needs" column, the 470×83 card and the "Gives" column, with the drawing's width and height; `EventCallback<string> OnSelectPerk` on the graph and the sidebar.

- [ ] **Step 1: Failing layout tests:** columns at x 0, 206 and 712; both columns centred on the card; no "Needs" moves the card to x 0; 30 technologies given are all placed without overlap; needed technologies that are not in the tree are left out.
- [ ] **Step 2: Run; they fail. Implement; they pass**
- [ ] **Step 3: Markup** as in `.superpowers/drafts/ascension-perks-mockup.html`: the tab with its count, the list, the card, the panel (effects, technologies gained, variables, requirements, "offered to you", "You have this perk"), the "Given by" node next to a focused technology and the card under "Obtained from". Selecting a technology leaves the perk; the search box searches perks on that tab; the filters for technologies are hidden there.
- [ ] **Step 4: Look at it** in the throwaway window check with the real mod list, wide and narrow.
- [ ] **Step 5: Commit** `feat: ascension perks in the Tech Tree as the game shows them`

### Task 5: Perks in the Whole tree

**Files:**
- Modify: `Core/Technology/TechOverviewLayout.cs`, `Components/OverviewLayer` files, `Components/TechOverviewView.razor`, `Pages/TechPage.razor`
- Test: `TechOverviewLayoutTests.cs`

**Interfaces:**
- Produces: `OverviewPerk(string PerkKey, string TechKey, double X, double Y)`; `TechOverview.Perks`.

- [ ] **Step 1: Failing tests:** one hexagon per perk and technology, in the gap left of the technology's box, on its row; several perks of one technology sit next to each other without covering a box; technologies without perks and the positions of all boxes stay as they are.
- [ ] **Step 2: Implement; tests pass**
- [ ] **Step 3: Markup:** the hexagon with the perk's icon, its name as tooltip, click selects the perk; a **Perks** switch next to "Fit", on by default.
- [ ] **Step 4: Commit** `feat: ascension perks on the whole tree`

### Task 6: Custom technologies: variables and requirements

**Files:**
- Create: `Core/Addons/VariableNames.cs`
- Modify: `Core/Addons/AddonSettings.cs`, `AddonSettingsStore.cs` (`Clean`), `TechAddonInfo.cs`, `TechAddonCatalog.cs`, `TechValidator.cs`, `TechnologiesView.cs`, `AddonBuilder.cs`, `Core/Session/SessionProtocol.cs`
- Test: `AddonBuilderTests.cs`, `AddonSettingsStoreTests.cs`, `TechAddonCatalogTests.cs`, `TechValidatorTests.cs`, `TechnologiesViewTests.cs`, `VariableNamesTests.cs` (new)

**Interfaces:**
- Produces:
```csharp
public sealed record TechVariable(string Name, double Value, bool Set = false);
// CustomTech gains: IReadOnlyList<string>? Perks, Traditions, Civics, Origins; IReadOnlyList<TechVariable>? Variables; string VariablesText = ""
public enum RequirementKind { Perk, Tradition, Civic, Origin }
public sealed record RequirementInfo(RequirementKind Kind, string Key, string Name, string SourceName, IconRef? Icon);
public sealed record VariableInfo(string Name, string SourceName, string File);
// TechAddonCatalog: IReadOnlyList<RequirementInfo> Requirements(RequirementKind); FindRequirement(kind, key); RequirementIconUriAsync(info);
//                   IReadOnlyList<VariableInfo> Variables; FindVariable(name)
// AddonBuilder: TechOnActionsPath = "common/on_actions/zzzzz_faz_addons_tech.txt"; TechEventsPath = "events/faz_addons_tech.txt";
//               TechText(...) returns (Technology, Localisation, Variables)
```

- [ ] **Step 1: Failing builder tests**
  - a technology without new settings: the same text as today (existing tests unchanged), and no `TechEventsPath`/`TechOnActionsPath`;
  - perks `ap_a`, `ap_b`, tradition `tr_x`, civics `civic_a`, `civic_b`, origin `origin_a` and one ethic give, in this order inside `potential`: the ethics' `OR`, two `has_ascension_perk` lines, `has_tradition`, `OR` of `has_valid_civic`, `OR` of `has_origin`;
  - `can_ehof_supermassive` Add 1 gives exactly
```
namespace = faz_addons_tech

country_event = {
	id = faz_addons_tech.1
	hide_window = yes
	is_triggered_only = yes

	immediate = {
		if = {
			limit = { last_increased_tech = tech_faz_seeding }
			if = {
				limit = { NOT = { is_variable_set = can_ehof_supermassive } }
				set_variable = { which = can_ehof_supermassive value = 0 }
			}
			change_variable = { which = can_ehof_supermassive value = 1 }
		}
	}
}
```
    after a comment line saying where it comes from, and `on_tech_increased = { events = { faz_addons_tech.1 } }` in the on_actions file; Set to 5 gives only `set_variable`; two technologies give two `if` blocks in settings order;
  - `VariablesText` gives `prereqfor_desc = { custom = { title = "<key>_variables" } }` and that localisation line; without variables it is not written.
- [ ] **Step 2: Failing settings, validator and catalog tests**
  - equality and `Clean` cover every new field; old `addons.json` without them loads;
  - unknown perk, tradition, civic or origin is an error on its field and the technology is left out; a variable name must match `^[A-Za-z_][A-Za-z0-9_]*$` and its value be finite (errors), a name not in the catalog is a warning, the same variable twice is a warning; "no effects" is no longer said when variables change;
  - the catalog splits `common/governments/civics` by `is_origin = yes`; traditions include adopt and finish entries; names, sources and icons are filled; later definitions win;
  - `VariableNames.Find` returns the names in `set_variable`, `change_variable` and `check_variable` blocks and `is_variable_set` of `events/` and `common/`, once each with the first source, without names holding `.`, `@`, `:` or `$`.
- [ ] **Step 3: Run; they fail. Implement; they pass**
- [ ] **Step 4: Protocol 10** in `SessionProtocol.Version` with a line on why; adjust the tests that name 9.
- [ ] **Step 5: Commit** `feat: custom technologies change variables and require perks, traditions, civics and origins; protocol 10`

### Task 7: The editor

**Files:**
- Create: `Components/RequirementPicker.razor`
- Modify: `Components/TechnologiesEditor.razor`, `wwwroot/css/addons.css` (or where the editor's styles are)
- Test: `TechnologiesViewTests.cs` (search and edit helpers)

- [ ] **Step 1: Failing helper tests:** add/remove for each requirement kind and for variables (none left gives null), search by name, key and source with what is chosen left out, and requirement texts ("needs all of", "needs one of") in the preview.
- [ ] **Step 2: Implement; tests pass**
- [ ] **Step 3: Markup** as in the mock-up: four requirement rows with pickers, "Changes variables (each time it's researched)" with variable, Add/Set to, number, "Text players see", the two limits from the spec as small text, and a "Variables" tab in the preview.
- [ ] **Step 4: Look at it** in the throwaway window check, edited and read-only.
- [ ] **Step 5: Commit** `feat: edit variables and requirements of custom technologies`

### Task 8: Check with the real thing

- [ ] Run the question-mark count again on the user's mod list and newest save. Expected: about 26 technologies with "?" (284 before). Compare a sample of the new marks with the save by hand.
- [ ] Time reading the save before and after (three runs each). Expected: no noticeable difference.
- [ ] Build Faz Addons for a test technology on `can_ehof_supermassive` into the scratchpad, parse the files back, and check them against the mod's own way of changing it.
- [ ] `README.md`: one line per feature, committed without the license section.
- [ ] `bash <scratchpad>/t.sh all`; final review of the branch; fixes.
