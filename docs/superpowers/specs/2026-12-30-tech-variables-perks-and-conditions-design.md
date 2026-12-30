# Technologies that change variables, more requirements, perks in the Tech Tree and fewer question marks

Date: 2026-12-30. Status: approved.

Four changes. "My call" marks what the user did not decide; everything else is theirs.

## Why

- Mods such as "Counter-based SMBH from EHOF" keep their limits in event variables (`can_ehof_supermassive`). The user wants a custom technology to be able to raise such a variable, so an EHOF can spawn more black holes.
- Custom technologies can only be limited by ethics and required technologies.
- Ascension perks that give technologies are only a line of text under "Obtained from". The user wants to see them in the Tech Tree the way the game shows them.
- Too many conditions end in "?" although the save holds the answer.

## Not goals

- No separate Variables addon and no settings addon for Gigas. Both were turned down.
- `@` script constants are not changed.
- Perks that give no technologies are not shown in the Tech Tree.
- No editing of perks.

## Order

Part 1 first, because the perk card's ✔/✖ marks use it. Then part 2, then part 3. One release.

## 1. Fewer question marks

Measured with the user's mod list (1,773 technologies) and the save 2410.07.28: 284 technologies have "?" as their overall answer for the user's empire. For 258 of them every condition behind the "?" can be answered with the additions below. For perks 125 of 429 conditions have "?", and about 115 of those can be answered.

**Newly answered, from the viewer's own country in the save:**

| Condition | Answer comes from |
|---|---|
| `exists = this` / `root` | always yes |
| `exists = federation` / `overlord` | whether the country has one |
| `uses_ship_category = X` | the country's `graphical_culture`, looked up in the `ship_kinds` of `common/graphical_culture` (game and mods) |
| `is_nomadic` | the country's `is_nomadic` field; missing means no |
| `founder_species = { … }`, `owner_species = { … }` | class and traits of the founder species: `is_archetype`, `is_species_class`, `has_trait`. The archetype comes from `common/species_classes` |
| `has_trait` directly on the empire | the founder species' traits (my call; the game uses it this way in `ap_hydrocentric`) |
| `check_variable`, `is_variable_set` | the country's `variables` |
| `num_ascension_perks` | number of perks taken |
| `has_policy_flag`, `has_relic` | `policy_flags`, relics |
| `has_crisis_level` | `crisis_progression` levels |
| `is_subject`, `is_overlord` | `overlord`, `subjects` |
| `is_galactic_custodian`, `is_galactic_emperor` | the galactic community's leader |
| `has_megastructure` | the empire's own megastructures |
| `is_pirate`, `is_primitive` | the country type |
| `days_passed` | the save's date |
| `can_research_technology = X` | the "Available when" of X, at most 8 deep |
| `has_…_flag = @name` | the script constant's value, then the flag as today |
| `if` / `else_if` / `else` | the branch whose `limit` holds |

**Rules**

- A wrong mark is worse than a "?". Whatever cannot be read for certain stays "?".
- A variable the save doesn't list stays "?" with the note "not set yet" (my call: I could not confirm what the game does with an unset variable). `is_variable_set` is answered "no" for it.
- An `if` whose `limit` is "?" makes the whole `if` "?", unless every branch gives the same answer.
- `check_variable` lines and `num_ascension_perks` show the current value as a note ("now 8"), like the year conditions do.
- A `?` after a scope name (`founder_species?`) means "if it exists" and is read like the plain name.

