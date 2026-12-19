# SaS2Tweaks

Adds options to tweak stats and mechanics in Salt and Sacrifice, configurable using [Mod Options](https://www.nexusmods.com/saltandsacrifice/mods/40)

The Inventory category includes Skip Invalid Inventory Items. When on, inventory entries whose loot index is outside the loaded catalog are hidden while the inventory and loadout picker build their lists, then restored. This prevents a corrupt or modded save entry from crashing the menu. The save file is not modified.

Keep Items By Name (default on) stores the name of every owned item in the save. The game itself stores only a position in the loot catalog, so removing an item from the catalog used to turn later items into different ones. With this on, items follow their names, and an item that is missing from the catalog stays in the save without being loaded until it exists again. A save gets its names the first time it is written with the mod, so load it with the correct catalog then.

Save Characters On Leave (default Off) saves Player 1, Player 2 or both when the game window is closed during gameplay. The game's own quit menus already save, so this covers closing the window. Force killing the game still loses unsaved progress.

The Saves category includes Enable Extra Save Slots (default off) and Save Slots (6 to 36, default 12). When enabled, the character select list keeps six visible rows, scrolls with the mouse wheel or selection, shows a scrollbar, and shows the 1-based slot number in the top-left of every row. When disabled the vanilla 6 slot menu is used. Changing these settings takes effect after restarting the game.

Every cheat-like value defaults to vanilla. The stat regen rates start at 0, and all damage, defense, parry, block and drop settings start at 1.

Made with https://github.com/xamionex/SaltAndSacrificeBepInExTemplate
