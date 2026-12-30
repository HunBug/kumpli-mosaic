# Development

Everything runs on one machine, on CPU. Needed: the latest .NET SDK, Docker, `libvips` (with HEIC support),
`python3`, later `uv`.

## Daily commands

```
scripts/up             everything: build, runners up to date, database, server, runners, desktop app.
                       Closing the app or Ctrl+C stops it all again. Logs: data/logs/
scripts/dev build      build everything; warnings are errors
scripts/dev test       all tests; starts a throwaway Postgres in Docker by itself
scripts/dev server     development database + server on http://127.0.0.1:5270
scripts/dev worker     a worker against the local server
scripts/dev desktop    the desktop app
```

`scripts/up` options: `--local` also runs a worker on this machine (by default only when no other runner answers),
`--no-remote` leaves the other machines alone, `--no-app` runs without the desktop app until Ctrl+C.

Other machines that run tools are listed in `dev/runners.local` (not in git; see `dev/runners.example`):
name, SSH host, folder. `scripts/up` copies the worker (published self-contained, so the runner needs no .NET) and
the tools there, runs `scripts/tools-setup` on it, and starts the worker over an SSH connection that also carries
the way back to the server. Nothing is installed outside that folder; `uv` is copied into it when the runner has none.
`scripts/tools-setup` alone makes the tools on this machine ready.

One test project: `dotnet test --project tests/Mosaic.Server.Tests`. Tests use the new .NET test runner
(`global.json`), so it is `--project` and `--solution`, not a bare path.

## Settings

- `src/Mosaic.Server/appsettings.Development.json`: the development database, the made-up archive in
  `tests/fixtures/archive` as root `fixtures`, derived files and facts under `data/` (ignored by git).
- `src/Mosaic.Server/appsettings.Local.json` (ignored by git): your own roots. To work on the real sample:

  ```json
  { "Mosaic": { "ArchiveRoots": { "kumplisagok": "/path/to/fenykepek/kumplisagok" } } }
  ```

- Desktop: `~/.config/mosaic/desktop.json` with `server` and `token`, or the environment variables `MOSAIC_SERVER`
  and `MOSAIC_TOKEN`. Default: `http://127.0.0.1:5270`, no token.
- `Mosaic:ApiToken` empty means the API is open. Fine on `127.0.0.1`; a deployed server must set it.

## Tests

- `tests/Mosaic.TestKit`: a real Postgres with pgvector in a container (`PostgresFixture`), the real server in
  memory on its own empty database (`MosaicApp`), and helpers for the made-up archive (`Fixtures`).
- Desktop tests run the real window without a screen (Avalonia headless, drawn with Skia) against the real server,
  and save pictures of it to `data/screenshots/`. Look at them after changing a view.
- `tests/fixtures/README.md` lists every test file and where it came from.

## Layout

```
src/Mosaic.Core        rules without database, web or UI: media types, dates, later regions and scoring
src/Mosaic.Contracts   shapes sent between the programs
src/Mosaic.Server      API (Api/), archive reading (Archive/), migrations (Migrations/)
src/Mosaic.Worker      runs tools
src/Mosaic.Desktop     Avalonia app: Views/, ViewModels/, Services/ (API client, picture cache)
tools/<name>/          one model or tool each
```

## How it holds up with a big run

```
MOSAIC_SCALE_FACES=100000 scripts/dev test
```

Makes a run of that many made-up faces in a throw-away database (`tests/Mosaic.TestKit/ScaleData.cs`) and times
the server's answers and the Verify place of the app. Takes a few minutes. The numbers are added to
`data/scale.txt` (not in git) and belong in `status.md` when they change. Without the variable these two tests do
nothing, so the usual test run stays short.
