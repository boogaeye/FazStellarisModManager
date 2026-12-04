# Vassal Terms: Bonuses and Levels — Design (Sub-project 27)

**Mockup (accepted):** `.superpowers/brainstorm/676-1796349657/content/vassal-bonuses-levels-v2.html`. Version 1 (`vassal-bonuses-levels.html`) lacked per-level Contribution ranges; the user pointed out that specialists have them.

**Builds on:**
- `docs/superpowers/specs/2026-11-29-addons-vassal-terms-design.md` (the Vassal Terms addon): read it first.
- `docs/superpowers/specs/2026-10-18-addons-technologies-design.md` (the modifier picker and the modifier list).

## Intent
The host makes their own subject types in the Vassal Terms addon. Today a custom type only has terms and Contribution ranges. The user wants custom types to have an identity of their own, like the game's types:
- **Bonuses** (modifiers) for the subject and for the overlord.
- **Levels**, like the game's specialist subjects (Bulwark, Scholarium, Prospectorium), each with its own bonuses and its own Contribution ranges.

**User's words:** "Own Subject Types mostly." Base-game types are not the target. The one base-game addition is that their specialists show, and can be edited by, per-level Contribution ranges, because the same editor component does it.

**Non-goals:**
- one-off level effects (granting techs, starbase arrays, events);
- bonuses for base-game types;
- more than 3 levels;
- custom specialist icons beyond the game's three.

**Anti-goal:** a build that differs between host and clients. Errors must depend only on mod files and settings, and warnings never change the output.

## Facts (verified on the user's install, Stellaris 4.6.1)
- **Hidden agreement terms give preset-specific modifiers.**
  - `common/agreement_terms`: `term_type = discrete` with `hidden = yes` keeps a term off the negotiation screen.
  - Values in `common/agreement_term_values` can hold `owner_modifier` (the overlord; it adds up once per subject), `unique_owner_modifier` (the overlord, once), `target_modifier` (the subject) and `unique_target_modifier`. They also take `possible = { agreement_preset = P }`, plus `extra_term_text_subject` / `extra_term_text_overlord` loc keys whose text `"$MODIFIER$"` lists the modifiers in the agreement's Extra terms panel.
  - Examples: `modifiers_doctrinal_proxy` (term `doctrinal_proxy_conditions`), `modifiers_eternal_throne` (`formless_conditions`), `naval_cap_satrapy` (`naval_capacity`).
  - A preset lists the hidden term in `term_data.discrete_terms`. Presets that don't list it are unaffected; most presets don't list `doctrinal_proxy_conditions`.
- **Specialists** (`common/specialist_subject_types`):
  ```
  specialist_bulwark = {
  	icon = "GFX_diplomacy_specialist_subject_bulwark"
  	icon_large = "GFX_diplomacy_specialist_subject_bulwark_large"
  	preferred_ethic = ethic_militarist
  	base_conversion_time = @specialist_base_conversion_time   # 30
  	levels = {
  		{ experience_needed_for_next_level = @level_2_xp_cost perks = { bulwark_1_modifier … } }   # 1200 = "10 years at 100 Loyalty"
  		{ experience_needed_for_next_level = @level_3_xp_cost perks = { … } }                       # 3600 = "30 years at 100 Loyalty"
  		{ perks = { … } }
  	}
  }
  ```
  - The file says `any = { }` must not be renamed; it isn't a real type.
  - XP comes from loyalty: 1200 XP is 10 years at 100 loyalty, so **120 XP = 1 year at 100 loyalty**.
- **Perks** (`common/specialist_subject_perks`) have `subject_modifier`, `overlord_modifier`, `activate_effect` / `deactivate_effect`, `icon`, `desc`, and `main_perk = yes`.
  - **Main perks are replaced by the next level's main perks.** Bulwark penalties go −20%, −35%, −50%; cumulative, they would be −105%.
  - In the game, overlord modifiers sit in non-main perks with an icon. **To check in game:** whether `overlord_modifier` works in a main perk (see Risks).
- **The specialist term value:**
  ```
  specialist_bulwark = {
  	term = specialist_type
  	triggered_loyalty_change = { trigger = { target = { is_militarist = yes } } loyalty_change = 5 ai_acceptance = { subject = 25 } }
  	triggered_loyalty_change = { trigger = { target = { is_pacifist = yes } } loyalty_change = -20 ai_acceptance = { subject = -100 } }
  	activate_effect = { convert_to_specialist = specialist_bulwark … }
  	potential = { agreement_preset = preset_bulwark }
  }
  ```
  - The preset sets `{ key = specialist_type value = specialist_bulwark }`; non-specialist presets use `specialist_none`.
