# Vassal Terms Bonuses and Levels: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** custom subject types gain bonuses (modifiers for the subject and the overlord) and optional levels: a real specialist type with 1–3 levels, each level with its own bonuses and Contribution ranges. Base-game specialists get per-level Contribution editing.

**Architecture:** this extends the existing Vassal Terms addon:
- settings records;
- `VassalCatalog` (specialists, per-level ranges);
- `VassalValidator`;
- `AddonBuilder` (a hidden term, term values, specialist types, perks, message types, tier range lines, localisation);
- protocol 8;
- `VassalTermsEditor` (Bonuses, Levels, a per-level Contribution grid, and a shared modifier picker extracted from `TechnologiesEditor`).

**Spec:** `docs/superpowers/specs/2026-12-03-addons-vassal-bonuses-levels-design.md`. It is the source of truth; read it fully, together with the Vassal Terms spec it builds on: `docs/superpowers/specs/2026-11-29-addons-vassal-terms-design.md`.

**Mockup:** `.superpowers/brainstorm/676-1796349657/content/vassal-bonuses-levels-v2.html`

**Game (read-only, for formats):**
- `C:/Program Files (x86)/Steam/steamapps/common/Stellaris`, notably:
  - `common/specialist_subject_types`, `common/specialist_subject_perks`;
  - `common/agreement_terms`, `common/agreement_term_values`, `common/agreement_presets`;
  - `common/message_types/00_message_types.txt`;
  - `localisation/english/overlord_subjects_l_english.yml`.

