# PiKoRe — Action Plan

*Agent-executable task plan. Read CURRENT_STATE.md, DECISIONS.md, and DISCOVERIES.md before starting any phase. Update CURRENT_STATE.md when a phase completes.*

*Format per task: checkbox, description, verifiable done-condition, and any file-level specifics.*

---

## Open Decisions (resolve before Phase 1)

These are pending — record each as a new DECISIONS.md row when confirmed.

| ID | Decision | Recommendation | Status |
|----|----------|----------------|--------|
| D-011 | SQLite file location | Configurable; hardcoded default acceptable for v1 | DECIDED |
| D-012 | Core HTTP port layout | `:7700` plugin registration + job progress; `:7701` debug/admin | DECIDED |
| D-013 | Plugin auto-start in MVP | Core does NOT execute `startup_command` in v1 — plugins pre-started | DECIDED |
| D-014 | In-process plugin interface | `IInProcessPlugin` in Core; registered in DI, no HTTP round-trip | DECIDED |
| D-015 | EF Core role | Drop entirely — Dapper + DbUp for PostgreSQL, `Microsoft.Data.Sqlite` for SQLite | DECIDED |
| D-016 | Avalonia window layout | Single window: virtual grid (main), left nav sidebar, settings page | DECIDED |

---

## Phase 1 — .NET Solution Skeleton ✅ COMPLETE

**Goal:** Compilable, empty projects with correct references. No logic yet.

**Done when:** `dotnet build` exits 0 with no warnings. Solution visible in IDE with all projects.

**Actual outcome:** `dotnet build` exits 0, 2 warnings (unfixable Avalonia transitive dep NU1903). All 7 projects created, all references wired, all packages added.

### Tasks

- [x] **Rename gitignore → .gitignore** at repository root.

- [x] **Create solution** — `PiKoRe.slnx` (`.slnx` format, .NET 10 SDK default — see D-019).

