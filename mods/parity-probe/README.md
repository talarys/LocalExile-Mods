# Parity Probe

Dumps a character's final stats to JSON, for the LocalExile parity tests against Path of Building. Server only; it changes nothing in the game.

## Commands

- `/parity dump <path>`: writes your character's latest final stats to `<path>` as JSON, sorted by stat id. A relative path is under the mod's folder and may not leave it; an absolute path is written as given. Folders are created.
- `/parity status`: whether stats have been captured for your character, and how many.

The JSON: `{"character", "level", "class", "stats": [{"id", "name", "value"}, ...]}`. Stat names come from the server's stat catalog (the client's Stats.dat ids).

## Settings

None.

## Notes

Stats are captured each time the server sends the client its final stats, and dropped when the player leaves.
