Bank Grid 0.1.0  -  a mod for Melvor Idle 2
===========================================

Makes the bank a free grid: any item in any spot, with gaps, and a locked item keeps its spot.

REQUIRES
--------
Melvor Mod Loader 0.1.3 or newer (install it first).

INSTALL
-------
Extract the zip into the game folder (Steam > right-click Melvor Idle 2 > Manage > Browse local
files). The mod ends up in mods\BankGrid\BankGrid.dll. Start the game.

HOW TO USE
----------
  - Drag an item to any empty spot. Drop it on another item to swap the two. Several selected
    items move together. While you drag, a light grid shows where the item can go, and where
    each selected item lands; locked spots are dark.
  - To move items further down, hold them at the bottom of the grid (or just below it): after a
    moment it adds empty rows and scrolls down with you.
  - Lock an item (the game's own lock) to keep it in its spot: it cannot be dragged or swapped,
    and Sort lines the others up around it. When it runs out, its spot stays empty for it.
    Right-click that spot to give it up.
  - An item that is not locked gives up its spot when it runs out. A new item takes the first
    free spot.
  - Every bank tab and every character has its own layout.
  - "Free grid", next to the bank's sort buttons, switches the free grid on for the tab that is
    open. It is off at first. Turning it off asks first: the tab goes back to the game's normal
    layout, and its spots and gaps are forgotten.
  - "No manual sort" and "No auto-sort", after it, keep the game's Sort buttons and its auto-sort
    out of the tab that is open, with or without the free grid. Every tab has its own choices.
  - "Show Grid", in the bank's settings, shows the empty spots in tabs with a free grid only, in
    every tab, or not at all.
  - "Bank Grid Options", opened from the bank's settings or from the Mods menu (F1), has Show
    Grid too, and "Grid Color" (a hex color) and "Grid Brightness" (10% to 200%), which change how
    the grid looks, also while you move an item. Each has a "Reset" button.

The game's Sort buttons, and its auto-sort setting, line up every item that is not locked. Lock
the ones that are to stay, or switch sorting off for the tab. While you search the bank, results show as the game lists them.

The spots are kept in mods\BankGrid\layouts. Nothing is added to your save.

UNINSTALL
---------
Delete the folder mods\BankGrid. The bank keeps its order, without the gaps.

REPORTING A PROBLEM
-------------------
Open a bug report at https://github.com/Pdiddy973/MelvorBankGrid/issues and add
MelvorModLoader.log from the game folder.

For a problem with moving items, turn on the drag debug log first (it is off by default): with
the game closed, add "DebugLog": true to mods\BankGrid\settings.json (or create the file with
{ "DebugLog": true } in it). Start the game and do what goes wrong; the mod writes what the grid
does to mods\BankGrid\drag-debug.log. Attach that file to the bug report, then remove the line
again.

LANGUAGES
---------
The mod's texts follow the game's language when the lang folder has a file for it, and are in
English otherwise. To pick another language, put its code (de, fr, pt-BR...) in a file
language.txt in mods\BankGrid.

TESTED WITH
-----------
Melvor Idle 2 0.11.9-alpha.7 and Melvor Mod Loader 0.3.2.

This mod was written with the help of Claude, Anthropic's AI assistant, and tested in game by
Pdiddy973.

Nexus Mods: https://www.nexusmods.com/melvoridle2/mods/137
Source and license (MIT): https://github.com/Pdiddy973/MelvorBankGrid
Not affiliated with Games by Malcs or Jagex; includes none of the game's files.
