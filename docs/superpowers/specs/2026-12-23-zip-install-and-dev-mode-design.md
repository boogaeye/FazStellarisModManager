# Zip install, folder buttons, fairer session differences and developer mode

Date: 2026-12-23. Status: approved.

Six small changes to the manager. "My call" marks what the user did not decide; everything else is theirs.

## Why

- Friends get mods as zips, and installing one by hand is the step that goes wrong before a session.
- A session says "differs" for things that do not matter. SlumberingAncients on the user's PC has 1,709 files, 1,621 of them in `.git` and `.superpowers`, so a friend's clean copy can never match.
- Match host leaves an unapproved native mod out without asking, then reports it as missing.
- People who build native mods are asked to approve the same mod after every rebuild.

## Not goals

- Hosting or joining behaves the same with developer mode on. It is only for developers who are tired of the approve pop-up.
- No change to the session protocol (stays 9), so v0.1.11 can still join.
- No change to the native loader itself, and nothing from `native-loader/` is committed.

## 1. Settings: clickable folders

- The Game, Workshop and App data lines become links that open the folder in Explorer. A **Documents** line (the Stellaris user folder) is added.
- A folder that was not found stays plain text. One that has gone missing since gives an error line on the page.

## 2. Drop a zip to install

- Drop one or more `.zip` files anywhere in the window, on any tab. Dropping anything else says "Only .zip files can be installed."
- **What counts as a mod in the zip**, at any depth, so wrapper folders are fine:
  - `X.mod` next to the folder its `path` names (or next to a folder `X`);
  - otherwise a folder with its own `descriptor.mod`; the folder's name is used;
  - otherwise a `descriptor.mod` at the top of the zip; the zip's name is used.
- Anything else in the zip (README, loader files for the game folder) is not installed, and the result says how many files were left.
- **Written to** `<user folder>/mod/<name>/` plus `<name>.mod`, each keeping the name it has in the zip. The outer descriptor's `path` is always rewritten to `mod/<name>`, because a friend's zip can hold a path from their PC. Entries that point outside the mod's folder make the whole zip refused.
- **New mods install at once.** If any mod is already installed, a window lists what the zip holds, marks what would be replaced, and lets the user untick mods.
- **Replacing** (my call): the new copy is unpacked completely first, then swapped in, so a failure leaves the old one working. The old folder goes to the Recycle Bin. A folder that holds a `.git` is never replaced, because that would throw away someone's repository; the message says so.
- A mod whose descriptor points outside the Stellaris `mod` folder is never replaced either: that is a developer's own copy (the user's SlumberingAncients points at its source folder).
- **Which copy is replaced** (added after the review): the mod with the same `.mod` file name, else the local one with the same mod name, because Stellaris loads neither of two mods that share a name. It keeps its own file and folder name. The window names the mod that goes when that is not plain. A folder that belongs to another mod is never replaced. If the only other copy is a Workshop one, the window asks first and says that both would be off until you choose one.
- **Code:** installing never approves it. The result names every mod whose code still needs approval, and says so when developer mode means Apply won't ask. The Session page keeps **Match host** available for a mod that matches the host's but whose code isn't approved.
- **Closing the manager during an install** asks first. An install that was cut off is undone at the next start.
- `ugc_…` descriptors (Workshop) and Faz Addons in a zip are skipped with a note, and files inside "." folders are not unpacked (my calls).
- **Afterwards:** the library is refreshed and the result line has an **Add to my list** button (my call: installing does not change the list by itself). In a session the mods are rescanned, as after a Workshop update.
- A mod with code is not approved by installing it. The usual approval still applies.
- If Windows refuses the write, the message names the folder and the reason.

## 3. Session differences

- **DLC** never makes a player differ, does not stop "Matches the host", and is gone from the short text under a player's name. The DLC tile and list stay, in neutral colours, marked "for information". What Match host writes for DLC does not change (my call).
- **Ignored in mod folders and mod zips:** every file inside a folder whose name starts with `.`, at any depth, plus `.gitignore` and `.gitattributes` (my call: they come with `.git`).
- Other files that start with `.` still count. A Workshop mod in the user's list has real script files named `...MECR_delegate_traits_….txt`.
- The rule runs both when scanning (which also makes scans faster and smaller) and when comparing. The second one is needed because a player on v0.1.11 still sends those files.

## 4. Mod list: open folder

- Each installed mod's row gets a folder button. A mod that is a zip opens Explorer with the zip selected. Mods that are not installed have no button.

## 5. Match host and unapproved native mods

- Clicking **Match host** (or matching from the Workshop pop-up) first checks the host's list for installed mods whose code is not approved. If there are any, the approval window from the Mods tab opens. Approving carries on with the match; closing it stops without changing anything.
- Mods left unticked, and native mods that can't run at all (from the Workshop, or broken), are listed in the result with the reason, and the result is **Needs attention**, not "Matches the host". Today it can say it matches while the mod is missing.
- Under "Missing", a mod that is installed but not approved says "Installed, but its code isn't approved. Click Match host to approve it."
- `SessionService` itself still never approves anything.

## 6. Developer mode

A switch on the Settings page. It is on until it is switched off or the manager closes, and is never saved.

While it is on:
- **Apply** and **Apply & Launch** approve the list's code without asking. Those exact files stay approved afterwards (my call: otherwise the game would later load the mod's script without its code).
- The game's own check is off, so a rebuilt mod runs without clicking Apply. This uses the loader's existing `approve_all = 1` line in `<game folder>\snl.cfg`.
- **Match host still asks.** Those mods come from someone else.
- The tab bar shows a small "Developer mode" label (my call), so it is not left on by accident.

About `snl.cfg`:
- The manager adds its own marked line and removes only that line. An `approve_all = 1` the user wrote is left alone; the user's PC has one today.
- If the manager crashes, its line is removed the next time the manager starts.
- If the game folder or the loader is not found, or the file can't be written, developer mode still skips the pop-up and says that the game still checks, so Apply is needed after a rebuild.

## Approaches

Developer mode was the only part with a real choice:
- **A. Only skip the pop-up.** Nothing in the game folder changes, but every rebuild needs another Apply.
- **B. Also turn off the game's check (chosen by the user).** A rebuild just runs. The cost is that any native mod in the list runs unchecked while it is on, and that a crash leaves it on until the next start.

For dropping files (my call): the browser part of the window passes the dropped files' paths to the app. Reading them through the page instead would copy large mods through memory, and the window's own drop events never reach it because the browser covers it.

## Left to the builder

Names, file layout, exact button icons and wording not quoted here, and how the pieces are split for testing. Everything except the drop hand-off, Explorer and the Recycle Bin should be plain Core code with tests.