- **Per-level Contribution:** `resource_subsidies_*` `resource_min` / `resource_max` contain, for example, `modifier = { set = @set_factor_2_neg agreement_preset = preset_bulwark has_active_specialization = specialist_bulwark specialist_tier = 2 }`. Tier lines come after the preset's level-1 line, in ascending order. Until conversion finishes, `has_active_specialization` is false and level 1 applies.
- **Level-up messages** (`common/message_types`): `message_type = { key = "SUBJECT_LEVEL_UP_specialist_bulwark" icon = "GFX_message_bulwark_level_up" icon_frame = 1 sound = "discovery" ping = "mixed_notification_green" category = diplomacy }`, and the same with `WE_LEVEL_UP_…`.
  - Loc keys: `MESSAGE_SUBJECT_LEVEL_UP_specialist_<x>_TITLE` and `MESSAGE_WE_LEVEL_UP_specialist_<x>_TITLE`. The game's own: `"Bulwark Specialist Subject Leveled Up"` and `"Bulwark $MESSAGE_WE_LEVEL_UP_TITLE$"`.
  - Message icons: `GFX_message_{bulwark,scholarium,prospectorium}_level_up`.
- **Specialist loc keys:**
  - `specialist_<x>` (name), `specialist_<x>_desc`;
  - `specialist_<x>_subject_modifier` and `specialist_<x>_overlord_modifier`, each with `_desc` (the game's Bulwark ones are "Bulwark" and "Bulwark Advisory");
  - perk keys `<perk>` such as "Bulwark Bonuses I".
- **Ethic triggers:** `is_<ethic>` covers regular, fanatic and absolute. Generated triggers use explicit `has_ethic` ORs built from the tech catalog's `EthicInfo` (Key, FanaticKey, AbsoluteKey), like custom techs.

## Approaches
- **Bonuses.**
  - **Chosen: a hidden agreement term,** the game's own pattern. It needs no script effects, follows renegotiation and the agreement's end automatically, and shows in the Extra terms panel.
  - **Rejected: events that add modifiers when an agreement starts.** They need cleanup when it ends or changes, and race with renegotiation.
  - **Rejected: reusing an existing hidden term** such as `subject_loyalty`. That clashes with the game's values and the forced terms.
- **Levels.**
  - **Chosen: real specialist types.** Levels, XP from loyalty, conversion, the level UI and messages are all in the engine, and that's the only place the game has levels.
  - **Rejected: event-driven fake levels with timers.** They reimplement the engine without its UI.
- **Per-level Contribution.**
  - **Chosen: `specialist_tier` modifiers in the groups' ranges,** exactly as the game does for its specialists.

## Data model (changes in `Core/Addons/AddonSettings.cs`)
```csharp
public sealed record SubjectType(
    string Key, string Name, string Description, string Flavor, string Icon, string CopiedFrom,
    IReadOnlyDictionary<string, string>? Terms = null,
    IReadOnlyList<GroupRange>? Contribution = null,         // level I (and every level when Levels is null)
    string RequirementsFrom = "", bool PlayersCanPick = true, bool AiProposes = true,
    int OverlordWeight = 50, int SubjectWeight = 50,
    IReadOnlyList<Bonus>? SubjectBonuses = null,            // NEW: always on while the agreement runs
    IReadOnlyList<Bonus>? OverlordBonuses = null,           // NEW: Once = false adds up per subject, true = once
    SubjectLevels? Levels = null);                          // NEW: null = not a specialist

public sealed record Bonus(string Modifier, double Value, bool Once = false);   // Once only matters for overlord bonuses

public sealed record SubjectLevels(
    string Icon,                                            // "bulwark" | "scholarium" | "prospectorium" (the game's specialist sprites)
    string LikedEthic = "", string DislikedEthic = "",      // regular ethic keys or gestalt; "" = none
    IReadOnlyList<SubjectLevel>? Steps = null);             // 1..3 entries; index 0 = level I

public sealed record SubjectLevel(
    double Years = 0,                                       // years at 100 loyalty to reach this level from the previous one; ignored for level I
    IReadOnlyList<Bonus>? Subject = null,                   // Once is ignored here (perks)
    IReadOnlyList<Bonus>? Overlord = null,
    IReadOnlyList<GroupRange>? Contribution = null);        // levels II+ only; null = same as the previous level; Default ignored

public sealed record TypeEdit(string Type, IReadOnlyList<GroupRange> Contribution,
    IReadOnlyList<LevelRanges>? Levels = null);             // NEW: base-game specialists only

public sealed record LevelRanges(int Level, IReadOnlyList<GroupRange> Contribution);   // Level 2 or 3; Default ignored
```
- **Equality and hashing:** by value, lists in order, as for the existing records. `AddonSettingsStore` drops nulls on load.
- **Allowed groups:** the groups in `Contribution` (level I) are the allowed groups at every level. A level entry for a group that level I has no entry for is an error. A level I range of 0 to 0 also means the group is not allowed (the editor shows it that way, and a custom group with a non-zero base range is turned off by a 0 to 0 entry): the group stays at 0 at every level, its level entries are ignored with a warning, and the build writes only its level I line. This applies to custom types only.
- **TypeEdit levels** (base-game specialists):
  - A level with no explicit entry keeps the game's own range at that level. When the edit also has a level-I entry for that group, a tier line repeating the game's range is written (see Building).
  - A level entry may exist without a level-I entry for that group; the game's level-I range then stays.
  - The effective range of an edited group at level N is the edit's entry for N, else the game's range at N.
- **Effective range of a group at level N:** the nearest explicit entry at or below N, with level I's `Contribution` as the base.
- **Keys derived from a type key** `preset_faz_<slug>`:
  - specialist `specialist_faz_<slug>`;
  - conditions value `faz_conditions_<slug>`;
  - perks `faz_<slug>_<n>_subject` and `faz_<slug>_<n>_overlord`.

## Reading the game (catalog additions)
- **`VassalCatalog.Specialists`:** from `common/specialist_subject_types` (the winning file per path), excluding `any`:
  - key, icon, icon_large;
  - preferred_ethic;
  - level count;
  - the XP per level, resolving the file's `@variables`.
- **`VassalPresetInfo.Specialist`:** the preset's `specialist_type` term value; null for `specialist_none`, missing or unknown values. The specialist key is the value's `activate_effect.convert_to_specialist` when present, else the value key.
- **`GroupInfo.RangeFor(preset, level)`** (level 1–3; the existing `RangeFor(preset)` = level 1):
  - level 1: the modifiers that count today (only `agreement_preset` conditions);
  - level N ≥ 2: also the modifiers whose conditions are `agreement_preset` (or an OR of them), optionally `has_active_specialization = <any>`, and a tier condition. The tier condition is either `specialist_tier = N` or an `OR` whose entries are all `specialist_tier = n` and include N. The game uses the OR form for Prospectorium's Strategic minimum: `OR = { specialist_tier = 2 specialist_tier = 3 }`. Apply in file order; last matching set wins.
  - `Tiered` stays true when any tier modifier exists for the preset. Other condition shapes are ignored, as today.
- **Ethics and modifiers** come from `TechAddonCatalog` (`Ethics`, `FindEthic`, `Modifiers`, `FindModifier`), so the validator and builder take it too. `AddonCatalogs` already holds both catalogs.
- **The three specialist sprites** (`GFX_diplomacy_specialist_subject_{bulwark,scholarium,prospectorium}` and `_large`) must resolve in `Sprites`, or the icon is an error.

## Validation (`VassalValidator`)
Errors leave the custom type out, as today. They depend only on files and settings.
- **Bonuses** (both lists and every level's lists):
  - a modifier key not matching `^[A-Za-z0-9_]+$` (an empty key: "A bonus has no modifier.");
  - a value that isn't finite;
  - the same modifier twice in one list (for overlord bonuses, the same key and `Once`).
- **Levels:**
  - `Steps` empty or more than 3;
  - `Icon` not one of the three, or its sprites missing;
  - a liked or disliked ethic not in `TechAddonCatalog.FindEthic`;
  - liked equal to disliked (both non-empty);
  - `Years` for level II+ not in `(0, 500]`;
  - a level's range breaking the existing range rules (±0.75, steps of 0.05, min ≤ max) or naming a group level I doesn't allow;
  - a key clash: the derived specialist, conditions or perk keys already exist in the game (`Specialists`, term values, perks), or between custom types.
- **TypeEdit levels:**
  - `Levels` on a preset without a specialist;
  - `Level` not 2 or 3, or above the specialist's level count;
  - duplicate levels;
  - range rule violations.

**Warnings** never change the build:
- an unknown modifier, or one that may not apply to an empire, worded as in `TechValidator` and depending on the modifier list's source;
- a bonus value of 0;
- the starting value outside a later level's effective range: "At level N the starting value X is outside the allowed range." For a TypeEdit, this applies to groups with a level-I entry: its Default against the edit's effective range at each later level. It is skipped at a level where the edit's Default equals the game's starting value for that group and the edit's range there equals the game's range at that level: the game's own data is that way (Bulwark starts at -30% with a level II range of -75% to -45%), and an old change, or a group the user edited, can hold the game's values explicitly.
- levels on with no level bonuses at all;
- level entries for a group whose level I range is 0 to 0: "Level II: the range for <group> is ignored because level I doesn't allow the group."

## Building (`AddonBuilder`)
For each buildable custom type:
- **Bonuses:** written when the type has any subject or overlord bonus.
  - `common/agreement_terms/zzzzz_faz_addons_terms.txt`: `faz_subject_conditions = { term_type = discrete hidden = yes }`. It's written once when any type has bonuses.
  - In `common/agreement_term_values/zzzzz_faz_addons_vassal.txt` (the existing new-groups file; create it if there are no groups), after the groups:
    ```
    faz_conditions_<slug> = {
    	term = faz_subject_conditions
    	possible = { agreement_preset = preset_faz_<slug> }
    	target_modifier = { <subject bonuses> }
    	owner_modifier = { <overlord bonuses, Once = false> }
    	unique_owner_modifier = { <overlord bonuses, Once = true> }
    	extra_term_text_subject = faz_conditions_<slug>_text
    	extra_term_text_overlord = faz_conditions_<slug>_text
    }
    ```
    Empty modifier blocks are left out. `extra_term_text_subject` is written only when the type has subject bonuses, and `extra_term_text_overlord` only when it has overlord bonuses (the game's `naval_cap_satrapy` only has the subject line). Lines are in settings order.
  - The preset's `discrete_terms` gains `{ key = faz_subject_conditions value = faz_conditions_<slug> }`, after the forced terms.
- **Levels:**
  - The preset's `specialist_type` becomes `specialist_faz_<slug>` instead of `specialist_none`.
  - Term value, in the same term values file:
    ```
    specialist_faz_<slug> = {
    	term = specialist_type
    	triggered_loyalty_change = { trigger = { target = { OR = { has_ethic = <liked> has_ethic = <liked fanatic> has_ethic = <liked absolute> } } } loyalty_change = 5 ai_acceptance = { subject = 25 } }
    	triggered_loyalty_change = { trigger = { target = { OR = { … disliked … } } } loyalty_change = -20 ai_acceptance = { subject = -100 } }
    	activate_effect = { convert_to_specialist = specialist_faz_<slug> }
    	potential = { agreement_preset = preset_faz_<slug> }
    }
    ```
    Each `triggered_loyalty_change` is only written when its ethic is set; gestalt has no variants.
  - `common/specialist_subject_types/zzzzz_faz_addons_specialists.txt`:
    ```
    specialist_faz_<slug> = {
    	icon = "GFX_diplomacy_specialist_subject_<icon>"
    	icon_large = "GFX_diplomacy_specialist_subject_<icon>_large"
    	preferred_ethic = <liked>            # only when set
    	base_conversion_time = 30
    	levels = {
    		{
    			experience_needed_for_next_level = <round(next level's Years × 120)>   # not on the last level
    			perks = { faz_<slug>_1_subject faz_<slug>_1_overlord }                 # only perks that exist
    		}
    		…
    	}
    }
    ```
  - `common/specialist_subject_perks/zzzzz_faz_addons_perks.txt`, per level with bonuses:
    - `faz_<slug>_<n>_subject = { main_perk = yes subject_modifier = { … } }`
    - `faz_<slug>_<n>_overlord = { main_perk = yes overlord_modifier = { … } }`
  - `common/message_types/zzzzz_faz_addons_messages.txt`: two `message_type` blocks per specialist, `SUBJECT_LEVEL_UP_specialist_faz_<slug>` and `WE_LEVEL_UP_…`, with `icon = "GFX_message_<icon>_level_up"` and the game's sound, ping and category.
- **Per-level Contribution:** wherever a type's level-1 range lines are written today (appended to built-in groups in place, or in new custom groups), a specialist type also gets one line per level 2..N after its level-1 line, using that level's **effective** range:
  `modifier = { set = X agreement_preset = <preset> has_active_specialization = <specialist> specialist_tier = N } # Faz Addons`
  - Every level ≥ 2 gets a line, even when it equals the previous one, so it doesn't matter whether `specialist_tier` means "exactly" or "at least".
  - Groups level I doesn't allow (no entry, or a 0 to 0 range) stay `set = 0` at every level (one line, as today).
  - **TypeEdit with Levels** (base-game specialists), using the preset's real specialist key:
    - **A group with a level-1 entry in the edit:** after its level-1 line, write a tier line for **every** level 2..count. Each uses the effective range (the edit's entry, else the game's range at that level), because the appended level-1 line would otherwise win at those levels.
    - **A group with only level entries:** one tier line per explicit entry, appended at the end of the block, where it still wins at its level.
    - Either way the output matches `SubjectRanges.AtEdit`.
- **Localisation** (the existing vassal loc file):
  - `faz_subject_conditions: "Conditions"`, and per type `faz_conditions_<slug>: "<Name> Conditions"` and `faz_conditions_<slug>_text: "$MODIFIER$"`.
  - **Specialists:**
    - `specialist_faz_<slug>: "<Name>"` and `_desc: "<Description>"`;
    - `specialist_faz_<slug>_subject_modifier: "<Name>"` and `_overlord_modifier: "<Name> Advisory"`, each with an empty `_desc`;
    - perks `"<Name> Bonuses <I|II|III>"` and `"<Name> Advisory <I|II|III>"`;
    - `MESSAGE_SUBJECT_LEVEL_UP_specialist_faz_<slug>_TITLE: "<Name> Specialist Subject Leveled Up"` and `MESSAGE_WE_LEVEL_UP_specialist_faz_<slug>_TITLE: "<Name> $MESSAGE_WE_LEVEL_UP_TITLE$"`.
- **Numbers:** invariant culture, up to 4 decimals, never `-0`. Output is deterministic.
- **`MayChangeGame` / `ActiveAddons`:** unchanged; a custom type already counts.

## Sessions
The settings change, so the protocol goes from **7 to 8**, with a framing round trip of a type with bonuses and levels.

## UI (`VassalTermsEditor`, following mockup v2)
Custom type editor:
- **Bonuses section:**
  - two columns, **Subject gets** and **Overlord gets**;
  - rows show the modifier name (localised, else the key), the key, the value, and remove. Values of `_mult` keys are typed and shown in percent (10 for 0.1, with a % suffix), as the mockup shows them;
  - overlord rows have an **each subject / once** switch;
  - "＋ Add modifier" uses the same search as the Technologies editor. Extract it into a shared component (e.g. `Components/ModifierPicker.razor`) used by both editors.
- **Levels section:**
  - a switch;
  - the icon picker (three specialist icons), and liked/disliked ethic dropdowns with ethic icons;
  - number of levels (1–3);
  - level cards with "from the start" or "after [N] years at 100 loyalty" / "after [N] more years", and Subject and Overlord bonus lists.
  - **Turning Levels on** creates level I plus levels II and III with Years 10 and 30, no bonuses, and no level ranges (= previous).
  - **Turning Levels off** sets `Levels = null`. When any level has bonuses or its own ranges, it asks for confirmation first, the same way Delete does.
  - **Lowering the number of levels** asks the same confirmation when a level being dropped has bonuses or its own ranges.
- **Contribution section:**
  - with Levels on, one row per group with a range column per level (dual slider and numbers);
  - the starting-value marker on level I only;
  - inherited cells are faded with "= previous". Editing a cell makes it explicit; a "reset to previous" control clears it.
  - With Levels off, as today.
- **Type list:** custom specialists show "custom · specialist · N levels"; other custom types with bonuses show "custom · N bonuses".
- **Base-game specialists:** the Contribution editor shows a column per level with the game's per-level ranges.
  - Editing a level writes `TypeEdit.Levels`. For the edited group, and for every group the change already has an entry for, the editor stores level I and every later level (the game's values where unedited), so those groups are explicit. Other groups get no entries and keep following the game and the other mods. A level entry without ranges counts as no entry everywhere.
  - The old "your range applies at every tier" warning only shows when `Levels` is null.
- **Validation:** issue lists as today. **Session clients:** read-only, as today.

Keep non-trivial logic in static Core helpers (`VassalTermsView`) with unit tests:
- turning levels on and off;
- effective ranges;
- making a cell explicit and resetting it;
- the derived keys;
- the "N bonuses" and "N levels" texts.

## Risks to check in game (real-data step)
1. **`overlord_modifier` in a main perk.** If it doesn't apply, write overlord perks as non-main perks with an icon (`GFX_specialist_perk_<icon>_1_overlord_modifier`). Non-main perks probably stay active at later levels, so each level's overlord perk would then hold the difference from the previous level.
2. **New message types** in a new file are accepted, and the level-up message shows.
3. **An agreement whose value falls outside a new level's range:** record what the game does.
4. **A hidden term listed only by custom presets** doesn't disturb the base presets.

## Testing
- **Model:** equality, hashing, and the store dropping nulls for the new records.
- **Catalog:** `Specialists` (XP through `@variables`, `any` excluded); a preset's specialist; `RangeFor(preset, level)` with the game's Bulwark shape; synthetic files.
- **Validator:** every new error and warning.
- **Builder:** full text for the mockup's Mining Concession (bonuses, 3 levels, per-level ranges, liked Materialist, disliked Spiritualist):
  - the terms file;
  - the term values (conditions and specialist values);
  - the specialists, perks and messages files;
  - the preset's discrete terms;
  - per-level range lines in an edited built-in group and in a new custom group;
  - a base-game TypeEdit with Levels;
  - localisation;
  - determinism, and the build being the same without names or modifiers.log.
- **Session:** protocol 8, round trip.
- **Real data:** build the mockup's example against the user's 4.6.1 install, inspect the files, then the in-game checks above.

## Addition (2026-12-04): blocked term values, full diplomatic weight, perk names
**Mockup (accepted):** `.superpowers/brainstorm/941-1796403843/content/blocked-terms.html`.

**User's words:**
- "some subject types have terms that are restricted like the overlord must defend scholariums because they are made to be defenseless, so the term subject wars doesn't allow none. I want that to be in the custom subjects too."
- Asked whether the −50% diplomatic weight of vassals is the type's or the game's, then: "Yes add a switch."
- "Can't the perks be named that are part of the specialization levels … make the current thing unless making perk names are easy." They are easy (perks already get generated names), so they are included.

**Facts (4.6.1):**
- **Blocking is done by the values, not the terms or presets.** Each term value's `possible` lists the presets that can't use it, e.g. `joins_subject_wars_none` has `custom_tooltip = { fail_text = not_allowed_for_scholarium NOT = { agreement_preset = preset_scholarium } }`. The loc is `not_allowed_for_scholarium: "$TRIGGER_FAIL$Not allowed for §YScholarium§! preset."`. Scholarium is blocked from Subject Conflicts None and Offensive, Can Be Integrated, and Can't Expand.
- **The −50% diplomatic weight** is the hidden term value `naval_cap_unmodified` (term `naval_capacity`): `possible = { NOR = { agreement_preset = preset_satrapy … preset_relic_satrapy … preset_luminarium … preset_doctrinal_proxy } }` and `target_modifier = { diplo_weight_mult = -0.5 }`. Only Satrapy and Relic Satrapy list `naval_capacity` in their presets (their own values). Doctrinal Proxy lists nothing and is excluded, so it gets no value and no penalty. Custom types get the −50% today.
- **The addon already ships the game's term values file.** `GroupFiles` ships each winning term values file holding a changed built-in group, whole under its own name, edited in place. Every custom type adds a 0 to 0 line to each built-in group, so with any custom type `00_agreement_term_values.txt` is already shipped.
- **Perks already have names:** `"<Name> Bonuses <I|II|III>"` and `"<Name> Advisory <I|II|III>"`.

**Approaches (decided):**
- **Blocking: chosen: append a line to the blocked value's `possible`** in the shipped file, the game's own way, with the game's tooltip wording. Rejected: anything on the preset or term; the game has no such field.
- **Diplomatic weight: chosen: exclude the type in `naval_cap_unmodified`'s `possible`,** exactly as Doctrinal Proxy is excluded. Rejected (was the first proposal): an own value for `naval_capacity` named in the preset, which leaves the game's value possible for the type and needed an in-game check.

**Non-goals:** blocking values for base-game types; a diplomatic weight switch for base-game types; perk descriptions or icons.

### Data model
```csharp
public sealed record SubjectType(
    …, SubjectLevels? Levels = null,
    IReadOnlyList<string>? Blocked = null,          // NEW: term value keys agreements of the type can't use
    bool FullDiplomaticWeight = false);             // NEW: no −50% diplomatic weight (excluded from naval_cap_unmodified)

public sealed record SubjectLevel(
    double Years = 0, IReadOnlyList<Bonus>? Subject = null, IReadOnlyList<Bonus>? Overlord = null,
    IReadOnlyList<GroupRange>? Contribution = null,
    string SubjectPerk = "", string OverlordPerk = "");   // NEW: perk names; blank = the generated name
```
- Equality and hashing by value as for the other fields (`Blocked` in order, an empty list equals null). `AddonSettingsStore` drops nulls.
- **Blockable value:** a value of a term custom types set (visible, discrete, not Contribution) that isn't locked to a preset, i.e. a value `VassalTermsView.TermChoices` offers. One shared predicate in Core (the validator must not reference `VassalTermsView`), used by the validator, the builder and the editor.
- **The game's diplomatic weight value** is the constant key `naval_cap_unmodified`.
- **Derived key:** loc `faz_not_allowed_<slug>`.

### Reading the game
- **`AgreementTermValueInfo.NotAllowedFor`** (presets, case as written; empty by default): the presets the value's `possible` excludes, from entries at the top level of `possible`:
  - `NOT = { agreement_preset = P }` holding only that entry, alone or inside a `custom_tooltip`;
  - `NOR = { agreement_preset = P … }` holding only such entries.
  - Other shapes are ignored.

### Validation
Errors (leave the type out):
- **the type's starting value of a term is blocked:** "<Term>: the starting value <Value> is blocked.";
- **every blockable value of a term is blocked:** "<Term>: every value is blocked."

Warnings (never change the build):
- **a blocked key that isn't blockable** (unknown, a hidden term's, locked, or a group): "<key> can't be blocked for custom types, so it's ignored." The build skips it.
- **`FullDiplomaticWeight` on while the mod list has no `naval_cap_unmodified` with term `naval_capacity`** (the build writes nothing then): "The game's −50% diplomatic weight for subjects (naval_cap_unmodified) isn't in the mod list, so the switch does nothing."
- **a term with blocked values that the type doesn't set:** "<Term>: values are blocked but no starting value is set, so the game picks one." (The game's own presets always set the terms they block values of; in-game check 9.)

### Building
- **Term values files:** a winning term values file is shipped (whole, under its own name, edited in place, every other byte the same) when it holds a changed built-in group (as today), a value a buildable type blocks, or `naval_cap_unmodified` while a buildable type has the switch. Each file is written once with all its edits.
- **In each definition of a blocked value** whose `term` is the catalog's term for that value: at the end of its last `possible` block (a new `possible = { … }` block at the end of the definition when it has none), one line per buildable type blocking it, in settings order:
  `custom_tooltip = { fail_text = faz_not_allowed_<slug> NOT = { agreement_preset = preset_faz_<slug> } } # Faz Addons`
  Duplicates in `Blocked` give one line. The order of `Blocked` doesn't change the bytes.
- **In each definition of `naval_cap_unmodified`** (term `naval_capacity`): at the same place, one line per buildable type with the switch, in settings order:
  `NOT = { agreement_preset = preset_faz_<slug> } # Faz Addons`
- **Localisation:**
  - per buildable type with a blocked value that the build writes: `faz_not_allowed_<slug>: "$TRIGGER_FAIL$Not allowed for §Y<Name>§! preset."`;
  - a perk whose level has a non-blank `SubjectPerk` / `OverlordPerk` (trimmed) gets that name instead of the generated one.
- **Preview:** `VassalTypeText` gains a part with the lines the type adds to the game's term values, one per line as `<value key>: <line>`: its blocked values first (in `Blocked` order, skipping unblockable keys and duplicates), then `naval_cap_unmodified` when the switch is on. "" when none.
- **Sessions:** protocol 8 isn't released yet, so it stays 8. The framing round trip covers the new fields.

### UI (following the accepted mockup)
- **Default terms:**
  - under each term's starting-value select, a chip per blockable value: the starting value highlighted, blocked values red and struck through with ⛔;
  - clicking a chip blocks or allows it. The starting value and a term's last allowed value can't be blocked (no toggle; the title says why);
  - in the select, blocked values are disabled and labelled "(blocked)";
  - the section heading shows "N blocked" when any;
  - blocked keys that can't be blocked (e.g. the mod defining them was removed) are listed after the terms as removable chips, "<key> · can't be blocked ×"; removing one drops it from `Blocked`. Without this the type's warning couldn't be cleared.
- **New type from a built-in type:** `Blocked` gets the blockable values whose `NotAllowedFor` names the source preset (the source's starting values never are), and `FullDiplomaticWeight` is on when `naval_cap_unmodified`'s `NotAllowedFor` names it. A copy of a custom type keeps both.
- **Bonuses:** at the bottom of "Subject gets", a switch "Keep full diplomatic weight" with the note "Skips the −50% diplomatic weight the game gives most subjects (Satrapy and Doctrinal Proxy skip it too)." The switch's own issues show under the note.
- **Level cards:** above each side's bonus list, a "Perk name" input with the generated name as placeholder, shown when that side of the level has bonuses (the perk exists only then). Blank keeps the generated name; the name is kept when the bonuses are removed.
- **Preview:** the new part under "Lines added to the game's term values".
- **Logic in `VassalTermsView`** with unit tests: toggling a block (refusing the starting value and the last allowed one), the blocked count, the new-type prefill, the switch, setting a perk name, the generated perk name (shared with the builder).

### Risks to check in game
5. A blocked value is greyed out in negotiation with "Not allowed for <Name> preset.", and the AI doesn't propose it.
6. An agreement already signed with a value blocked later: record what the game does.
7. The switch removes the −50% from the subject's diplomatic weight.
8. Perk names show in the specialist panel.
9. A type that blocks values of a term it doesn't set: which value new agreements start at (a blocked one would mean the engine ignores `possible` there).

### Testing
- **Model:** equality, hashing and the store for the new fields.
- **Catalog:** `NotAllowedFor` with the game's shapes (`custom_tooltip` + `NOT`, plain `NOT`, `NOR`) and ignored shapes.
- **Validator:** each new error and warning.
- **Builder:** an edited term values file with a blocked value that has a `possible`, one without, and `naval_cap_unmodified` with the switch (every other byte the same); a file shipped only for blocks; two types blocking one value; loc; perk names; determinism; the preview part.
- **Real data:** a custom type copied from Scholarium with the switch and named perks, built against the user's 4.6.1 install.

## Fix (2026-12-04): specialist preset line and level sprites
In game, the negotiation view showed a custom specialist type with its preset icon and no levels, unlike Bulwark. Two things were missing.

- **The preset's `specialist_type` line:** the game's specialist presets name their specialist at the top of the preset (`specialist_type = specialist_bulwark`) as well as in the `specialist_type` term. Without it the view doesn't treat the preset as a specialist. A custom type with levels now gets `specialist_type = specialist_faz_<slug>` after its `icon` line; a type without levels doesn't. The catalog already read this line.
- **Level sprites:** the engine draws level N of a specialist in the specialist panel with the sprites `GFX_specialist_tier_<specialist>_N_off` (not reached) and `_on` (reached); main perks have no icon of their own, so without those sprites the level boxes are empty. The game defines them for its three specialists in `interface/specialist_subject_tiers.gfx`, and mods that add specialists ship their own (R55 points at the game's Prospectorium images). Faz Addons now writes `interface/zzzzz_faz_addons_specialist_tiers.gfx` (`VassalTiersPath`, no BOM), written when any custom type has levels: one `spriteTypes` block with, per type in settings order and per level it has, `_off` then `_on`, each pointing at the game's image of the type's icon, `gfx/interface/subjugation/specialist_tiers/specialist_tier_<icon>_N_<off|on>.dds`. Not in the preview.
- **Risk to check in game:** 10. The negotiation view shows the type's specialist icon, its level boxes with the icon's images, the reached ones lit; a type with fewer than 3 levels shows only its levels.
