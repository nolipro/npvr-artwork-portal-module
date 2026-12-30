# Artwork Portal 2.5.9 - Release Notes

## New features and fixes

- **EPG channel picker**: added **Hide unselected** / **Show unselected** next to **Deselect all** in both the portal EPG dialog and the embedded NextPVR panel. Selected channels stay checked and visible; unselected channels can be hidden and shown again without losing the selection.
- **Channel tiles**: compact three-column cards with checkboxes, channel number pills, channel logos from the guide and the numeric channel ID under the channel name (for example `72750` for CHLTDT, `53502` for CBMDT). Selected and unselected cards remain colour-distinct, with no zoom effect. The selection-mode row no longer overflows on iPad widths.
- **TVTV.ca channel logos**: grid channel logos are written into new TVTV XMLTV guides; TVTV guides without channel icons reuse matching Gracenote logos by TMS channel ID until the next refresh. Logos are served through an authenticated allow-listed proxy.
- **Gracenote guide coverage**: selected durations now start at the current grid slot instead of yesterday (`-s 0`) and fetch one extra 3-hour chunk, so a 14-day selection covers 14 real days from now.
- **Localized download progress**: TVTV.ca and Gracenote phases/status details and main download errors are localized in French when the portal language is French and in English otherwise. The embedded panel sends the same language header.
- **TVTV.ca website artwork**: TVTV.ca artwork search now also queries the TVTV.ca program dialog for newer website artwork URLs (`https://www.tvtv.ca/api/v2/gn/pi/assets/...`), includes them alongside downloaded guide artwork when assets differ, and supports website URL previews and imports. TVTV series key art is kept as a secondary XMLTV icon.
- **Open NextPVR button**: opens `guide.html` instead of `index.html`.
- **Update script support prompt**: `scripts/update-stack.sh` displays an EN/FR support message with a clickable `https://buymeacoffee.com/nolipro` link and an optional macOS dialog (`SUPPORT_DIALOG=0` disables the dialog).
- **Generic tutorials**: added `docs/guide-installation-update-en.md`, `docs/guide-installation-mise-a-jour-fr.md` and their HTML versions, linked from both READMEs and `MISE-A-JOUR-NEXTPVR.fr.md`.
- Updated module and asset cache versions to 2.5.9.

## Validation

- .NET 10 Release build successful with no warnings.
- 95 automated .NET tests passed.
- EPG script syntax, XMLTV validation and Retry-After tests passed.
