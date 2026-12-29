# PiKoRe — Current State

*Update this file at the end of every development session. It is the first thing to read at the start of a new session.*

---

## Phase

**Phase 6 complete. Ready to start Phase 7.**

---

## Last session

Added learning material blocks B–E partial (L008–L020 excluding L019).

Lessons written at git `a501752`:
- L008 — Why two databases
- L009 — Repository pattern
- L010 — BEGIN IMMEDIATE, raw SQL, no ORM
- L011 — Schema migrations
- L012 — BackgroundService
- L013 — SemaphoreSlim and Polly retry
- L014 — DagEngine / DAG model
- L015 — Plugin hierarchy (IPlugin / IInProcessPlugin / ExternalPluginInfo)
- L016 — Reversed dispatch direction
- L017 — ExifPlugin and future CLIP embedder look the same
- L018 — End-to-end JPEG trace
- L020 — Debug endpoint reference

`learning/README.md` and `learning/CURRICULUM.md` updated to reflect all new lessons as done.

---

Previous session: Implemented Phase 6 (In-Process Plugins: Exif + Thumbnail).

Changes applied:
- `PostgresMediaStore` created in `PiKoRe.Data` — implements `IMediaStore` using Dapper + Npgsql. Methods: `UpsertMetadataAsync` (ON CONFLICT), `UpsertThumbnailAsync` (ON CONFLICT), `UpsertTagAsync` (ON CONFLICT), `UpsertDescriptionAsync` (plain INSERT), `GetFileDetailsAsync` (5-table query, returns null if all empty). `UpsertEmbeddingAsync` and `SearchByEmbeddingAsync` throw `NotImplementedException` — deferred to Phase 8 (requires `Pgvector.Npgsql`).
- `NullMediaStore` created in `PiKoRe.Data` — no-op `IMediaStore` used when PostgreSQL is unavailable at startup. Keeps DI wiring intact; all writes are silently dropped, reads return null/empty.
- `ExifPlugin.cs` created in `PiKoRe.Plugins.Exif` — uses `MetadataExtractor.ImageMetadataReader.ReadMetadata`; writes each non-null tag as `"{directory.Name}.{tag.Name}"` → `UpsertMetadataAsync`. Supports `image/*`, `video/*`, `audio/*`.
- `ThumbnailPlugin.cs` created in `PiKoRe.Plugins.Thumbnails` — images via ImageSharp (resize to max 256px, save JPEG); videos via FFMpegCore (extract frame at 1s to temp file, then ImageSharp resize). Thumbnail path: `Thumbnails:Directory` config key → `~/.config/pikore/thumbnails/{fileId}.jpg`. Supports `image/*`, `video/*`.
- `LibraryScannerService.cs` created in `PiKoRe.Host/Services` — `BackgroundService`; reads `LibraryPaths` array from config; runs `IFileScanner.ScanAsync` for all paths concurrently on startup, then `WatchAsync` concurrently for the host lifetime. Logs Warning and exits if no paths configured.
- `PiKoRe.Host/PiKoRe.Host.csproj` — added `ProjectReference` for `PiKoRe.Plugins.Exif` and `PiKoRe.Plugins.Thumbnails`.
- `PiKoRe.Host/Program.cs` — registered `IFileScanner → FileScanner`, `IInProcessPlugin` for both plugins, `LibraryScannerService` as hosted service. `IMediaStore` registered via factory closure over `postgresAvailable` flag (set after `DatabaseMigrator.MigratePostgres`; lazy singleton creation means the correct implementation is used). Added `Thumbnails:Directory` to the in-memory config collection.
- `GET /debug/files/{id}` extended — now calls both `IFileIndexStore.GetByIdAsync` (SQLite identity) and `IMediaStore.GetFileDetailsAsync` (PostgreSQL analysis) and returns `{ identity, analysis }`. `analysis` is null when no analysis data exists yet.
- `tests/PiKoRe.Plugins.Tests/` — new test project. 5 tests: `JpegFile_ExtractsMetadataAndWritesToStore`, `WavAudioFile_CompletesWithoutException`, `JpegFile_CreatesThumbnailOnDiskAndWritesToStore`, `JpegFile_ThumbnailIsResizedToAtMost256px`, `VideoFile_GeneratesThumbnailWhenFFmpegAvailable` (no-op skip if ffmpeg not on PATH).

`dotnet build`: 0 errors, 2 warnings (Avalonia NU1903 — not actionable).
`dotnet test`: 13/13 passing (6 Core + 5 Plugins + 2 Data).

---

## What was done

### Phase 6
- `PostgresMediaStore` — full `IMediaStore` implementation for metadata, tags, thumbnails, descriptions; embedding methods stubbed for Phase 8
- `NullMediaStore` — degraded-mode fallback when postgres is unreachable at startup
- `ExifPlugin` — MetadataExtractor, all media types
- `ThumbnailPlugin` — ImageSharp (images) + FFMpegCore (video frames), 256px JPEG output
- `LibraryScannerService` — wires `FileScanner` to the Host; reads `LibraryPaths` from config
- Host wiring — plugin registrations, IMediaStore factory, scan trigger
- `/debug/files/{id}` — now stitches identity (SQLite) + analysis (PostgreSQL)
- 5 new plugin tests, all passing

---

## Next concrete step

**Phase 7 — Avalonia UI Skeleton**

Main tasks:
- `App.axaml` layout — `DockPanel` root, left nav sidebar (200px), center `VirtualScrollGrid`
- `ViewModels/MainViewModel.cs` — `ObservableCollection<ThumbnailItem>`, loads first 200 thumbnails on startup, loads 20 more on scroll
- `ThumbnailItem.cs` — `FileId`, `ThumbnailPath`, `FileName`, `MediaType`; image decode on background thread
- `Controls/ThumbnailGrid.axaml` — `ItemsRepeater` with `UniformGridLayout`, 256×256 cells, video/audio overlay icon
- App DI wiring — `Program.cs` builds `IHost` with all services registered, DI in `App.axaml.cs`

Pre-requisite: `PostgresMediaStore` must be reachable for `GetFileDetailsAsync` to return thumbnail paths. Start `docker compose up -d` before launching the UI.

---

## Open questions / blockers
- `Tmds.DBus.Protocol` 0.16.0 vulnerability warning (NU1903): transitive through Avalonia. Not actionable.
- `UpsertEmbeddingAsync` / `SearchByEmbeddingAsync` throw `NotImplementedException` — Phase 8 must add `Pgvector.Npgsql` to `PiKoRe.Data` and implement these.
- `ThumbnailPlugin` video path silently fails at runtime if `ffmpeg` is not installed — how to surface this to the user is deferred (job will be marked Failed; user can see it via `/debug/jobs/failed`).
- Video thumbnail test (`VideoFile_GeneratesThumbnailWhenFFmpegAvailable`) is a no-op stub — needs a real video fixture file added to the test project once ffmpeg availability strategy is decided.

---

## Recent decisions
- No new entries in DECISIONS.md — Phase 6 followed settled decisions D-001 through D-030.

---

## Known issues / tech debt
- NU1903 from `Tmds.DBus.Protocol` 0.16.0 — no action until Avalonia updates
- `AllowMissingPrunePackageData` in `PiKoRe.Host.csproj` — remove if SDK is updated
- `DequeueAsync` orphans a job if its `file_index` row is deleted between enqueue and dequeue — acceptable for MVP
- `UpsertEmbeddingAsync` / `SearchByEmbeddingAsync` — Phase 8 stubs
- Video thumbnail test is a compile-time-only stub — no real video fixture
