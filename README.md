# Things Explorer

Adds a bottom‑bar button that opens a window to explore all Things from any loaded mod. Filter by mod and search by name or description; see icons and open info cards. In Dev Mode, view the source XML and copy it along with its file path.

## 🌟 Features

### Explore Things
- **Bottom panel button** opens the Things Explorer window
- **Mod selector**: dropdown with all loaded mods that define `ThingDef`s
- **Search**: filters by label and description
- **List view**: icons + names; click to open the vanilla info window

### Dev Mode Tools
- **XML button** per row (Dev Mode only):
  - Shows source XML with basic highlighting (tag names, attribute values)
  - Displays the source file path (when available)
  - Buttons to copy the raw XML and copy the path
- **Window** is draggable and resizable

## 📦 Installation

### Steam Workshop (Recommended)
1. Subscribe
2. Enable in the Mods menu
3. Load your save or start a new game

### Manual Installation
1. Copy this folder into RimWorld `Mods/`
2. Enable in the Mods menu

## 📋 Requirements

- RimWorld 1.6 (tested)

## 🚀 Compatibility

- UI‑only; does not touch gameplay
- Safe to add/remove mid‑playthrough
- Attempts to locate original XML files inside each mod; if not found, shows a minimal fallback

## 🛠️ Technical Details

- .NET Framework 4.8
- Uses in‑game Def database; no content patches
- XML display: highlighted for readability, copy uses the raw XML

## 📝 Changelog

### v0.1.0
- Initial release: explorer window, mod filter, search, Dev XML viewer (with path), draggable/resizable

## 🤝 Contributing

- Bug reports and suggestions welcome (Workshop comments or issues)

## 📄 License

- MIT (unless stated otherwise)

## 🙏 Credits

- Ludeon Studios – RimWorld
- Harmony team

---

Explore and inspect your modded Things with ease! 🔎
