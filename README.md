# Faz Stellaris Mod Manager

A Windows mod manager for **Stellaris**, built for playing modded multiplayer with friends. It gets everyone onto the same mods in the same order, and shows you what those mods really do to your game.

**[Download the latest version](https://github.com/boogaeye/FazStellarisModManager/releases/latest)** (Windows 10 or 11, free)

## Install

1. Download `FazStellarisModManager-win-x64.zip` from the [latest release](https://github.com/boogaeye/FazStellarisModManager/releases/latest).
2. Unzip it into a folder you own, such as `Documents\FazStellarisModManager`. Avoid `Program Files`: the app can't update itself there.
3. Run `FazStellarisModmanager.exe`.

You need Stellaris on Steam. You don't need to install .NET. Windows 11 already has the Microsoft Edge WebView2 Runtime the app uses; on Windows 10 you may have to [install it](https://developer.microsoft.com/microsoft-edge/webview2/).

The app isn't code-signed, so Windows may warn about an unknown publisher the first time you open it. Every download is built by GitHub from the code in this repository.

Your game and Stellaris folders are found automatically. If they aren't, set them in **Settings**.

## Play with friends

Everyone needs the app.

1. **The host** sets up their mod list, opens the **Session** tab and clicks **Start hosting**. If Windows asks about the firewall, allow the app.
2. **Everyone else** enters the host's public IP address and port, and clicks **Join session**.
3. Each player sees what differs from the host: mods that are missing, extra, changed or in another order.
4. **Match host** copies the host's list and order. It can download missing Workshop mods through Steam. Mods that aren't on the Workshop have to come from the host.
5. When everyone is ready, start the game as usual.

**Can't connect?** The host has to forward the port (TCP, 27015 unless changed) on their router.

## What it does

- **Mods:** save mod lists, drag mods into order, and apply or launch a list in one click. Install a mod by dropping its `.zip` on the window, and update all of a list's Workshop mods at once. You get a warning when later mods overwrite most of a mod's files.
- **Session:** compare and match mods with friends, as above.
- **Tech:** the tech tree as your mods change it: what each tech unlocks, its bonuses, conditions and research weights. Conditions are checked against your save. Ascension perks that give techs are shown with what they need and what they give. A map of the whole tree plans the route to any tech.
- **Events:** search every event in your mod list, see what triggers it and what each option leads to.
- **Conflicts:** which parts of a mod the game ignores because another mod replaces them, and why.
- **Live Game:** a scoreboard of the empires in your game, and where each of your resources comes from and goes, modded ones included. It reads your saves, so it updates with each autosave. A host can share it with the players in the session.
- **Addons:** make your own small changes without writing a mod: Galactic Market rules, new technologies, and vassal types and terms. A new technology can give bonuses or change a mod's variables, and can require ascension perks, traditions, civics or origins. Everyone in a session gets the host's version.

## Good to know

- **Close the Paradox launcher before you apply a list.** It would overwrite the list, so the app won't apply while it is open.
- **Your files are backed up.** The app saves a copy of the game's mod list (`dlc_load.json`) each time it changes it. Backups and your own lists are in `%AppData%\FazStellarisModmanager`.
- **Installing a mod you already have** asks first and puts the old copy in the Recycle Bin. A mod you are developing is never replaced: a git repository, or a mod whose `.mod` file points outside the Stellaris mod folder.
- **Some differences don't count in a session:** DLC, git files and folders starting with ".".
- **Updates:** the app checks for a new version when it starts and asks before installing it. You can turn that off in **Settings → Updates**. If it can't update itself, unzip the new version over the old folder.

## Made with AI help

I design and test this app. Most of the code is written with Claude, an AI assistant, and I review it. The code is public, every change goes through over 1,600 automated tests, and GitHub builds the downloads directly from this code.

## For developers

### Build and run

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project FazStellarisModmanager -c Release
dotnet test FazStellarisModmanager.Tests
```

A copy you build yourself doesn't update itself.

### Developer mode

For mods that carry their own code for the Stellaris Native Loader; most mods don't. The app normally asks you to approve that code. Turn on **Developer mode** in **Settings** and **Apply** stops asking, and the game stops checking, so a rebuilt mod runs at once. It ends when you switch it off or close the manager. While it is on, every native mod in your list runs unchecked. **Match host** still asks.

### Release a new version

Set `<Version>` in `FazStellarisModmanager/FazStellarisModmanager.csproj`, commit, then tag the commit and push both:

```bash
git tag v0.2.0
git push origin master v0.2.0
```

GitHub Actions tests the code, builds the app and publishes the release. Installed copies offer the update the next time they start.

### Project layout

| Project | Purpose |
|---|---|
| `FazStellarisModmanager` | The desktop app (WPF + Blazor Hybrid) |
| `FazStellarisModmanager.Core` | Everything behind it: mod lists, comparing, sessions, saves, and reading the game's files |
| `FazStellarisModmanager.Steam` | Workshop downloads through the Steam client |
| `FazStellarisModmanager.Tests` | Tests (xUnit) |

Design documents are in `docs/superpowers/`.
