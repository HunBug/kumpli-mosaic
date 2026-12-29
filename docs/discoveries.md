# Discoveries

Surprising things about libraries, tools, models and our files, so that the next session does not find them again.
One entry each: what, when found, why it matters. PiKoRe's list for the same C# libraries is in
`archive/2026-05-pikore/DISCOVERIES.md`.

## Build and tests

- **`dotnet test` on .NET 10+ needs the new runner.** `global.json` sets `"test": {"runner":
  "Microsoft.Testing.Platform"}`; then it is `dotnet test --project <path>` or `--solution`, not a bare path.
  *2026-12-29.*
- **xunit must stay on 3.2.x** while `Avalonia.Headless.XUnit` 12.2.2 asks for `xunit.v3 < 4.0`. *2026-12-29.*
- **A library used by tests references `xunit.v3.extensibility.core`**, not `xunit.v3` (which demands an
  executable project). *2026-12-29.*
- **`dotnet sln add` fails on `.slnx` when a second project goes into the same folder** ("already contains a
  project") with SDK 11.0.101. Edit `Mosaic.slnx` by hand; it is a short XML file. *2026-12-29.*
- **A piped test command hides failures.** `scripts/dev test | grep ...` exits with grep's code. Twice a commit
  went through with a red test this way. Take the exit code of the test run itself before committing. *2026-12-29.*
- **The test server reads `src/Mosaic.Server/appsettings*.json`** (its content root is the project folder). So
  `appsettings.Local.json` with the real archive would be seen by tests; `Program.cs` skips it in the `Testing`
  environment and a test checks that. *2026-12-29.*

## Libraries

- **Avalonia 12** builds with the 11-era template after removing `Avalonia.Fonts.Inter`, `Avalonia.Diagnostics`
  and the `BindingPlugins.DataValidators` line. `TextBox.Watermark` is now `PlaceholderText`; `Bitmap.Save(string)`
  is obsolete. *2026-12-29.*
- **A property that returns a new `Task` on every read must not be bound with `^`** or polled: each read starts
  the work again. Keep the task in a field or an observable property (`SamplesViewModel.ViewedPicture`).
  *2026-12-29.*
- **Avalonia has no virtualized wrap grid built in.** The grid is a virtualized column of rows, each row a
  horizontal strip of tiles; the row length follows the width. *2026-12-29.*
- **Dapper and Postgres types:** `timestamptz` comes back as `DateTime` (UTC), so the contracts use `DateTime`, not
  `DateTimeOffset`; `count(*)` is `bigint`, cast `::int` for `int` fields; `jsonb` is read as `::text` and parsed;
  positional records map when column aliases match the parameter names. *2026-12-29.*
- **Postgres keeps microseconds, .NET has 100 ns ticks.** A file's change time read back from the database never
  equals the one from the file system unless both are cut to microseconds. *2026-12-29.*
- **Database text order is not ordinal.** Tests that compare lists sort in C#. *2026-12-29.*
- **`0.2 + 0.4` is not `0.6`:** two boxes that only touch gave a sliver of overlap. `Box.Overlap` treats anything
  under a millionth as nothing. *2026-12-29.*

## Native libraries

- **libvips and Avalonia must not load in the wrong order in one process.** The system's libvips brings the
  system's HarfBuzz; Avalonia ships its own (`libHarfBuzzSharp`). When libvips loads first, Avalonia's text shaping
  calls into the system's copy and the process dies with a segmentation fault (`hb_shape_plan_create_cached2`) or
  "malloc(): invalid size", with no test output at all. Only the desktop tests hold both (server and app in one
  process); `tests/Mosaic.Desktop.Tests/TestApp.cs` shapes one text before any test starts. Found with
  `coredumpctl info`. Never put libvips into the desktop app itself. *2026-12-29.*
- **A test run that reports fewer tests than expected, or exit code 134 or 139, is a native crash**, not a pass.
  *2026-12-29.*

## Our files

- `kumplisagok/2004`: 1,020 files: 928 photos, 71 videos, 9 text, 1 audio, 11 other. 852 have a date in the
  metadata, 168 only the file system's. No file failed. *2026-12-29.*
- Reading a photo once into memory for hash, metadata and size (instead of three reads) matters over sshfs.
  *2026-12-29.*
