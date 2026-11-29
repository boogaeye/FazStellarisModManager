# Vassal Terms Addon Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** a Vassal Terms addon on the Addons tab. Custom subject types (agreement presets) and custom resource groups (Contribution values), plus edits to built-in types (contribution ranges and defaults) and built-in groups (resources and weight), built into Faz Addons.

**Architecture:** this follows the Marketplace and Technologies addons:
- the settings model gains `VassalTerms`;
- `VassalCatalog` reads the game's agreement files;
- `VassalValidator` produces errors (deterministic, so items are left out) and warnings;
- `AddonBuilder` writes new files plus in-place edits of the winning built-in files;
- the protocol goes to 7;
- the AddonsPage gains a Vassal Terms section with two tabs.

**Spec:** `docs/superpowers/specs/2026-11-29-addons-vassal-terms-design.md`. It is the source of truth; read it fully. **Mockup:** `.superpowers/brainstorm/563-1795982373/content/addons-vassal-terms-v2.html`. **Previous addon specs:** `docs/superpowers/specs/2026-10-17-addons-marketplace-design.md` and `docs/superpowers/specs/2026-10-18-addons-technologies-design.md`.

**Game location changed:** Stellaris is now at `C:/Program Files (x86)/Steam/steamapps/common/Stellaris`, and the Workshop at `C:/Program Files (x86)/Steam/steamapps/workshop/content/281990`. Real files there are for reading formats only.

**Repo conventions (must follow):**
- **Build and test:** `-c Release --artifacts-path C:/Users/SCPFAZ~1/AppData/Local/Temp/claude/33a3597c2a0b3f4e/153d2094-5622-4356-8c72-a06263024945/scratchpad/art`, on the whole `FazStellarisModmanager.sln`. Scratch console projects use the same artifacts path; never build into the repo's bin/obj.
- **Processes:** never kill or launch the app.
- **No backslash escape sequences** in regular C# string literals: use `(char)10`, `(char)34`, `(char)92` or raw strings.
- **Razor:** no `<text>` element with attributes inside `@if`/`@foreach`.
- **Never write** to the real Documents\Paradox Interactive\Stellaris or Steam folders.
- **TDD** for Core; the UI is checked by building.
- **Flaky test:** if only the `HelperProcessWorkshopService` timing test fails, rerun once.
- **Commits** end with a blank line and `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **Never commit or push the `native-loader/` folder.** It must stay uncommitted. Use explicit paths with `git add`, never `git add -A` at the repo root.
- **Reusable code:**
  - `Core/Addons/*`: AddonSettings, AddonSettingsStore, MarketCatalog, TechAddonCatalog, TechValidator, AddonBuilder, ScriptTextEditor, AddonService, AddonMod, TechnologiesView, MarketplaceView;
  - `Core/Technology/{ContentSource,TechSources,Localisation,SpriteIndex,IconCache}.cs`;
  - `Core/Descriptors/ParadoxScriptParser.cs`;
  - `Tests/TestUtil/{MarketFixture,FakeInstall}.cs`.

### Task 1: Model, VassalCatalog, VassalValidator (Core, TDD)
- [ ] Add the settings records exactly as in the spec, with value equality and store hardening. `AddonService` builds `VassalCatalog` alongside the others.
- [ ] `VassalCatalog` as in the spec, including the effective range evaluation (OR lists, `Tiered`), `@variable` resolution, `PotentialText` with variables inlined, and lazy sprite icons.
- [ ] `VassalValidator` with one test per error and warning, plus `Buildable` helpers (types, groups, edits).
- [ ] Full suite, then commit: `feat: vassal terms settings, a catalog of the game's subject agreements and validation`

### Task 2: Builder, Apply, protocol (Core, TDD)
- [ ] **`AddonCatalogs` record:** `AddonBuilder.Build(AddonCatalogs catalogs, AddonSettings settings, string? gameVersion)`. Update Apply, AddonService.Preview and the tests.
- [ ] **Output** exactly as in the spec's Building section: in-place edits of the winning term values and presets files, the two new files, and localisation. Full-text tests.
- [ ] **Apply:** build `VassalCatalog` from files alone, and fold the "Not added" warning into it.
- [ ] **`MayChangeGame` and `ActiveAddons`** include Vassal Terms.
- [ ] **Protocol 7;** a framing round trip.
- [ ] **UI helper:** a public `AddonBuilder.VassalText(...)` returning one custom type's or group's block, for the preview.
- [ ] Full suite, then commit: `feat: Faz Addons builds custom subject types and resource groups; protocol 7`

### Task 3: UI
- [ ] **AddonsPage:** the Vassal Terms entry in the left list and the section with the two tabs, exactly as in the spec's UI part and the mockup.
  - Put non-trivial logic in static Core helpers (e.g. `VassalTermsView`) with unit tests: slugs and keys, copying a type, range edits in 5% steps, resource moves, the "in another group" check for the picker, display texts.
  - **Mods page:** the Faz Addons row label covers "Vassal Terms".
- [ ] **CSS:** copy the mockup's classes under `.addons-page`.
- [ ] Build the solution, run all tests, then commit: `feat: Vassal Terms editor on the Addons tab (subject types and resource groups)`

### Task 4: Real-data check (controller)
- Catalog counts for the user's list.
- Check the effective ranges against the spec's table.
- Build the mockup's example in the scratchpad and inspect the files.
