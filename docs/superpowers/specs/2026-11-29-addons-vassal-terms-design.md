# Vassal Terms Addon: Design (Sub-project 26)

Approved mockup: `.superpowers/brainstorm/563-1795982373/content/addons-vassal-terms-v2.html`. It has two tabs, **Subject types** and **Resource groups**. A first, more limited mockup (`addons-vassal-terms.html`) was rejected as too restrictive. The host must be able to **create new subject types** and **change resource groups**.

## Goal
A third addon, **Vassal Terms**, edits Overlord's subject agreements:
- **Subject types:** create new ones (agreement presets) with their own name, texts, icon, default terms, contribution ranges, requirements and AI behaviour. Built-in types get edited contribution ranges and defaults.
- **Resource groups:** create new ones (Contribution term values) and change built-in ones: which resources a group covers, its value weight, and which subject types see it.

Like the other addons, it is built into Faz Addons from the host's settings, so it is identical for every player in a session.

## Facts (verified on the user's install, Stellaris 4.5.2, Overlord)
- **Agreement terms** are in `common/agreement_terms`. **Contribution** is the term `resource_subsidies` (`term_type = resource`). The others are discrete:
  - `specialist_type`, `subject_integration`, `subject_diplomacy`, `subject_expand`;
  - `joins_overlord_wars`, `joins_subject_wars`;
  - `subject_holdings_limit` (`discrete_number`);
  - `subject_sensors`, `subject_dna`;
  - `subject_ideology` (Force of Will DLC);
  - hidden ones (`protectorate`, `subject_loyalty`, `has_access`, `naval_capacity`, …).
- **Term values** are in `common/agreement_term_values/00_agreement_term_values.txt`.
  - Each has `term = <term>`, and optionally `potential`.
  - Locked to their own preset by `potential`: the specialists (`specialist_bulwark/scholarium/prospectorium`), `subject_is_protectorate`, and `resource_subsidies_unity` (`preset_nomadic_purger`).
  - Every other value has no preset condition and may be used by any preset.
- **A Contribution value (resource group)** looks like this:
  ```
  resource_subsidies_basic = {
  	term = resource_subsidies
  	resources = { energy minerals food }
  	subsidy_multiplier = @subsidy_multiplier_basic          # 0.5 / 0.5 / 1 / 1.5 in the base game
  	subsidy_monthly_multiplier = @subsidy_monthly_multiplier_basic   # 5
  	potential = { … }                                        # optional: which agreements show it
  	resource_min = { base = @subsidy_minimum  modifier = { set = X <conditions> } … }   # @subsidy_minimum = -0.75
  	resource_max = { base = @subsidy_maximum  modifier = { set = X <conditions> } … }   # @subsidy_maximum = 0.75
  }
  ```
  - **Sign:** positive means the subject pays that share of its monthly production to the overlord; negative means the overlord pays the subject.
  - **Trade deals:** a contribution blocks trade deals for those resources between the two empires.
  - **Limits:** the game is limited to ±0.75 in steps of 0.05 (`AGREEMENT_RESOURCE_SUBSIDIES_*` defines and the negotiation GUI slider).
  - **Evaluation:** modifiers apply in order and the last matching `set` wins, so a modifier appended at the end overrides earlier ones for its preset.
  - **Scripted variables** (`@…`) are local to the file.
- **Presets** are in `common/agreement_presets/*.txt`. Fields:
  - `icon = "GFX_…"` (sprite);
  - `term_data = { discrete_terms = { { key = <term> value = <value> } … } resource_terms = { { key = <group value> value = <number> } … } }`;
  - `overlord_weight` / `subject_weight` (`base` plus modifiers);
  - `potential = { … }` (who can offer it; uses `from` = the other party and file-local `@` variables);
  - `hidden = yes`, `should_ai_use_for_proposals = no`;
  - `parent = <preset>` for hidden AI variants.
- **Localisation per preset:** `<preset>`, `<preset>_desc` and `<preset>_flavor_desc`. Group names use the value key (e.g. `resource_subsidies_basic: "Basic"`).
- **The negotiation screen:**
  - The preset dropdown (`preset_dropdown_entry`) is built dynamically from the presets whose `potential` passes, so new presets appear.
  - The Contribution entry's grid (`term_value_grid`, 2 per row) grows vertically, so new groups appear. The game already uses a fifth group, Unity, limited by `potential`.
