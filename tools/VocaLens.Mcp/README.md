# VocaLens.Mcp (local, private)

A small MCP server that lets a desktop AI app read and edit the VocaLens card library
**on this computer**. It runs over stdio only: no network port, no server, no keys.
It is not part of the app and is not shipped in any release.

## Tools

| Tool | What it does |
|---|---|
| `get_cards` | Read, search, filter and page through cards; choose the fields to return |
| `create_cards` | Create 1–50 cards in a deck; an existing word is skipped (no duplicates on retry) |
| `update_cards` | Change only the fields that are sent; needs the card's `version` |
| `delete_cards` | Delete specific cards after the user confirmed (dialog in the AI app, or a confirmation code) |
| `get_decks` | List all decks (app folders) with ids, paths and card counts |
| `create_deck` | Create a deck, optionally inside another deck |

## Safety

- **Writes are refused while VocaLens is open.** The app keeps the library in memory and would
  overwrite changes made behind its back. Reading always works.
- Before every change a zip copy of `library\` is written to `mcp-backups\` next to it (the newest 30 are kept).
- A lock file (`mcp.lock`) makes sure two writers never mix.
- Every change checks the card's `version` (a fingerprint of its content). If the card changed in the
  meantime, nothing is saved. A batch is all-or-nothing.
- Unknown field names are refused with a clear message.
- The server uses the app's own `FileCardStore` and `CardLibrary` code (linked source files), so the
  file format is always the same as the app's.

## Build and run

```powershell
dotnet publish tools\VocaLens.Mcp -c Release -o C:\Tools\VocaLens.Mcp
C:\Tools\VocaLens.Mcp\VocaLens.Mcp.exe --check
```

`--check` prints the data folder, the number of cards and decks, and whether the app is running.

The data folder is found automatically (`%LOCALAPPDATA%\<publisher>\com.companyname.vocalens\Data`).
To use another folder: `--data "<folder that contains library\folders.json>"` or the `VOCALENS_DATA`
environment variable.

## Connect to Claude Desktop

Edit `%APPDATA%\Claude\claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "vocalens": {
      "command": "C:\\Tools\\VocaLens.Mcp\\VocaLens.Mcp.exe"
    }
  }
}
```

Restart Claude Desktop. Set `delete_cards` to "ask every time" in the connector's tool permissions.

## Tests

```powershell
dotnet run --project tools\VocaLens.Mcp.Tests
```

The tests use a temporary library and also start the real server over stdio.