**Stays "?"** (26 technologies): conditions on owned planets (9), collected DNA (8), federation perks (5), menace perks (2; none of the user's saves has one, so how they are stored is unknown), contact with a given country (1), ship designs (1). Conditions about other empires also stay "?", because players in a session may not see them.

**In a session** the host's manager reads the save, so a player gets the new answers only when the host has this version. The new facts are sent for the player's own country only. In "Technologies only" streaming nothing changes: no facts are sent.

The same checker is used by the Events page. Events about an empire get the same answers. Events about something else (a planet, a leader, a fleet) keep the "?" for the newly answered conditions (added after the review): `has_trait` or `is_variable_set` there is about the planet or leader, so the empire's answer would be a wrong mark. What such events show today does not change.

## 2. Ascension perks in the Tech Tree

As in the mock-up (`.superpowers/drafts/ascension-perks-mockup.html`).

- A tab **Ascension perks** next to the technology list, with the number of perks that give technologies in this list (11 in the user's). Perks that can never be picked (`potential = { always = no }`) are hidden there, under "Obtained from" and in the Whole tree (added after the review: the game has three such leftovers, all named "Galactic Wonders", for old saves). Search works on name, key and the technologies given.
- **Selecting a perk** shows it in the Focus view as the game's own perk card: background, hexagon icon with frame, line, title and text. What it needs is on the left (technologies and perks named in its requirements), the technologies it gives on the right, each with the badge used today ("Gives", "Research option", "+25 %").
- **The side panel** follows the game's tooltip: effects, technologies gained, variables it changes, and requirements with ✔/✖/? from part 1. The requirements are the perk's `possible` conditions, as in the game (added after the review). A separate line says whether the perk is offered to this empire at all, from `potential`; its condition "not taken yet" is left out, because it would show ✖ on every perk the player has. "You have this perk" is shown when the save says so.
- **From a technology:** a perk that gives it appears as a card under "Obtained from" and as a node in the Focus view. Clicking it opens the perk.
- **Whole tree** (my call): a perk is a small hexagon next to the technologies it gives, with a switch to hide them. If a perk's technologies are far apart, the hexagon is repeated instead of drawing long lines.
- **Pictures** come from the user's own game and mod files, read the way technology icons are. Nothing from the game is put in the repository. A picture that is missing leaves a plain box in the app's colours.
- A perk that several mods define is shown once, as the last one loaded, like technologies.

## 3. Technologies addon

### 3a. Variables

A custom technology gets a section **Changes variables (each time it's researched)**. Each row has a variable, **Add** or **Set to**, and a number (whole or decimal, may be negative).

- **Picking a variable:** a searchable list of country variables found in the scripts of the game and the enabled mods, with the mod each comes from. A name can also be typed; one that isn't in the list gives a warning, not an error.
- **Finding them:** names in `set_variable`, `change_variable` and `check_variable` blocks in `events/` and `common/`. Scripts don't say reliably which kind of object a variable is on, so the list says "used in" with the file. Only a country's variables can be changed (my call: a technology belongs to an empire).
- **Text players see:** optional, one line per technology, shown exactly as typed in the technology's tooltip (`prereqfor_desc`). Left empty, the tooltip doesn't mention the change (my call).
- A repeatable technology does it again at every level.

**How it is built.** Technologies have no "when researched" effect, so Faz Addons writes:

- `common/on_actions/zzzzz_faz_addons_tech.txt`: adds one hidden event to `on_tech_increased`;
- `events/faz_addons_tech.txt`, namespace `faz_addons_tech`: that `country_event`, with one block per technology that checks `last_increased_tech`. **Add** first sets the variable to 0 if it is not set, then uses `change_variable`; **Set to** uses `set_variable`.

Both files are only written when a buildable technology changes a variable, so nothing changes for those who don't use this.

**Limits, said in the editor:** a technology that was already researched when the change was added does not apply it afterwards. The mod that owns the variable decides what the number means.

### 3b. Requirements

"Who can research it" gets four more lists: **Ascension perks**, **Traditions**, **Civics** and **Origins**, each a searchable picker with names, icons and the mod it comes from.

| List | Several chosen means | Written as |
|---|---|---|
| Ascension perks | all needed | `has_ascension_perk` |
| Traditions | all needed (my call) | `has_tradition` |
| Civics | any one (my call: an empire only has a few) | `OR` of `has_valid_civic` |
| Origins | any one (an empire has exactly one) | `OR` of `has_origin` |

- The label says it: "needs all of" or "needs one of".
- The kinds are combined: ethics and perks and traditions and so on must all fit. They go into the technology's `potential`, next to today's ethics.
- Tradition trees' "adopt" and "finish" entries are in the list, so "has finished Supremacy" can be required.
- A key that isn't in the mod list is an error, and the technology is left out of the build, like a missing prerequisite today.
- A technology without any of the new settings gives exactly the same bytes as before.

### Sessions

The host's addon settings are sent to the players, and each builds the same Faz Addons from them. An older manager would drop the new settings without saying so and build something else, so the session protocol goes from 9 to 10 and everyone in a session needs the new version (my call).

## Approaches considered

**Changing a variable from a technology**

1. *Event on `on_tech_increased`* (chosen): the game's own hook, works for every country variable, and other mods' files are not touched.
2. *Editing the mod's own scripts* that set the variable: breaks when that mod is updated.
3. *Editing the mod's `@` constants*: only works where a mod uses constants, and this mod doesn't.

**Question marks**

1. *Read more of the viewer's country* (chosen): small additions to the reader, 258 of 284 answered.
2. *Read planets, federations and other empires too*: a slower read for a few more technologies, and some of it is not for other players' eyes.

**Perks in the tree**

1. *The game's card in the Focus view* (chosen, from the mock-up).
2. *Perks as ordinary technology nodes*: less work, but they would look like technologies.

## Checking it

- Tests first for every rule above, including: a technology without new settings builds the same bytes, and nothing about other countries is sent to a player.
- The measurement from part 1 is run again on the user's mod list and save. Expected: about 26 technologies left with "?". A sample of the new ✔/✗ is compared with the save by hand.
- Reading the save must not become noticeably slower (measured before and after).
- The built Faz Addons is parsed back and its events checked. **In the game, the user** researches a test technology and checks that the variable changed.

## Left to the builder

File layout, class names, the order of the lists, exact wording of tooltips and warnings, and how the hexagons are placed in the Whole tree.
