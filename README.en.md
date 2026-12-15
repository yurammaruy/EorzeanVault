<p align="center"><img src="images/banner.png" alt="Eorzean Vault" width="100%"></p>

# Eorzean Vault

[Português](README.md) · **English** · [日本語](README.ja.md) · [Deutsch](README.de.md) · [Français](README.fr.md)

All your FFXIV storage in one vault.

## What it does

- One panel per storage, each with its own icon, all visible at once
- **Drag** an item from one panel to another to transfer it
- Main tab with what opens anywhere; retainers and storeroom on a second tab
- Opens the game's saddlebag, hidden, along with the vault (can be turned off)
- Search, filter by category and storage, sorting
- Shows where each item is and how many you own
- Interface in Portuguese (default), English, Japanese, German and French

> Eorzean Vault does **not** raise the game's storage limit. It links your inventories: see everything together and move items between them.

## Supported storage

| Storage | How it is read |
|---|---|
| Character inventory | Automatic |
| Armoury Chest | Automatic |
| Chocobo saddlebag | When you open the saddlebag |
| Premium saddlebag | With the subscription, when you open it |
| Retainer inventory | When you open each retainer's inventory |
| Housing storeroom | When you open the storeroom at the house |

Whatever has been read is saved on your computer, so it stays visible after the retainer or house is closed.

## Moving items

Click an item, pick the stack and the destination. Each click moves **one stack**; there is no queue or automation.

| From | To |
|---|---|
| Inventory | Armoury (gear), saddlebags, open retainer, storeroom (decorations) |
| Armoury Chest | Inventory, saddlebags, open retainer |
| Saddlebags | Inventory, Armoury |
| Retainer | Inventory (the game may send gear to the Armoury) |
| Storeroom | Inventory |

The saddlebag, retainer or storeroom must be open in game. The storeroom takes decorations only, is **experimental** and starts off (enable it in settings).

## Installation

1. In game, type `/xlsettings` and open the **Experimental** tab
2. Under **Custom Plugin Repositories**, paste the address below, press **+** and save
3. Type `/xlplugins`, search for **Eorzean Vault** and install

```
https://raw.githubusercontent.com/yurammaruy/EorzeanVault/main/repo.json
```

## Usage

`/evault` opens the vault. `/evault potion` opens it with a search. Change the language in the settings tab.

## Notice

Third-party plugins are not permitted by the Square Enix Terms of Service. Use at your own risk. FINAL FANTASY XIV © SQUARE ENIX. Fan project, not affiliated with Square Enix.

## Marks and bulk actions

- **Right-click** an item for the game's own menu, with extra choices: *sell*, *sell for Seals*, *trash* and *extract materia*. Each mark puts an icon on the item.
- **Sell / Seals:** opening an NPC shop or the Grand Company Expert Delivery shows a window with the marked items; you confirm and it sells them one by one.
- **Delete trash** and **Extract materia:** buttons in the bottom bar, always with a list to confirm. Gear set items and items with materia attached are never discarded.
- **Show** filter: extractable, ready (100%) or marked.
- It all goes through the game's own windows, one item at a time, and can be stopped. Automating actions may break the Terms of Service; use at your own risk.

- Option **Hide gear set items from the Armoury Chest** (Settings): hides gear set pieces and shows how many there are and how many slots are really free.