- **Subject icons:** sprites `GFX_diplomacy_status_is_*` (vassal, tributary, subsidiary, protectorate, satrapy, dominion, …) and `GFX_diplomacy_specialist_subject_{bulwark,scholarium,prospectorium}`. They resolve through `SpriteIndex` to `gfx/interface/icons/diplomacy/*.dds`.
- **Base game ranges**, read from the definitions:
  - Vassal: ±45% in every group.
  - Tributary and Subsidiary: Basic +30% to +75%, the others 0% to +75%.
  - Protectorate: Basic −75% to +45%, the others −75% to 0%.
  - Bulwark: Basic −75% to −30% (tier-dependent), Advanced −75% to 0%, Research and Strategic ±45%.
  - Relic Satrapy: Research 0% to 0%.
  - Dominion, Satellite, Thrall, Satrapy: ±75%.

## Data model (additions to `Core/Addons/AddonSettings.cs`)
```csharp
public sealed record AddonSettings(bool Enabled = false, MarketplaceSettings? Marketplace = null,
    TechnologiesSettings? Technologies = null, VassalTermsSettings? VassalTerms = null);

public sealed record VassalTermsSettings(
    bool Enabled = true,
    IReadOnlyList<SubjectType>? Types = null,             // custom subject types
    IReadOnlyList<TypeEdit>? BaseTypeEdits = null,        // built-in types: contribution ranges/defaults only
    IReadOnlyList<ResourceGroup>? Groups = null,          // custom resource groups
    IReadOnlyList<GroupEdit>? BaseGroupEdits = null);     // built-in groups: resources and weight

public sealed record GroupRange(string Group, double Min, double Max, double Default = 0); // fractions, multiples of 0.05, -0.75..0.75

public sealed record SubjectType(
    string Key, string Name, string Description, string Flavor, string Icon,
    string CopiedFrom,                                      // the preset it was copied from (informational and the default for RequirementsFrom)
    IReadOnlyDictionary<string, string>? Terms = null,      // discrete term -> term value
    IReadOnlyList<GroupRange>? Contribution = null,         // one entry per group it may use; groups without an entry are not allowed
    string RequirementsFrom = "",                           // preset whose potential is copied; "" = anyone
    bool PlayersCanPick = true,                             // false -> hidden = yes
    bool AiProposes = true,                                 // false -> should_ai_use_for_proposals = no
    int OverlordWeight = 50, int SubjectWeight = 50);

public sealed record TypeEdit(string Type, IReadOnlyList<GroupRange> Contribution);   // built-in preset key

public sealed record ResourceGroup(
    string Key, string Name, IReadOnlyList<string> Resources,
    double Weight = 1, double BaseMin = 0, double BaseMax = 0,  // range for types without their own entry
    IReadOnlyList<string>? ShownFor = null);                  // preset keys; null/empty = all

public sealed record GroupEdit(string Group, IReadOnlyList<string>? Resources = null, double? Weight = null);
```
- **Equality:** lists and dictionaries compare by value, as with the existing addons.
- **Keys:** custom keys are generated from the name and can be edited: `preset_faz_<slug>` for types, `resource_subsidies_faz_<slug>` for groups.
- **Store hardening:** nulls are dropped on load, as with Technologies.