**Repo conventions (must follow):**
- **Build and test:** `-c Release --artifacts-path C:/Users/SCPFAZ~1/AppData/Local/Temp/claude/33a3597c2a0b3f4e/153d2094-5622-4356-8c72-a06263024945/scratchpad/art` on `FazStellarisModmanager.sln`. Scratch console projects use the same artifacts path; never build into the repo's bin/obj.
- **Processes:** never kill or launch the app (FazStellarisModmanager.exe).
- **No backslash escape sequences** in regular C# string literals: use `(char)10`, `(char)34`, `(char)92` or raw strings.
- **Razor:** no `<text>` element with attributes inside `@if`/`@foreach`.
- **Never write** to the real Documents\Paradox Interactive\Stellaris or Steam folders.
- **TDD** for Core; the UI is checked by building.
- **Flaky test:** if only the `HelperProcessWorkshopService` timing test fails, rerun once.
- **Commits** end with a blank line and `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. The repo's git email is already the GitHub noreply address; don't change git config.
- **Never commit `native-loader/`.** Use explicit paths with `git add`, never `git add -A` / `git add .` at the repo root.
- **Existing code to extend:**
  - `Core/Addons/{AddonSettings,AddonSettingsStore,VassalCatalog,VassalInfo,VassalValidator,VassalTermsView,AddonBuilder,ScriptTextEditor,TechAddonCatalog,TechValidator,AddonService}.cs`;
  - `Core/Session/SessionProtocol.cs`;
  - `FazStellarisModmanager/Components/{VassalTermsEditor,TechnologiesEditor}.razor`;
  - `wwwroot/css/site.css`;
  - tests in `FazStellarisModmanager.Tests` (VassalCatalogTests, VassalValidatorTests, AddonBuilderVassalTests, VassalTermsViewTests, AddonSettingsStoreTests, FramingTests, `TestUtil/VassalFixture.cs`, `TestUtil/MarketFixture.cs`).

### Task 1: Model, catalog, validator (Core, TDD)
- [ ] **Records:** `Bonus`, `SubjectLevels`, `SubjectLevel` and `LevelRanges`, plus the new fields on `SubjectType` and `TypeEdit`, exactly as in the spec. Value equality and hashing; `AddonSettingsStore` drops nulls.
- [ ] **`VassalCatalog`:**
  - `Specialists`: key, icon, icon_large, preferred_ethic, level count, XP per level via `@variables`, `any` excluded;
  - `VassalPresetInfo.Specialist`;
  - `GroupInfo.RangeFor(preset, level)` with the spec's tier rules; the existing `RangeFor(preset)` = level 1;
  - the existing perk keys and term value keys available for clash checks.
- [ ] **`VassalValidator`:** every new error and warning in the spec. It takes `TechAddonCatalog` for ethics and modifiers; reuse the wording and logic of `TechValidator`'s modifier checks rather than copying them.
- [ ] **Effective-range helper:** a Core helper for a group's range at level N (nearest explicit entry at or below N), used by the validator, builder and UI.
- [ ] Full suite, then commit: `feat: subject type bonuses and levels in settings, specialist catalog and per-level ranges, validation`

### Task 2: Builder and protocol (Core, TDD)
- [ ] Output exactly as in the spec's Building section:
  - the terms file;
  - the conditions and specialist term values;
  - the specialists, perks and message types files;
  - the preset's discrete terms (specialist and conditions);
  - per-level range lines in edited built-in groups and new groups;
  - TypeEdit levels for base-game specialists;
  - localisation.
- [ ] Full-text tests for the mockup's Mining Concession:
  - bonuses: subject +10% Monthly Minerals (`country_minerals_produces_mult`) and −25% `diplo_weight_mult`; overlord +3% minerals each subject, and −10% `starbase_upgrade_cost_mult` once;
  - 3 levels, Prospectorium icon, liked Materialist, disliked Spiritualist, Years 10 / 30;
  - per-level ranges: Basic 0.15–0.6 → 0.3–0.75 → 0.45–0.75; Strategic 0.15–0.75 → 0.3–0.75 → same; Rare (custom group) 0–0.5 → 0–0.6 → 0.25–0.75.
- [ ] Also test: a type with bonuses only; a type with levels only; a base Bulwark TypeEdit with levels; items with errors left out; determinism; the same bytes with or without names and modifiers.log.
- [ ] **Protocol 8,** with a framing round trip of the new records.
- [ ] **Preview:** extend `AddonBuilder.VassalText` (or add an overload) so the UI can preview a type's generated conditions, specialist and perk blocks.
- [ ] Full suite, then commit: `feat: Faz Addons builds subject type bonuses, specialist levels and per-level contribution; protocol 8`

### Task 3: UI
- [ ] **Shared modifier picker:** extract the Technologies editor's modifier search into a component (e.g. `Components/ModifierPicker.razor`) and use it in both editors. The Technologies editor must look and behave the same afterwards.
- [ ] **Custom type editor:**
  - the Bonuses section;
  - the Levels section (switch, icon, liked/disliked ethics with icons, level count, level cards with years and bonus lists);
  - the per-level Contribution grid ("= previous" cells, reset to previous, the starting marker on level I).
  - All as in the spec and mockup.
- [ ] **Type list subtitles;** confirmation when turning Levels off with data.
- [ ] **Base-game specialists:** a per-level Contribution grid that writes `TypeEdit.Levels` for every level when any level is edited.
- [ ] **Logic in `VassalTermsView`** with unit tests: levels on/off, making a cell explicit and resetting it, the texts.
- [ ] **CSS:** copy the mockup's new classes under the existing addons page scope in `site.css`.
- [ ] Build the solution, run all tests, then commit: `feat: Vassal Terms editor: bonuses, levels and per-level contribution`

### Task 4: Real-data check (controller)
- [ ] Catalog: the specialists and per-level ranges of Bulwark, Scholarium and Prospectorium from the user's 4.6.1 install.
- [ ] Build the Mining Concession in a scratch harness and inspect every generated file.
- [ ] List the in-game checks (the spec's Risks) for the user's test.

## Addition (2026-12-04): blocked term values, full diplomatic weight, perk names
**Spec:** the section "Addition (2026-12-04)" at the end of the spec. **Mockup:** `.superpowers/brainstorm/941-1796403843/content/blocked-terms.html`. The repo conventions above apply.

### Task 5: Core (model, catalog, validator, builder, preview; TDD)
- [ ] **Model:** `SubjectType.Blocked` and `FullDiplomaticWeight`, `SubjectLevel.SubjectPerk` and `OverlordPerk`, at the end of the records, exactly as in the spec. Equality, hashing, `AddonSettingsStore`.
- [ ] **Shared predicate** for a blockable value (the values `VassalTermsView.TermChoices` offers), in Core outside `VassalTermsView`; `TermChoices` uses it too. The constant `naval_cap_unmodified`. The generated perk name, public so the editor can show it as a placeholder.
- [ ] **Catalog:** `AgreementTermValueInfo.NotAllowedFor` with the spec's shapes. Test with the game's `joins_subject_wars_none` shape (custom_tooltip + NOT), a plain NOT, `naval_cap_unmodified`'s NOR, and ignored shapes.
- [ ] **Validator:** the two errors and two warnings, worded as in the spec.
- [ ] **Builder:**
  - generalise the term values file pass (`GroupFiles`) so each winning file is written once with its group edits, its blocked-value lines and its `naval_cap_unmodified` lines;
  - the lines, their place (end of the last `possible`, a new block when missing) and order exactly as in the spec;
  - loc `faz_not_allowed_<slug>` and perk names;
  - the preview part in `VassalTypeText`.
- [ ] **Tests:** the spec's Testing list for the model, catalog, validator and builder, plus the framing round trip with the new fields (protocol stays 8).
- [ ] Full suite, then commit: `feat: blocked term values, full diplomatic weight and perk names for custom subject types`

### Task 6: UI
- [ ] **Default terms:** value chips, toggling, disabled "(blocked)" options, the "N blocked" heading tag, as in the spec and mockup.
- [ ] **Bonuses:** the "Keep full diplomatic weight" switch and note under "Subject gets".
- [ ] **Level cards:** "Perk name" inputs with the generated name as placeholder, shown when that side has bonuses.
- [ ] **New type from a built-in type:** prefill `Blocked` and `FullDiplomaticWeight` from the catalog (in `VassalTermsView.NewType`).
- [ ] **Preview:** the new part under "Lines added to the game's term values".
- [ ] **Logic in `VassalTermsView`** with unit tests: toggle (refusing the starting value and the last allowed value), blocked count, prefill, switch, perk name.
- [ ] **CSS:** the mockup's chip classes under the addons page scope in `site.css`.
- [ ] Build the solution, run all tests, then commit: `feat: Vassal Terms editor: blocked term values, full diplomatic weight switch, perk names`

### Task 7: Real-data check (controller)
- [ ] `NotAllowedFor` for Scholarium's values and `naval_cap_unmodified` from the user's 4.6.1 install.
- [ ] Build a custom type copied from Scholarium with the switch and named perks in the scratch harness; inspect the edited `00_agreement_term_values.txt` (only the added lines differ) and the loc.
- [ ] Add the spec's in-game checks 5–8 to the user's test list.
