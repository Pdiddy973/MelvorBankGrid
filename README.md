# Bank Grid

![Bank Grid: a bank tab with logs, ores, bars and gems each in their own column and empty spots between them, and the Bank Grid options window with Show Grid, Grid Color and Grid Brightness](docs/nexus-main.png)

Makes the bank in Melvor Idle 2 a free grid: any item in any spot, with gaps, and a locked item keeps its spot. It is off at first. Open a bank tab and tick "Free grid" next to the sort buttons to turn it on for that tab.

## Features

- Drag an item to any empty spot and it stays there. Drop it on another item to swap the two.
- Move several selected items together and they keep their shape.
- A light grid shows where items can go while you drag. Hold them at the bottom of the grid to add empty rows.
- Locked items cannot be dragged, swapped or sorted away. When one runs out, its spot stays empty for it.
- "No manual sort" and "No auto-sort" keep the game's sorting out of a tab, with or without the free grid.
- Choose where empty spots show, and change the grid's color and brightness, in Bank Grid Options (bank settings or the Mods menu, F1).

<p>
  <img src="docs/bank-settings.png" alt="The bank's General Options with Show Grid set to Free grid tabs only and a Bank Grid Options row with an Open button" width="420">
  <img src="docs/bank-grid-options.png" alt="The Bank Grid options window: Show Grid, Grid Color #FFFFFF and Grid Brightness 100%, each with a Reset button" width="440">
</p>

## Notes

- Every bank tab and every character has its own layout.
- The game's sorting still lines up items that are not locked, unless you turn it off for the tab.
- An item that is not locked gives up its spot when it runs out. A new item takes the first free spot.
- Right-click the empty spot of a locked item to give that spot up.
- Turning Free grid off forgets that tab's spots and gaps. It asks first.
- While you search the bank, the results show as the game lists them.
- Nothing is added to your save.

## Install

1. Install [Melvor Mod Loader](https://github.com/falorfrozen-cmd/MelvorModLoader) 0.1.3 or newer.
2. Download `BankGrid-<version>.zip` from [Releases](https://github.com/Pdiddy973/MelvorBankGrid/releases) or [Nexus Mods](https://www.nexusmods.com/melvoridle2/mods/137).
3. Extract it into the game folder (Steam > right-click Melvor Idle 2 > Manage > Browse local files). The mod ends up in `mods\BankGrid\BankGrid.dll`.
4. Start the game.

To uninstall, delete `mods\BankGrid`. The bank keeps its order, without the gaps.

## Links

- [Nexus Mods](https://www.nexusmods.com/melvoridle2/mods/137)
- [Releases](https://github.com/Pdiddy973/MelvorBankGrid/releases)
- [Report a problem](https://github.com/Pdiddy973/MelvorBankGrid/issues)

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## More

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
<summary>Reporting a problem</summary>

[Open a bug report](https://github.com/Pdiddy973/MelvorBankGrid/issues/new?template=bug_report.yml) and add `MelvorModLoader.log` from the game folder.

For a problem with moving items, turn on the drag debug log first. It is off by default. With the game closed, open `mods\BankGrid\settings.json` and add `"DebugLog": true` (create the file as `{ "DebugLog": true }` if there is none). Start the game and do what goes wrong: the mod writes what the grid does while you drag to `mods\BankGrid\drag-debug.log`, started again with every game start. Attach that file to the bug report, then remove the line again.

</details>

<details>
<summary>After a game update</summary>

The mod uses a few private parts of the game's bank page. If a game update changes them, the mod writes a line to `MelvorModLoader.log` and leaves the bank as the game shows it.

</details>

## Credits

Made with the help of Claude, Anthropic's AI assistant. Built on Melvor Mod Loader by falorfrozen.

## License

MIT. Not affiliated with Games by Malcs or Jagex; includes none of the game's files.