- [x] **Create projects** — all target `net10.0` (changed from plan's `net9.0` — see D-017):
  - `src/PiKoRe.Core/`, `src/PiKoRe.Data/`, `src/PiKoRe.UI/`
  - `src/PiKoRe.Plugins.Exif/`, `src/PiKoRe.Plugins.Thumbnails/`
  - `tests/PiKoRe.Core.Tests/`, `tests/PiKoRe.Data.Tests/`

- [x] **Project references** wired as planned.

- [x] **Add NuGet packages** — `Polly.Extensions.Http` was skipped (deprecated in Polly v8, see D-018). All others added as planned.

- [x] **Delete** auto-generated `Class1.cs` / `UnitTest1.cs` stubs.

- [x] **Create empty directory structure**: `Migrations/SQLite/`, `Migrations/PostgreSQL/`, `plugins/`.

- [x] **Verify**: `dotnet build` exits 0 (2 warnings — Avalonia transitive dep, not actionable).

---

## Phase 2 — Core Interfaces + DB Schemas ✅ COMPLETE

**Goal:** All public contracts in `PiKoRe.Core` defined. Both DB schemas applied by DbUp. No implementation beyond interfaces.

**Actual outcome:** `dotnet build` 0 errors. `dotnet test` 2/2 passed (Testcontainers PostgreSQL + pgvector). All interfaces, models, events, migration files, and `DatabaseMigrator` created. Post-phase addendum applied (D-023, D-024, D-025): `SupportedMediaTypes` added to `IPlugin` and `ExternalPluginInfo`; `MediaType` added to `IndexedFile`; `MediaTypes` constants class created; SQLite migration `0002_add_media_type_columns.sql` added.

### Tasks

#### 2a — Core interfaces (`src/PiKoRe.Core/`) ✅

- [x] **`Abstractions/IPlugin.cs`** — includes `SupportedMediaTypes: IReadOnlyList<string>` (see D-024)
- [x] **`Abstractions/IInProcessPlugin.cs`**
- [x] **`Abstractions/IPluginRegistry.cs`**
- [x] **`Abstractions/IJobQueue.cs`**
- [x] **`Abstractions/IJobRunner.cs`**
- [x] **`Abstractions/IFileScanner.cs`**
- [x] **`Abstractions/IMediaStore.cs`**
- [x] **`Models/`** — `Job`, `JobResult`, `AnalysisRequest`, `AnalysisResult` (+ `FaceResult`), `IndexedFile` (includes `MediaType`), `JobStatus`, `ExternalPluginInfo` (includes `SupportedMediaTypes`)
- [x] **`Constants/Capabilities.cs`** — `Exif`, `Thumbnail`, `Embedding`, `Tags`, `Faces`, `Description`, `NsfwScore`, `AestheticScore`
- [x] **`Constants/MediaTypes.cs`** — `Image`, `Video`, `Audio`, `All` constants; `FromExtension(string)` helper; `IsSupported(string, IReadOnlyList<string>)` helper
- [x] **`Events/`** — `FileIndexedEvent`, `JobCompletedEvent`, `JobFailedEvent`, `PluginRegisteredEvent`

#### 2b — SQLite schema ✅

- [x] **`src/PiKoRe.Data/Migrations/SQLite/0001_initial_schema.sql`** — 5 tables + WAL mode.
- [x] **`src/PiKoRe.Data/Migrations/SQLite/0002_add_media_type_columns.sql`** — adds `media_type` to `file_index`; adds `supported_media_types` to `plugin_registry`.

#### 2c — PostgreSQL schema ✅

- [x] **`src/PiKoRe.Data/Migrations/PostgreSQL/0001_initial_schema.sql`** — 9 tables, pgvector extension, HNSW index.

#### 2d — DbUp wiring ✅

- [x] **`DatabaseMigrator.cs`** — SQL files embedded as assembly resources (see D-020). Signatures: `MigrateSqlite(string, ILogger)` and `MigratePostgres(string, ILogger)`. Throws on failure.
- [x] **`PiKoRe.Data.csproj`** — `<EmbeddedResource Include="Migrations/**/*.sql" />` added.
- [x] **`tests/PiKoRe.Data.Tests/DatabaseMigratorTests.cs`** — 2 tests: schema applied + idempotency.

---

## Phase 3 — Job Queue + Pipeline Engine ✅ COMPLETE

**Goal:** Working job queue backed by SQLite. `LocalSequentialRunner` executes jobs. MediatR events fire on completion. Background service drains the queue. DagEngine chains capabilities based on `pipeline_config` and plugin declarations.

**Actual outcome:** `dotnet build` 0 errors. `dotnet test` 4/4 passed (2 new Core pipeline tests + 2 existing Data tests). All model changes, `SqliteJobQueue`, and pipeline components created.

### Model changes (apply before implementing)

- [x] **`Models/Job.cs`** — add `FilePath` and `MediaType` fields. Both are populated via JOIN with `file_index` in `DequeueAsync`; no schema change needed (they live in `file_index`).

- [x] **`Models/JobResult.cs`** — add `FileId`, `Capability`, and `MediaType` fields (see D-026). `FileId` and `Capability` required by `DagEngine` to determine which capability completed for which file. `MediaType` required by `DagEngine` to check plugin compatibility without a second DB round-trip — the event fires before `PipelineWorker` calls `MarkCompletedAsync`, so the DB row is still `running` at handler time.

- [x] **`Abstractions/IJobQueue.cs`** — add three methods needed by `DagEngine`:
  - `Task<IReadOnlyList<string>> GetCompletedCapabilitiesForFileAsync(Guid fileId, CancellationToken ct)`
  - `Task<bool> JobExistsForFileAndCapabilityAsync(Guid fileId, string capability, CancellationToken ct)`
  - `Task<string?> GetPipelineConfigDagJsonAsync(CancellationToken ct)`

### Tasks

- [x] **`Data/SqliteJobQueue.cs`** — implements `IJobQueue` using Dapper + `Microsoft.Data.Sqlite`. Reads connection string from `IConfiguration["ConnectionStrings:SQLite"]`. Each method opens a new connection and executes `PRAGMA journal_mode=WAL`. Uses parameterised queries only. `DequeueAsync` uses `BEGIN IMMEDIATE` (raw SQL) for atomic select + update.
  - `EnqueueAsync` — INSERT into `job_queue` (FilePath/MediaType are NOT stored — populated at dequeue time via JOIN)
  - `DequeueAsync` — `BEGIN IMMEDIATE` → SELECT + JOIN `file_index` to populate `FilePath` and `MediaType` → UPDATE status to `running` → `COMMIT`
  - `MarkCompletedAsync` / `MarkFailedAsync` — UPDATE status + `updated_at` (+ `error`)
  - `GetCompletedCapabilitiesForFileAsync` — SELECT capability WHERE file\_id=@id AND status='completed'
  - `JobExistsForFileAndCapabilityAsync` — SELECT COUNT(\*) WHERE file\_id=@id AND capability=@cap AND status NOT IN ('failed')
  - `GetPipelineConfigDagJsonAsync` — SELECT dag\_json FROM pipeline\_config ORDER BY updated\_at DESC LIMIT 1

- [x] **`Pipeline/LocalSequentialRunner.cs`** — implements `IJobRunner`:
  - `SemaphoreSlim _gpuSlot = new(1,1)` — reserved; all Phase 3 jobs use CPU slots
  - `SemaphoreSlim _cpuSlots = new(N,N)` — N from `int.TryParse(config["Pipeline:MaxCpuSlots"], ...) ?? 4`
  - Resolves plugin via `IEnumerable<IInProcessPlugin>` — picks first whose `CapabilitiesProduced` contains `job.Capability` AND `SupportedMediaTypes` matches `job.MediaType` (use `MediaTypes.IsSupported`)
  - No plugin found → fail job with clear error message; publish `JobFailedEvent`; no silent swallow
  - Wraps `plugin.AnalyzeAsync` with Polly `ResiliencePipelineBuilder` retry (3 attempts, exponential backoff, 500ms base, jitter)
  - Success → publish `JobCompletedEvent`; exception after retries → publish `JobFailedEvent`
  - Structured log: `_logger.ForContext("job_id", ...).ForContext("capability", ...).ForContext("media_type", ...)`

- [x] **`Pipeline/PipelineWorker.cs`** — `BackgroundService`:
  - Polls `IJobQueue.DequeueAsync` in a loop; 100ms delay when queue is empty
  - Dispatches to `IJobRunner.RunAsync`; calls `MarkCompletedAsync` or `MarkFailedAsync` based on `JobResult.Success`
  - Structured log per job with `job_id` and `capability`

- [x] **`Pipeline/DagEngine.cs`** — `INotificationHandler<JobCompletedEvent>`:
  - Reads enabled capability list from `IJobQueue.GetPipelineConfigDagJsonAsync()` (JSON array of strings, see D-023); returns early if null
  - Adds `notification.Result.Capability` to the completed set before querying DB — guards against the ordering issue where `PipelineWorker` hasn't yet called `MarkCompletedAsync` when this handler runs
  - For each enabled capability not yet queued or completed for this file:
    1. Find the registered `IInProcessPlugin` that produces it and supports `notification.Result.MediaType` (from `JobResult` — see D-026)
    2. Check all of that plugin's `RequiredCapabilities` are in the completed set (via `GetCompletedCapabilitiesForFileAsync`)
    3. If unblocked and no duplicate (via `JobExistsForFileAndCapabilityAsync`) → `EnqueueAsync`
  - Structured log with `file_id`, `completed_capability`, `unblocked_capabilities`

- [x] **Test: `PiKoRe.Core.Tests/Pipeline/LocalSequentialRunnerTests.cs`**:
  - `RunAsync_PluginFound_PublishesJobCompletedEvent` — NSubstitute stub plugin returns fixed `AnalysisResult`; assert `JobCompletedEvent` published and `result.Success == true`
  - `RunAsync_NoPlugin_PublishesJobFailedEvent` — no plugins registered; assert `JobFailedEvent` published and `result.Success == false`

---

## Phase 4 — Plugin Host + Debug Endpoint ✅ COMPLETE

**Goal:** Core exposes HTTP endpoints that plugins call to register. Debug endpoint at `:7701` returns live system state.

**Done when:** A manual `curl` to `:7700/api/plugins/register` with a JSON payload adds the plugin to the registry. `curl :7701/debug/plugins` returns it.

**Actual outcome:** `dotnet build` 0 errors. `dotnet test` 4/4 passed. `PiKoRe.Host` starts, SQLite migration runs on startup, both ports live.

### Deviations from original plan
- `Microsoft.Extensions.Http.Polly` was NOT added (deprecated in Polly v8; not yet needed in Phase 4 — no outbound plugin HTTP calls made by core)
- Plugin project refs (`PiKoRe.Plugins.Exif`, `PiKoRe.Plugins.Thumbnails`) NOT added to Host yet — those projects are still empty stubs. Added in Phase 6 when implementations exist.
- `<AllowMissingPrunePackageData>true</AllowMissingPrunePackageData>` added to csproj — SDK 10.0.104 on dev machine lacks the AspNetCore prune manifest (see DISCOVERIES.md).
- PostgreSQL migration wrapped in try/catch — host starts in degraded mode if postgres is unavailable, rather than crashing. Useful for iterative dev.
- `GET /debug/files/{id}` deferred to Phase 5 (needs `IFileIndexStore` + `IMediaStore` implementations).
- `POST /debug/jobs/{id}/retry` deferred to Phase 5 (needs job lookup by ID). Currently returns 501.
- `IJobQueue.GetJobsByStatusAsync(JobStatus, int, CancellationToken)` added to the interface and implemented in `SqliteJobQueue` — needed by debug endpoints.

### Tasks (all complete)

- [x] **`IJobQueue.GetJobsByStatusAsync`** — new method; `SqliteJobQueue` implementation uses LEFT JOIN on `file_index`; `JobRow.FilePath/MediaType` changed to nullable
- [x] **`SqlitePluginRegistry.cs`** in `PiKoRe.Data` — implements `IPluginRegistry` (Dapper + SQLite, list fields as JSON columns)
- [x] **`PiKoRe.Host` project** — `Microsoft.NET.Sdk.Web`, net10.0, refs Core + Data only
- [x] **`Program.cs`** — Serilog (console + file + Seq), MediatR (Core + Host), all DI singletons, two-port Kestrel, SQLite migration + graceful postgres migration
- [x] **`Endpoints/PluginEndpoints.cs`** — `POST /api/plugins/register`, `POST /api/jobs/{jobId}/progress`
- [x] **`Endpoints/DebugEndpoints.cs`** — all debug GET routes + ping; `/files/{id}` and `/retry` stubbed
- [x] **`PiKoRe.slnx`** updated with Host + Mcp

---

## Phase 4.5 — MCP Development Server ✅ COMPLETE

**Goal:** LLM agents (Claude Code) can query the live PiKoRe system state via MCP tools without running manual curl commands.

**Actual outcome:** `PiKoRe.Mcp` project added. Hand-rolled JSON-RPC 2.0 over stdio (~150 lines). `.mcp.json` updated with `pikore` entry. (D-029)

### Tasks (all complete)

- [x] **`PiKoRe.Mcp` project** — `Microsoft.NET.Sdk` console app, net10.0, no project references, no external MCP SDK
- [x] **`McpServer.cs`** — JSON-RPC 2.0 dispatcher: `initialize`, `tools/list`, `tools/call`, `resources/list`
- [x] **8 MCP tools** — all proxy to `:7701` debug HTTP: `list_plugins`, `list_running_jobs`, `list_queued_jobs`, `list_failed_jobs`, `get_pipeline_dag`, `get_file_analysis`, `retry_job`, `ping_plugin`
- [x] **Graceful degradation** — returns `"host unavailable"` text (not an exception) when `:7701` is unreachable
- [x] **`.mcp.json`** — `pikore` entry added; `PIKORE_DEBUG_URL` env var configures target (default `http://localhost:7701`)

**To use:** Start the Host first (`dotnet run --project src/PiKoRe.Host`), then Claude Code MCP tools become live. No Host = graceful "unavailable" messages.

---

## Phase 5 — File Scanner + Indexing ✅ COMPLETE

**Goal:** Given configured library paths, core recursively scans for image, video, and audio files, computes SHA-256 hashes, writes to SQLite `file_index` with correct `media_type`, and publishes `FileIndexedEvent`.

**Actual outcome:** `dotnet build` 0 errors. `dotnet test` 8/8 passing (4 new scanner tests + 4 existing). All pre-requisites and main tasks complete.

### Deviations from original plan
- `IJobQueue.GetByIdAsync` added (not originally planned) — required by `/debug/jobs/{id}/retry` to look up jobs by ID. `JobRow` gained a nullable `Status?` field.
- Library path configuration deferred to Phase 6 — `FileScanner` takes `libraryPath` as a parameter; config wiring + scan trigger added when first plugins exist.
- `/debug/files/{id}` returns SQLite identity data only — `IMediaStore` (PostgreSQL) not yet implemented; Phase 6 will extend this endpoint.

### Tasks (all complete)

- [x] **`Abstractions/IFileIndexStore.cs`** (Core) — pre-existing from Phase 4 cleanup
- [x] **`IJobQueue.GetByIdAsync`** — added to interface + implemented in `SqliteJobQueue`
- [x] **`Data/SqliteFileIndexStore.cs`** — Dapper + WAL, `GetByPathAsync` / `GetByIdAsync` / `UpsertAsync` (ON CONFLICT(id) DO UPDATE)
- [x] **Register** `IFileIndexStore → SqliteFileIndexStore` in `PiKoRe.Host/Program.cs`
- [x] **`GET /debug/files/{id}`** — returns `IndexedFile` from SQLite; 404 if not found
- [x] **`POST /debug/jobs/{id}/retry`** — guards `Status == Failed`, enqueues new job, returns `{ retryJobId }`
- [x] **`FileScanner/FileScanner.cs`** — all extensions, mtime+size skip-if-unchanged, SHA-256, `WatchAsync` via Channel + FileSystemWatcher, per-file error isolation
- [x] **`Pipeline/FileIndexedHandler.cs`** — enqueues root capabilities matching file's `MediaType`; skips duplicates
- [x] **`FileScannerTests.cs`** — 4 tests: all media types, skip unchanged, re-index changed (Id preserved), ignore unsupported extensions

---

## Phase 6 — In-Process Plugins: Exif + Thumbnail ✅ COMPLETE

**Goal:** `PiKoRe.Plugins.Exif` extracts metadata from images, videos, and audio. `PiKoRe.Plugins.Thumbnails` generates previews for images and videos (audio gets no thumbnail in MVP).

**Actual outcome:** `dotnet build` 0 errors. `dotnet test` 13/13 passing (6 Core + 5 Plugins + 2 Data).

### Deviations from original plan
- `PostgresMediaStore` and `NullMediaStore` added as pre-requisites (not in original plan). `PostgresMediaStore` fully implements `IMediaStore` for Phase 6 operations; `NullMediaStore` is a no-op fallback for degraded mode when postgres is unavailable at startup. (D-031, D-032.)
- `UpsertEmbeddingAsync` / `SearchByEmbeddingAsync` are `NotImplementedException` stubs in `PostgresMediaStore` — deferred to Phase 8 (requires `Pgvector.Npgsql` + `NpgsqlDataSource` refactor). (D-033.)
- `LibraryScannerService` (background service wiring `FileScanner` to Host) added as pre-requisite. Reads `LibraryPaths` array from `appsettings.json`; logs Warning and does nothing if empty.
- `IMediaStore` registered in Host DI via a factory closure over `postgresAvailable: bool`. Flag is set post-Build after migration succeeds. Singleton is lazy so the right implementation is selected. (D-032.)
- Video thumbnail test is a compile-time stub — skips gracefully at runtime if ffmpeg not on PATH. Real video fixture deferred until ffmpeg availability strategy is decided.
- MP3 test replaced with WAV (minimal 44-byte RIFF header) — simpler to construct programmatically; validates that ExifPlugin handles audio without throwing.
- `ThumbnailPlugin` detects image vs. video via `Path.GetExtension`, not a `MediaType` field on `AnalysisRequest`. (D-034.)

### Tasks (all complete)

- [x] **`PostgresMediaStore.cs`** — Dapper + Npgsql, Phase 6 ops only; embedding stubs for Phase 8
- [x] **`NullMediaStore.cs`** — no-op degraded-mode fallback
- [x] **`ExifPlugin.cs`** — `MetadataExtractor.ImageMetadataReader`; writes `"{directory.Name}.{tag.Name}"` keys; all media types
- [x] **`ThumbnailPlugin.cs`** — `ImageSharp` (images) + `FFMpegCore` (video frame at 1s, temp file, then resize); `Thumbnails:Directory` config key
- [x] **`LibraryScannerService.cs`** — `BackgroundService`; `ScanAsync` + `WatchAsync` per path
- [x] **Host wiring** — plugin project refs in csproj, `IFileScanner`, `IInProcessPlugin` × 2, `IMediaStore` factory, `LibraryScannerService` registered
- [x] **`/debug/files/{id}`** extended — returns `{ identity, analysis }` (SQLite + PostgreSQL stitched)
- [x] **`tests/PiKoRe.Plugins.Tests/`** — 5 tests: JPEG exif, WAV audio no-throw, JPEG thumbnail file exists, thumbnail ≤ 256px, ffmpeg no-op stub

---

## Phase 7 — Avalonia UI Skeleton

**Goal:** App window shows a virtual scrolling grid of thumbnails. No search yet.

**Done when:** Launching the app with photos already indexed shows thumbnails in a responsive grid without jank or crashes.

### Tasks

- [ ] **`App.axaml`** layout:
  - `DockPanel` root
  - Left: `NavigationPanel` (200px) — static items: All, By Date, By Tag, Settings (no behaviour in MVP)
  - Center: `VirtualScrollGrid`

- [ ] **`ViewModels/MainViewModel.cs`** — `INotifyPropertyChanged`. `ObservableCollection<ThumbnailItem>`. Loads first 200 thumbnails on startup; loads 20 more on scroll.

- [ ] **`ThumbnailItem.cs`** — `FileId`, `ThumbnailPath`, `FileName`, `MediaType`. Image decode on background thread.

- [ ] **`Controls/ThumbnailGrid.axaml`** — `ItemsRepeater` with `UniformGridLayout`. Each cell: `Image` bound to `ThumbnailPath`, 256×256, `Stretch.UniformToFill`. Video and audio items show a media-type overlay icon (simple visual distinction, no playback in MVP).

- [ ] **App wiring**: `Program.cs` builds `IHost` with all services registered. DI in `App.axaml.cs`.

---

## Phase 8 — CLIP Python Service + C# Adapter Plugin

**Goal:** `plugins/clip-embedder/` is a FastAPI service computing 512-dim CLIP embeddings for images. A C# adapter wraps it as `IInProcessPlugin`. Core sees only `IInProcessPlugin`.

**Done when:** Python service running, adapter registered in DI, pipeline processes one image job, `/debug/files/{id}` shows an embedding row. Audio and video-only files are correctly skipped (no embedding job enqueued).

### Tasks

- [ ] **`src/PiKoRe.Plugins.ClipAdapter/ClipAdapterPlugin.cs`** — implements `IInProcessPlugin`:
  - `CapabilitiesProduced`: `[Capabilities.Embedding]`
  - `RequiredCapabilities`: `[Capabilities.Thumbnail]`
  - `SupportedMediaTypes`: `[MediaTypes.Image]` — CLIP is a visual model; video frames not supported in MVP
  - Reads endpoint from `IConfiguration["Plugins:ClipEmbedder:Endpoint"]` (default `http://localhost:5001`)
  - Calls `POST /analyze` on the Python service via `IHttpClientFactory` with Polly retry
  - Writes embedding to PostgreSQL via `IMediaStore`

- [ ] **`plugins/clip-embedder/plugin.json`**:
  ```json
  {
    "name": "clip-embedder",
    "version": "1.0.0",
    "capabilities_produced": ["embedding"],
    "requires_capabilities": ["thumbnail"],
    "supported_media_types": ["image/*"],
    "endpoint": "http://localhost:5001",
    "gpu_memory_mb": 800,
    "startup_command": null
  }
  ```

- [ ] **`plugins/clip-embedder/plugin.py`** — FastAPI app:
  - `GET /health` — `{"status":"ok"}`
  - `POST /analyze` — receives `AnalysisRequest` JSON, loads image from `preview_path`, runs CLIP, returns `float[]`
  - `POST /embed-text` — encodes a text query string with CLIP, returns `float[]` (needed by Phase 9 search)
  - On startup: `POST http://localhost:7700/api/plugins/register` with manifest (retry with backoff)
  - Structured logging with `job_id`, `file_id`

- [ ] **`plugins/clip-embedder/requirements.txt`** and **`install.sh`** as originally planned.

- [ ] **Enable `"embedding"` in `pipeline_config`** — document in the quickstart that the user must add `"embedding"` to the enabled list after installing the CLIP plugin (see D-023).

---

## Phase 9 — Text Search

**Goal:** Search bar sends a CLIP text query; backend embeds it and returns top-20 visually matching images via pgvector ANN.

**Note:** Embedding-based search returns **image results only** in MVP — only images have CLIP embeddings. Audio and video files appear in the grid but not in embedding search results. A future phase may add audio transcription search and video keyframe embedding.

**Done when:** Typing "sunset beach" returns relevant photos within 1 second.

### Tasks

- [ ] **`IMediaStore.SearchByEmbeddingAsync`** — implement in `PostgresMediaStore.cs` (returns `IReadOnlyList<Guid>` — file IDs only, see D-027):
  ```sql
  SELECT file_id FROM embeddings ORDER BY vector <=> @queryVector LIMIT @limit
  ```

- [ ] **Text-to-embedding**: call `POST /embed-text` on the CLIP plugin via `IHttpClientFactory`. Add endpoint to Phase 8 plugin (same model, text encoder path).

- [ ] **`MainViewModel.SearchCommand`** — flow:
  1. Call CLIP `POST /embed-text` → `float[]` query vector
  2. Call `IMediaStore.SearchByEmbeddingAsync(vector, 20)` → `IReadOnlyList<Guid>` file IDs
  3. For each ID call `IFileIndexStore.GetByIdAsync` → `IndexedFile` (to get path + media_type for ThumbnailItem)
  4. Update `ObservableCollection<ThumbnailItem>`

- [ ] **Search bar in UI**: `TextBox` + search button in top bar. Bound to `SearchCommand`. Results show only items with embeddings; if no results, display "No matching images found" (not an error).

---

## Phase 10 — MVP Polish + Integration Test

**Goal:** End-to-end: configure folder → scan → thumbnails appear → CLIP runs → text search returns results. All phases working together across image, video, and audio files.

**Done when:** Fresh machine setup achieves the MVP steps in `docs/architecture.md §MVP`.

### Tasks

- [ ] **`appsettings.json`** with sane defaults: DB connection strings, port numbers, library paths placeholder, `Pipeline:MaxCpuSlots`, `Pipeline:EnabledCapabilities` (initial value: `["exif","thumbnail"]`).
- [ ] **README.md** quick-start: prerequisites, `docker compose up -d`, `install.sh` for each plugin, `dotnet run`.
- [ ] **Logging verification**: confirm Seq at `:8081` receives structured events with `file_id`, `plugin_name`, `job_id`, `media_type` context.
- [ ] **Media type coverage test**: scan a folder with 1 JPEG + 1 MP4 + 1 MP3. Assert:
  - JPEG: exif ✓, thumbnail ✓, embedding ✓ (after CLIP installed)
  - MP4: exif ✓, thumbnail ✓, embedding ✗ (not queued — CLIP is image-only)
  - MP3: exif ✓, thumbnail ✗ (not queued — ThumbnailPlugin declares `[image/*, video/*]`), embedding ✗
- [ ] **Error recovery test**: kill CLIP plugin mid-job. Verify job marked `Failed`. Retry via `/debug/jobs/retry`. No crash in core.
- [ ] **Idempotency test**: scan same folder twice. No duplicate `file_index` rows, no duplicate jobs.
- [ ] **Performance baseline**: 100-photo folder. Time from scan-start to all thumbnails visible. Target: < 60 seconds on dev machine.

---

## Notes for agents

- Always check CURRENT_STATE.md before starting. The plan above may be ahead of or behind actual state.
- Never modify files in `src/PiKoRe.Data/Migrations/` once committed — only add new numbered files.
- Never add `new HttpClient()` — use `IHttpClientFactory`.
- Never use `.Result` or `.Wait()` — async all the way down.
- Every async method touching I/O takes `CancellationToken ct` as last parameter.
- No `Console.WriteLine` in production code — use `Serilog`.
- After completing any phase, update CURRENT_STATE.md and append any new decisions to DECISIONS.md.
- **D-021**: Core never makes outbound HTTP calls for plugin dispatch. External services are wrapped by a C# adapter plugin.
- **D-022**: `IExternalPlugin` interface does not exist. Use `ExternalPluginInfo` record.
- **D-023**: `pipeline_config.dag_json` is a flat JSON array of enabled capability names. Graph topology comes from plugin declarations. New plugins are not auto-added.
- **D-024**: `IPlugin.SupportedMediaTypes` is the single source of truth for file-type filtering. Use `MediaTypes.IsSupported(fileMediaType, plugin.SupportedMediaTypes)`. Never filter by file type inside plugin logic — return a clean `AnalysisResult` or let the DagEngine skip the job before it is even enqueued.
- **D-025**: Audio files are first-class citizens. Scanner supports `.mp3`, `.flac`, `.wav`, `.aac`, `.m4a`, `.ogg`, `.opus`, `.wma`. Audio-specific analysis capabilities (transcription, fingerprinting) are post-MVP.
- **D-026**: `JobResult` carries `FileId`, `Capability`, and `MediaType`. `MediaType` is included so `DagEngine` can check plugin compatibility without a second DB query — the event fires while the job row is still `running` (before `PipelineWorker` calls `MarkCompletedAsync`), so querying the DB for media type would require an extra `IMediaStore` or file-index query. `LocalSequentialRunner` populates all three from the `Job` it just executed.
- **D-027**: `IMediaStore` is PostgreSQL-only. `GetByIdAsync` removed; replaced with `GetFileDetailsAsync → FileAnalysisDetails?`. `SearchByEmbeddingAsync` returns `IReadOnlyList<Guid>` (file IDs only). `IndexedFile` must never appear on a PostgreSQL interface. The debug endpoint `/debug/files/{id}` calls both `IFileIndexStore.GetByIdAsync` (SQLite, for identity) and `IMediaStore.GetFileDetailsAsync` (PostgreSQL, for analysis data) and stitches them into a response DTO.
- **D-028**: `IFileIndexStore` (Core) + `SqliteFileIndexStore` (Data) own all SQLite `file_index` operations. Methods: `GetByPathAsync`, `GetByIdAsync`, `UpsertAsync`. `FileScanner` depends on `IFileIndexStore`, not `IJobQueue`. Defined in Phase 5 pre-req.
- **D-030**: `IJobQueue.GetByIdAsync(Guid, CancellationToken)` added in Phase 5 for the retry endpoint. `JobRow` has a nullable `Status?` field — `GetByIdAsync` selects and reads it; `GetJobsByStatusAsync` omits it from SELECT and Dapper leaves it null (the caller uses the passed-in `status` parameter instead).
- **Job constructor note**: When constructing `Job` objects to pass to `EnqueueAsync`, always pass `null` for `FilePath` and `null` for `MediaType`. These are transient fields populated at dequeue time via JOIN with `file_index`; they are never written to `job_queue`.
