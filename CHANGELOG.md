# Changelog

## Unreleased
- The game's normal layout no longer shows for a moment when the bank is opened in a tab with a free grid.
- Several items dragged in a tab with "No auto-sort" no longer jump back when a stack in that tab grows at the same moment.
- A tab deleted right after loading keeps its layout for an older save that still has it.
- Holding a drag at the edge of the grid scrolls at the same speed at any frame rate.
- The "Kept for ..." tooltip no longer stays when another tab or a search is opened.
- A broken or incomplete language file no longer stops the mod: the next matching language, or English, shows instead.
- After a game update that changes how locked items are stored, the mod leaves the bank and its saved spots alone.

## 0.1.1 - 2026-12-27
- Several selected items keep their shape when moved, around the item you grab: a column stays a column, in the preview too. An item whose spot is taken goes to the next free one.

## 0.1.0 - 2026-12-27
- The bank is a free grid: drag any item to any spot, leave gaps, and drop an item on another to swap them. A light grid shows where it can go while you drag, and where each of several selected items lands. Hold items at the bottom of the grid to add empty rows below.
- A locked item keeps its spot: it is not dragged, swapped or sorted away, and the spot waits for it when it runs out.
- "Free grid" tick box for each bank tab, off at first. Turning it off asks first, then puts that tab back in the game's normal layout.
- "No manual sort" and "No auto-sort" tick boxes, for each bank tab: the game's Sort buttons, or its auto-sort, leave that tab alone, with or without the free grid.
- "Show Grid" in the bank settings: the empty spots show in tabs with a free grid, in every tab, or not at all.
- A Bank Grid Options window, opened from the bank settings or the loader's Mods menu: "Grid Color" (a hex color) and "Grid Brightness", each with a Reset button.
- A tab's layout and choices stay with it when an older save is loaded in which the tabs are in another order.
- A drag debug log for bug reports, off by default: "DebugLog": true in settings.json turns it on (see the README).
