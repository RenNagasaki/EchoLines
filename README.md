# Echolines

Echolines collects FINAL FANTASY XIV dialogue lines reported by Echokraut installations and
keeps them in one place, in all four game languages.

Echokraut extracts dialogue from the game's own data files, but that extraction is never quite
complete: speakers that cannot be resolved, content added by a patch, sheet families nobody has
looked at yet. Echolines closes that gap from the other end — every line a player actually sees
is reported once, and what the extraction does not know shows up here.

Three things are sent per line: the text, its language, and which NPC speaks it. The player's
character name is replaced by a placeholder before sending. Nothing about the player is
transmitted or stored: no character name, no world, no account, no play time, no file paths.
Reporting is on by default and can be switched off in Echokraut under Settings → General.

New lines land in a staging table first and are only promoted once three separate installations
have reported them, so a single source cannot inject anything.

## API

Both endpoints are anonymous, always answer `200`, and are rate limited. `400` means the payload was
broken or oversized, `429` means slow down — the client ignores both and tries again later. Neither
ever surfaces as a message in game.

### `POST /v1/lines` — the live path

A player saw a dialogue line. The client buffers and sends roughly every 60 seconds or every 50 lines.

```jsonc
{
  "installId": "<guid>",          // random per installation, derived from nothing
  "pluginVersion": "0.19.3.1",
  "origin": "live",
  "lines": [
    { "lang": "de", "npc": "Alphinaud Leveilleur", "gender": "Male",
      "race": "Elezen", "npcBaseId": 1000123,
      "text": "Nun denn, <PLAYERFIRSTNAME>, ...",  // placeholder, NEVER the real name
      "hash": "<slug>",
      "source": "AddonTalk" }
  ]
}
```

### `POST /v1/lines/import` — the bulk path

A plugin-side harvest submits one language's entire result, roughly 288 000 lines in chunks of up to
1000. Same rules as the live path, its own rate budget, and without exception into quarantine: one
sender cannot push anything public no matter how much it submits.

```jsonc
{
  "installId": "<guid>",
  "pluginVersion": "0.19.3.1",
  "origin": "harvest",
  "chunk": 7, "chunkCount": 288,   // for the client's own resumability; the server may ignore them
  "lines": [ /* … up to 1000 … */ ]
}
```

Notes for client authors:

- **Send `X-Install-Id` as a header as well as in the body.** The rate limiter has to partition
  before the body is read; without the header a request is limited by IP alone, which lumps
  everyone behind one NAT together.
- **The `hash` field is accepted but not trusted.** The server recomputes it from `text` and uses its
  own value as the key. Send it anyway — a mismatch is logged and is a useful signal that the two
  sides have drifted.
- **The text must already be tokenised.** Replace the character name before sending, not after.

## Admin UI

`/admin`, behind a single operator account. Three jobs:

- **Quarantine** — release or turn down entries by hand, below the three-installation threshold. This
  matters most for the rarer languages, where three harvesting installations may never turn up.
- **Insights** — "seen live but never harvested" is the harvest gap, and the point of the whole build.
- **Drive import** — reads the old "one JSON file per line" Google Drive stock into the main table.

The password is a PBKDF2 hash in `Admin__PasswordHash`. Generate one with:

```
docker compose run --rm server dotnet Echolines.Server.dll hash-password
```

An empty hash refuses every login rather than allowing every login.

## Running it

```
cp .env.example .env      # set POSTGRES_PASSWORD and ADMIN_PASSWORD_HASH
docker compose up -d
```

The schema is migrated on startup.

## Development

```
.claude/verify.ps1        # build + tests, exits 0 when green
```

`Echolines.Tests` runs against in-memory SQLite rather than the InMemory provider, because
`UNIQUE(pending_id, voter_key)` *is* the consensus rule and the InMemory provider ignores unique
indexes entirely.

## License

[GNU Affero General Public License v3.0](LICENSE.md), the same as Echokraut and the other Echotools
projects. AGPL rather than GPL is the right fit here for a reason worth stating: this is server
software people reach over a network, and section 13 is what keeps a hosted copy from becoming a
closed fork of the community's own data pipeline.
