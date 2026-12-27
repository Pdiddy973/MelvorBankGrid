# Bank Grid

A mod for Melvor Idle 2 that makes the bank a free grid: any item in any spot, with gaps, and a locked item keeps its spot.

![Bank Grid: a bank tab with logs, ores, bars and gems each in their own column and empty spots between them, and the Bank Grid options window with Show Grid, Grid Color and Grid Brightness](docs/nexus-main.png)

Requires [Melvor Mod Loader](https://github.com/falorfrozen-cmd/MelvorModLoader) 0.1.3 or newer.

## What it does

- **Drag an item to any empty spot** and it stays there. Drop it on another item and the two swap. Several selected items move together. While you drag, a light grid shows where the item can go: empty spots are lit, items to swap with are outlined, and locked ones are dark. With several items, it shows where each one lands. To go further down, hold the items at the bottom of the grid (or just below it): after a moment it adds empty rows and scrolls down with you.
- **A locked item keeps its spot** (the game's own lock on an item). It cannot be dragged or swapped, and Sort lines the other items up around it. When it runs out, its spot stays empty for it. Right-click that spot to give it up.
- **An item that is not locked** gives up its spot when it runs out. A new item takes the first free spot.
- **Every bank tab has its own layout**, and so does every character.
- **Free grid**, a tick box next to the bank's sort buttons, switches the free grid on for the tab that is open. It is off at first. Turning it off asks first: the tab goes back to the game's normal layout, and its spots and gaps are forgotten.
- **No manual sort** and **No auto-sort**, the tick boxes after it, keep the game's Sort buttons and its auto-sort out of the tab that is open, with or without the free grid. Every tab has its own choices.
- **Show Grid**, in the bank's settings, shows the empty spots in tabs with a free grid only, in every tab, or not at all.
- **Bank Grid Options**, a window opened from the bank's settings or from the loader's Mods menu (F1), has Show Grid too, and **Grid Color** (a hex color) and **Grid Brightness** (10% to 200%), which change how the grid looks, also while you move an item. Each has a **Reset** button.

<p>
  <img src="docs/bank-settings.png" alt="The bank's General Options with Show Grid set to Free grid tabs only and a Bank Grid Options row with an Open button" width="420">
  <img src="docs/bank-grid-options.png" alt="The Bank Grid options window: Show Grid, Grid Color #FFFFFF and Grid Brightness 100%, each with a Reset button" width="440">
</p>

The game's Sort buttons, and its auto-sort setting, still sort: items that are not locked are lined up without gaps. Lock the ones that are to stay, or switch sorting off for the tab. While you search the bank, the results show as the game lists them.

## Install

1. Install Melvor Mod Loader.
2. Download `BankGrid-<version>.zip` from [Releases](https://github.com/Pdiddy973/MelvorBankGrid/releases).
3. Extract it into the game folder (Steam > right-click Melvor Idle 2 > Manage > Browse local files). The mod ends up in `mods\BankGrid\BankGrid.dll`.

To uninstall, delete `mods\BankGrid`. The bank goes back to the game's own list, in the same order without the gaps.

Tested with Melvor Idle 2 0.11.9-alpha.7 and Melvor Mod Loader 0.3.2.

<details>
<summary>How it works</summary>

The game shows a tab with a pool of item buttons, one after another. The mod makes that grid tall enough to have a button for every item, puts it in a scroll area, and moves each button to the spot its item has. Clicks, selection, tooltips and quantities are still the game's own.

The spots are kept in `mods\BankGrid\layouts\`, one file per character. Nothing is added to the save. The game's own order of a tab follows the grid (row by row), so selecting a range works as it looks. An empty spot does not use bank space.

The game has no id for a bank tab, so the mod knows a tab by its name and items. That way its layout and choices stay with it when you load an older save in which the tabs are in another order.

</details>

<details>
<summary>Translations</summary>

A language is a file in `lang/` next to the mod, named by its code (`de.json`, `pt-BR.json`). The mod uses the game's language when it has a file for it, and English otherwise. To pick another language, put its code in a file `language.txt` next to the mod.

To add or fix a language, copy [`lang/en.json`](lang/en.json), translate the text on the right of each line, keep `{0}`, and [open a translation issue](https://github.com/Pdiddy973/MelvorBankGrid/issues/new?template=translation.yml) or a pull request.

For developers: every text goes through `Lang.T("...")`. After changing one, run `python3 .github/check-lang.py --update`.

</details>

<details>
<summary>Build from source</summary>

Needs the game, Melvor Mod Loader and the .NET 10 SDK.

```powershell
dotnet build -c Release
```

The DLL goes straight to `<game>\mods\BankGrid\`. If the game is in another Steam library, add `-p:GameDir="D:\SteamLibrary\steamapps\common\Melvor Idle 2"`. Close the game first, because it locks the DLL. `powershell -File package.ps1` makes a release zip in `dist\`.

Without the game installed, build against the stand-in assemblies in `refs/`:

```bash
bash refs/build-refs.sh
dotnet build -c Release -p:GameDir="$PWD/refs/game" -p:OutputPath="$PWD/build/"
```

</details>

<details>
<summary>Making a release</summary>

1. Set `<Version>` in `BankGrid.csproj` and add the changes to `CHANGELOG.md`.
2. Publish a GitHub release with the tag `v<version>`. Leave the title and description empty: the Build workflow fills them and attaches the zip.

The workflow also uploads to Nexus Mods once the secret `NEXUSMODS_API_KEY` and the variables `NEXUS_MOD_ID` and `NEXUS_FILE_ID` are set. Without `NEXUS_FILE_ID` that part is skipped.

</details>

<details>
<summary>Reporting a problem</summary>

[Open a bug report](https://github.com/Pdiddy973/MelvorBankGrid/issues/new?template=bug_report.yml) and add `MelvorModLoader.log` from the game folder.

For a problem with moving items, turn on the drag debug log first. It is off by default. With the game closed, open `mods\BankGrid\settings.json` and add `"DebugLog": true` (create the file as `{ "DebugLog": true }` if there is none). Start the game and do what goes wrong: the mod writes what the grid does while you drag to `mods\BankGrid\drag-debug.log`, started again with every game start. Attach that file to the bug report, then remove the line again.

</details>

<details>
<summary>After a game update</summary>

The mod uses a few private parts of the game's bank page. If a game update changes them, the mod writes a line to `MelvorModLoader.log` and leaves the bank as the game shows it.

</details>

## Made with Claude

This mod was written with the help of Claude, Anthropic's AI assistant, and tested in game by Pdiddy973.

## License

MIT. Not affiliated with Games by Malcs or Jagex; includes none of the game's files.
