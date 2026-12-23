<p align="center"><img src="logo.png" width="120" alt="logo"></p>

<h1 align="center">Charlie Murder Mod Menu</h1>
<p align="center">A clean, free in-game mod menu for <b>Charlie Murder</b> (Steam, PC).<br>Press <b>F1</b> in game. Works with mouse + keyboard or a controller. No game files are changed.</p>

---

## Features

**Cheats** – God mode, infinite magic, no magic cooldown, team-up always ready, one-hit kills, freeze enemies, unbreakable weapons + infinite ammo, infinite money, endless skill points, run speed slider, player size slider, slow motion, hide HUD, motion blur / bloom / glow / leaves toggles

**New in v10** – Online is fair now. Cheats only work offline, and that goes for the host too. Online you keep the harmless stuff: emotes, photo mode, visuals and settings. Gear with edited stats gets detected (even if an older version or another tool made it) and is just for looks online; your real gear isn't changed and works again offline. Scores never go to the leaderboards while the mod is running. Thank you Robby [SKA] for the advice and for not being a meanie head <3

**v9** – Pictures next to everything you can spawn: weapons, gear, food & drinks, relics and enemies, using the game's own art (turn them off in Settings > Menu). Fixed a crash when playing with a controller (it crashed when the menu was opened while the game showed a button prompt, like getting revived)

**v8** – The intro got a sound upgrade: the demon now lets out a high-pitched demon shriek (the music fades out right before it), the gun has way more sounds (pulling it from the holster, the safety, racking the slide, the trigger, the empty shell bouncing on the floor), and the gunshot echoes and rumbles away instead of cutting off

**v7** – A brand new launch intro set to my song "fraud": the logo's little demon pulls a gun, racks it, screams and shoots the screen, and the shot cuts straight into the game (press any key once it shows up, or turn the intro off in Settings > Intro). The custom cursor now also shows on the game's own title and pause menus, with its own Settings > Cursor section (on/off, size, logo badge, hide when idle), and the sidebar is sorted into sections (You, Loot, World, Mod)

**v6** – One-click updates (Settings > Updates > Install), your save backs itself up every time you start the game (keeps the last 5), and crash protection: if the game hits an error the menu turns every mod off, keeps the game running and saves a crash report (Settings > Help)

**v5** – Photo mode (freeze the game, move/zoom the camera, save clean screenshots), Mutators (low gravity, exploding enemies, pinata enemies, vampire, glass cannon, enemy size and speed sliders), Gear editor (change strength/speed/defense/AnarChi, rarity and effects on anything you wear), and every keybind now takes any key

**v4** – Controller support (L3 + R3 opens it), cheats for players 2–4 with revive / heal everyone and auto-revive, chaos mode, horde mode, boss rush, weapons / enemies / teleports sorted into sections, spawn enemies where you click (and how many), teleport to where you click, exact money / level / stat editor, damage and enemy toughness sliders, quick wheel (hold C), wave / hooray / shrug emotes on G / H / N, FPS / timer / kill counter, active cheats list, separate mod save with backups and restore, update check

**Player** – Heal, MAX EVERYTHING (level 35, max stats, all tattoos, all levels, $1M), add money, level up, max stats, unlock every skill, skill points, unlock all band members, unlock all levels, all tattoos, followers

**Spawn anything** – every weapon, every enemy and boss, all gear (clothes, hats, gloves, shoes), all food & drink, every relic (or give ALL relics at once), hearts, money, crates, barrels

**World** – Teleport to any level, kill all enemies, skip level, change playthrough difficulty, toggle music, and the game's hidden test events

**Menu** – Smooth black/white/grey UI with its own cursor, animated logo intro with sound on launch (can be turned off), search on every page, favorites, hide anything you don't use, hide whole pages, hotkeys for any cheat (work with the menu closed), pick your menu key, menu size, optional pause while open. Settings are remembered.

**Steam** – Launches as Charlie Murder, so Steam shows "Playing Charlie Murder" and friends can join you. Starts Steam for you if it's closed.

## Install

1. Download the latest zip from **Releases** and unzip it.
2. Run `INSTALL.bat`. If Windows SmartScreen appears: **More info → Run anyway**.
3. Launch with the **Charlie Murder (Mod Menu)** desktop shortcut and press **F1**.

The installer finds the game in any Steam library, backs up your save once (`%APPDATA%\CharlieMurder\game.sav.backup-before-modmenu`) and makes a desktop shortcut.

**Uninstall:** run `REMOVE MOD MENU.bat` in the game's `ModMenu` folder. Starting the game from Steam's Play button always runs the normal, unmodded game.

## Controls

| Key | Action |
|---|---|
| F1 | Open / close (changeable) |
| Mouse | Click, drag sliders, scroll |
| Right-click | Favorite / hide / set hotkey |
| Tab, ← → | Change page |
| ↑ ↓, Enter | Move, activate |
| Type | Search the page |
| Ctrl+F / Ctrl+H / Ctrl+K | Favorite / hide / hotkey |
| Hold C | Quick wheel (favorites) |
| Any key you pick | Photo mode (Settings > Keys) |
| G / H / N | Wave / hooray / shrug |
| Middle mouse | Teleport to cursor (turn on in Fun) |

**Controller:** L3 + R3 open / close · D-pad or stick move · A do it · B back · LB / RB change page · X favorite · Y more options · LT / RT jump a page

## How it works

`CharlieMurder_ModMenu.exe` is a small launcher. It loads the untouched `CharlieMurder.exe` from the game folder, adds an overlay on top, and runs the game. Most features use the game's own built-in developer commands. Nothing in the game folder is modified, and no game code is included in this repo.

## Build from source

Needs only Windows (uses the C# compiler built into .NET Framework 4). Run `src/build.bat`, or:

```
csc -platform:anycpu -target:winexe -optimize "-r:<game folder>\FNA.dll" -out:CharlieMurder_ModMenu.exe Core.cs Menu.cs Extra.cs V5.cs V6.cs Intro.cs -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll
```

## Notes

- Online: cheats are off for everyone, including the host. Emotes, photo mode, visuals and settings still work.
- Most options need you to be in a level.
- Hidden events are the game's own test scenes and can get weird.

## Credits

Made by **qtjw**

- SoundCloud: [soundcloud.com/qtjw](https://soundcloud.com/qtjw) – go listen to my music
- Steam: [steamcommunity.com/id/hqjw](https://steamcommunity.com/id/hqjw/)
- Discord: `killallwhores`

## License

[MIT](LICENSE) – free to use, change and share, just keep the credit. Covers the mod menu's own code and files only, not Charlie Murder or its assets.

## Disclaimer

Unofficial fan mod, free and not for sale. Not affiliated with or endorsed by Ska Studios or Microsoft. Charlie Murder is their property. You need your own copy of the game.