## Reading the game (`VassalCatalog`)
`VassalCatalog.Build(sources, loc?, warnings?, ct)` uses the same sources as the other catalogs, never Faz Addons, with the winning file per path.
- **`Terms`:** term key, its `term_type`, `hidden`, and the term's values: key, localised name, and `Locked`, which is true when its `potential` mentions `agreement_preset`.
- **`Presets`:** key, name, desc, icon sprite, `Hidden`, `Parent`, discrete terms, resource terms, weight bases, `PotentialText` (the raw `potential` block with the source file's `@variables` replaced by their numbers), `FileName` and source.
  - **Shown in the UI:** presets that are not hidden and have no parent, plus custom types.
- **`Groups`:** every `resource_subsidies` value, with:
  - key, name, resources;
  - `Weight` (subsidy_multiplier) and `MonthlyMultiplier`, both resolved;
  - `PotentialText` and whether it is preset-locked;
  - base min and max;
  - **effective ranges:** for each preset, apply the min/max modifiers in order. A modifier counts for preset P when its conditions are only `agreement_preset = P`, or an `OR` of `agreement_preset = …` that includes P. A modifier that mentions P alongside other conditions marks the range `Tiered`. Values are resolved through the file's variables.
  - `FileName`.
- **`Sprites`:** subject icon sprites, the names matching `GFX_diplomacy_status_is_*` or `GFX_diplomacy_specialist_subject_*`, each mapped to its texture. Icons load lazily, as in `TechAddonCatalog`.
- **`Resources`:** the keys of all strategic resources, read from `MarketCatalog`'s parsing or by sharing its winning files. Used for the resource picker and validation.
- **In `AddonService`:** built with the other catalogs and exposed as `VassalCatalog`.

## Validation (`VassalValidator`)
Errors depend only on mod files and settings, so they are deterministic. **A custom type or group with an error is left out**, and so is any edit that references something left out.

**Errors:**
- **Keys:** a custom key that is empty, isn't `[a-z0-9_]+`, lacks its prefix, clashes with an existing preset or term value, or is duplicated.
- **Names and icons:** an empty name, or an icon sprite not in `Sprites`.
- **Terms on a custom type:**
  - a term or value that's unknown;
  - a value that belongs to another term;
  - a `Locked` value (specialists, protectorate);
  - hidden terms the user can't set. Generated types always get `specialist_type = specialist_none`, `subject_loyalty = subject_loyalty_effects` and `protectorate = subject_is_not_protectorate`.
- **Contribution ranges:**
  - a group that's unknown or left out;
  - a minimum above the maximum;
  - a value outside ±0.75 or not a multiple of 0.05;
  - a default outside the range.
- **References:** `RequirementsFrom` naming an unknown preset; `ShownFor` naming an unknown type; a `TypeEdit` for an unknown preset; a `GroupEdit` for an unknown group.
- **Resources:** an unknown resource, or a resource in two groups after all edits (built-in and custom).

**Warnings:**
- a group with no resources;
- a type with every group "not allowed";
- a `TypeEdit` for a preset whose range is `Tiered` in the game ("your range applies at every specialist tier");
- a value weight of 0 or less.

## Building (`AddonBuilder`)
`Build` takes the vassal catalog too. Bundle the catalogs into a record `AddonCatalogs(MarketCatalog Market, TechAddonCatalog Techs, VassalCatalog Vassal)` and update the callers.
- **Edited built-in groups:** for each winning `common/agreement_term_values` file holding a built-in group that needs edits, output the file under its own name with in-place edits; every other byte stays the same:
  - **resources:** replace the contents of `resources = { … }` (space-separated, keeping its line layout);
  - **weight:** set `subsidy_multiplier = <weight>`;
  - **ranges:** for every buildable custom type, and every `TypeEdit`, append to that group's `resource_min` and `resource_max` blocks, just before their closing brace, the line `modifier = { set = <min|max> agreement_preset = <preset> }`. Use the file's indentation and line ending. Each line ends with the comment ` # Faz Addons`.
    - A custom type without an entry for a group gets `set = 0` for both, so it isn't allowed.
    - Types are written in settings order, built-in edits first, then custom types.
- **New groups:** `common/agreement_term_values/zzzzz_faz_addons_vassal.txt` holds one block per buildable custom group:
  - `term = resource_subsidies`, `resources = { … }`;
  - `subsidy_multiplier = <weight>`, `subsidy_monthly_multiplier = 5`;
  - `potential = { OR = { agreement_preset = … } }` when ShownFor is set;
  - `resource_min` and `resource_max` with `base = <BaseMin|BaseMax>`, plus one `modifier = { set = … agreement_preset = <type> }` per type with an entry: custom types, and built-in types through `TypeEdit`;
  - numbers only, no `@` variables.
- **New subject types:** `common/agreement_presets/zzzzz_faz_addons_presets.txt` holds one block per buildable custom type:
  - `icon = "<sprite>"`;
  - `term_data`: the discrete terms in the order of the game's terms file, plus the three forced hidden ones, and `resource_terms` for every entry with a non-zero default;
  - `overlord_weight = { base = N }` and `subject_weight = { base = N }`;
  - `hidden = yes` when `!PlayersCanPick`, `should_ai_use_for_proposals = no` when `!AiProposes`;
  - `potential = { <copied PotentialText> }` when `RequirementsFrom` is set.
- **Edited built-in defaults:** for built-in types whose `TypeEdit` changes defaults, output the winning `common/agreement_presets` file holding that preset, with that preset's `resource_terms` block replaced (inserted if missing). An all-zero default removes the block.
- **Localisation:** `localisation/english/faz_addons_vassal_l_english.yml`, with a BOM and `l_english:`:
  - ` <preset>:0 "Name"`, ` <preset>_desc:0 "Description"`, ` <preset>_flavor_desc:0 "Flavor"`;
  - ` <group>:0 "Name"`;
  - text cleaned as for techs.
- **Number format:** numbers use invariant culture with up to 4 decimals and never "-0", and the output is deterministic.
- **Changes:** `AddonSettings.MayChangeGame` and `ActiveAddons` include Vassal Terms when it is on with any custom type, custom group, `TypeEdit` or `GroupEdit`.
- **Apply:** Apply builds the vassal catalog from files alone, and its warning lists left-out items: "Not added (fix on the Addons tab): …".

## Sessions
`AddonSettings` gains `VassalTerms`, and the protocol goes from 6 to 7.

## UI (Addons tab, following mockup v2)
- **Left list:** Vassal Terms gets its own switch and "N types · M groups".
- **Two tabs:**
  - **Subject types:**
    - **List:** the built-in visible types (icon, "base game", plus "specialist" or "megacorps" notes where they apply, and a "changed" tag), the custom types ("custom · from X", a "new" tag), and "＋ New subject type", which copies the selected or a chosen type.
    - **Editor for a custom type:**
      - **Identity:** name, key, description, flavour text, and an icon picker over `Sprites`;
      - **Default terms:** dropdowns for the visible discrete terms, with localised value names and locked values hidden; the specialist role is shown as locked;
      - **Contribution rows:** one per group, including custom ones, with a dual slider in 5% steps, a default marker, numbers, and an "allowed" switch;
      - **Requirements:** a "Same as <preset>" dropdown or "Anyone";
      - **Players can pick it** and **AI proposes it** switches, plus the two AI weights;
      - Duplicate and Delete (with confirmation).
    - **Editor for a built-in type:** the contribution rows only, showing the game's range, a "tier" note, and a reset per row.
  - **Resource groups:**
    - **Cards:** built-in groups (with "changed" tags) and custom groups, plus "＋ New resource group".
    - **Editor:** name (custom only), resource chips with an "＋ Add resource" search over all strategic resources, value weight, the range for unset types (custom only), "Shown for" chips (custom only), the validation line, and a generated preview of the group block.
- **Issue lists** for the selected type or group.
- **Read-only** for session clients.

## Testing
- **`VassalCatalog`:**
  - presets, terms, values, locks and groups come from synthetic files;
  - effective ranges cover `OR` lists, plain conditions and `Tiered`;
  - `@variables` are resolved in groups and in copied `PotentialText`;
  - the winning file per path is used.
- **`VassalValidator`:** every error and warning.
- **`AddonBuilder`:**
  - full-text output for a custom type, the mockup's Mining Concession (copied from Tributary), and a custom group, the mockup's Rare;
  - in-place edits of the built-in groups file: resources replaced, multiplier set, appended modifiers, all other bytes identical;
  - edited defaults of a built-in preset;
  - localisation;
  - items with errors left out;
  - determinism.
- **Session:** protocol 7, and a round trip in `Welcome`.
- **Real data:**
  - build the catalog for the user's list and report the presets, groups and terms;
  - build the mockup's example;
  - check the effective ranges against the table in this spec.
