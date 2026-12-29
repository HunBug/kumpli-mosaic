# PiKoRe — Discoveries

*Use this file to document non-obvious findings about the codebase, infrastructure, or domain. Primarily written by AI agent sessions for future sessions. Updated as the codebase grows.*

*Format: finding, which session/date discovered it, why it matters.*

---

## Architecture & structure

- **`AnalysisResult` has a companion `FaceResult` record**: `AnalysisResult.Faces` is `IReadOnlyList<FaceResult>?`, not a raw list of strings. `FaceResult` holds `BboxJson` and `Embedding`. Both are defined in `src/PiKoRe.Core/Models/AnalysisResult.cs`. The original plan listed `Faces` as a collection but didn't specify the element type — `FaceResult` was the natural choice to carry both bounding box and embedding per face. *Discovered: 2026-05 (Phase 2).*

- **`IUpgradeLog` adapter lives inside `DatabaseMigrator` as a private nested class**: `DatabaseMigrator.MicrosoftLogAdapter` bridges `Microsoft.Extensions.Logging.ILogger` to DbUp's `IUpgradeLog`. Both `MigrateSqlite` and `MigratePostgres` accept an `ILogger` parameter. When calling from tests, use `NullLogger.Instance`. *Discovered: 2026-05 (Phase 2).*

- **DbUp script filtering uses embedded resource names**: Scripts are selected by `name.Contains(".SQLite.")` and `name.Contains(".PostgreSQL.")`. The embedded resource names are generated from the folder path (`PiKoRe.Data.Migrations.SQLite.0001_initial_schema.sql`). New migration files must go in the same folder structure to be picked up automatically. *Discovered: 2026-05 (Phase 2).*

---

## Database

- **SQLite schema uses TEXT for all IDs and timestamps**: All GUIDs are stored as `TEXT` (not BLOB) and all timestamps as ISO-8601 `TEXT`. This matches `DateTimeOffset.ToString("O")` round-trip and is the simplest portable choice for SQLite. When mapping back to C# in `SqliteJobQueue`, parse with `Guid.Parse` and `DateTimeOffset.Parse`. *Discovered: 2026-05 (Phase 2).*

- **PostgreSQL schema: `embeddings.vector` is `vector(512)` fixed dimension**: The HNSW index `idx_embeddings_vector` uses `vector_cosine_ops`. ANN queries must use the `<=>` cosine distance operator. If a future plugin produces embeddings of a different dimension (e.g. 768 from a CLIP-L variant), the `model_id` column disambiguates rows but the `vector(512)` column type will reject them — a new migration adding a second embeddings table or changing the column type would be needed. *Discovered: 2026-05 (Phase 2).*

- **`MigratePostgres` calls `EnsureDatabase.For.PostgresqlDatabase` before running scripts**: This creates the database if it does not exist. `MigrateSqlite` does not call the equivalent — SQLite creates the file automatically on first connection. *Discovered: 2026-05 (Phase 2).*

---

## Plugin protocol

- **`IMediaStore` must not return SQLite models**: `IMediaStore` is the PostgreSQL interface. Returning `IndexedFile` (a SQLite `file_index` record) from it is a leaky abstraction. File-identity data (`path`, `hash`, `mtime`, `media_type`) lives exclusively in SQLite and must be accessed via `IFileIndexStore`. Analysis data (metadata, tags, thumbnails, embeddings, descriptions) lives in PostgreSQL and is accessed via `IMediaStore`. The debug endpoint `/debug/files/{id}` calls both stores and stitches the results. *Discovered: 2026-05 (pre-Phase-4 review, D-027).*

- **`SearchByEmbeddingAsync` must return file IDs, not `IndexedFile` records**: The pgvector ANN query only knows about `file_id` values in the `embeddings` table. Resolving those to `IndexedFile` records (which are in SQLite) would require the PostgreSQL store to cross-query SQLite — a layer violation. The method returns `IReadOnlyList<Guid>` and the caller resolves IDs via `IFileIndexStore`. *Discovered: 2026-05 (pre-Phase-4 review, D-027).*

- **`FileScanner` needs `IFileIndexStore`, not `IJobQueue`**: The scanner must query `file_index` (for skip-if-unchanged) and insert new rows. `IJobQueue` owns jobs, not files. Without a dedicated `IFileIndexStore` interface, the scanner would have to take a raw SQLite connection or expand `IJobQueue` — both are wrong. `IFileIndexStore` (Core) + `SqliteFileIndexStore` (Data) follow the same pattern as `IJobQueue`/`SqliteJobQueue`. *Discovered: 2026-05 (pre-Phase-4 review, D-028).*

---

## External dependencies / quirks

- **Avalonia 11.1.0 → Tmds.DBus.Protocol 0.16.0 (NU1903 high-severity vuln)**: `Tmds.DBus.Protocol` 0.16.0 is a transitive dependency pulled in by Avalonia 11.1.0. It carries a known high-severity vulnerability ([GHSA-xrw6-gwf8-vvr9](https://github.com/advisories/GHSA-xrw6-gwf8-vvr9)). This cannot be resolved by us directly — it requires Avalonia to update its own dependency. The NU1903 warning appears on every build. Monitor Avalonia releases for a fix. *Discovered: 2026-05 (Phase 1).*

- **`dotnet new sln` in .NET 10 SDK creates `.slnx`**: The new XML-based solution format (`.slnx`) is the default when creating solutions with the .NET 10 SDK. This is a breaking change from the classic `.sln` format but is transparent to the `dotnet` CLI. Older versions of some IDEs may not support it — check IDE compatibility before onboarding team members. *Discovered: 2026-05 (Phase 1).*

- **`avalonia.app` template defaults to `net8.0`**: Despite using the .NET 10 SDK, the `Avalonia.Templates` 11.1.0 package defaults the new project to `net8.0`. TFM must be manually corrected in `PiKoRe.UI/PiKoRe.UI.csproj` after creation. *Discovered: 2026-05 (Phase 1).*

- **DbUp-SQLite pulls in `Microsoft.Data.Sqlite.Core 9.0.x` as a transitive dep**: DbUp-SQLite 6.0.4 pins `Microsoft.Data.Sqlite.Core` to 9.0.10 while we also have `Microsoft.Data.Sqlite` 10.0.7 directly referenced. MSBuild resolves this without error (picks the highest compatible version), but it is worth watching for runtime conflicts. *Discovered: 2026-05 (Phase 1).*

---

## Host & infrastructure

- **`AllowMissingPrunePackageData` required on this machine for `Microsoft.NET.Sdk.Web`**: SDK 10.0.104 on the dev machine lacks the AspNetCore framework prune manifest, causing `NETSDK1226` at restore time. Fix: add `<AllowMissingPrunePackageData>true</AllowMissingPrunePackageData>` to the Host csproj. The runtime (`Microsoft.AspNetCore.App 10.0.4`) is installed and works fine at runtime — this is a tooling metadata gap only. Remove the property if a future SDK update resolves it. *Discovered: 2026-05 (Phase 4).*

- **`Serilog.ILogger` is automatically registered in DI by `UseSerilog`**: Calling `builder.Host.UseSerilog((ctx, lc) => ...)` registers `Serilog.ILogger` as a DI singleton automatically — no separate `AddSingleton<Serilog.ILogger>(Log.Logger)` needed. Both `SqliteJobQueue` and `SqlitePluginRegistry` take `Serilog.ILogger` as a constructor parameter and are resolved correctly from DI. *Discovered: 2026-05 (Phase 4).*

- **PostgreSQL migration in Host wrapped in try/catch for graceful degradation**: `DatabaseMigrator.MigratePostgres` throws if postgres is unreachable. In `Program.cs`, this is caught and logged as a Warning so the host starts in a degraded-but-functional state (SQLite + HTTP API work; analysis data is unavailable). This avoids requiring postgres to be running just to iterate on the plugin registration flow. *Discovered: 2026-05 (Phase 4).*

- **`.mcp.json` at project root was pre-populated with other servers**: The file already contained `memory`, `github`, `postgres`, `sqlite`, and `fetch` MCP server entries. The `pikore` entry was appended. Any future MCP additions must extend this file, not overwrite it. *Discovered: 2026-05 (Phase 4.5).*

- **MCP stdio transport: one compact JSON object per line**: The MCP JSON-RPC protocol over stdio sends exactly one JSON object per line (NDJSON). Multi-line pretty-printed JSON in intermediate strings must be compacted before writing to stdout. Use `JsonObject.ToJsonString()` (which is compact by default) rather than `JsonSerializer.Serialize(..., new JsonSerializerOptions { WriteIndented = true })`. *Discovered: 2026-05 (Phase 4.5).*

---

## File scanning & I/O

- **`SHA256.HashDataAsync(Stream, CancellationToken)` is the right async hash API in .NET 6+**: No need to manually create a `SHA256` instance. The static method returns `ValueTask<byte[]>` and is fully async. Convert the result to a lowercase hex string with `Convert.ToHexString(bytes).ToLowerInvariant()`. Available in `System.Security.Cryptography` — no extra package needed. *Discovered: 2026-05 (Phase 5).*

- **`FileSystemWatcher` → `IAsyncEnumerable` via `Channel` bridge**: `FileSystemWatcher` raises events on a thread-pool thread via synchronous callbacks. Bridge to async code using `Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true })`. Call `channel.Writer.TryWrite(path)` from the event handlers; `await foreach` over `channel.Reader.ReadAllAsync(ct)` on the consumer side. Register `ct.Register(() => channel.Writer.Complete())` so cancellation closes the channel and the `ReadAllAsync` loop exits cleanly. *Discovered: 2026-05 (Phase 5).*

- **`FileInfo.LastWriteTimeUtc` → `DateTimeOffset`: always specify the offset explicitly**: Use `new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)` rather than `new DateTimeOffset(info.LastWriteTimeUtc)`. Both produce offset `+00:00` when `Kind == Utc`, but the explicit form makes the intent clear and is safe on all platforms. Matters for the mtime equality check in `FileScanner.IndexFileAsync`. *Discovered: 2026-05 (Phase 5).*

- **`JobRow.Status` is nullable because `GetJobsByStatusAsync` does not SELECT it**: `SqliteJobQueue` has two query paths that map to `JobRow`. `GetJobsByStatusAsync` passes `status` as a parameter and omits `j.status` from the SELECT; Dapper sets `Status = null` for those rows. `GetByIdAsync` selects `j.status AS Status` and reads it with `Enum.Parse<JobStatus>(row.Status!, ignoreCase: true)`. The field must be `string?` to satisfy Dapper for both paths. *Discovered: 2026-05 (Phase 5).*

---

## Plugins & media processing

- **MetadataExtractor `ImageMetadataReader.ReadMetadata` is synchronous but safe to call inline**: The method reads the file synchronously. For the ExifPlugin in-process context this is fine — no extra `Task.Run` needed. Returns an `IEnumerable<Directory>`; each `Directory` has a `Tags` collection. Skip tags where `tag.Description` is null or whitespace. Key format used in PiKoRe: `$"{directory.Name}.{tag.Name}"`. *Discovered: 2026-05 (Phase 6).*

- **ImageSharp async API**: Use `Image.LoadAsync(path, ct)` and `image.SaveAsJpegAsync(path, ct)` for async I/O. Apply transforms via `image.Mutate(ctx => ctx.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(256, 256) }))` before saving. `ResizeMode.Max` shrinks to fit within the bounding box while preserving aspect ratio — correct for thumbnails. *Discovered: 2026-05 (Phase 6).*

- **FFMpegCore frame extraction pattern**: Extract a video frame by chaining `FFMpegArguments.FromFileInput(path, verifyExists: true, o => o.Seek(TimeSpan.FromSeconds(1))).OutputToFile(tempPath, overwrite: true, o => o.WithFrameOutputCount(1)).ProcessAsynchronously(throwOnError: true)`. Always write to a temp file first, then load + resize with ImageSharp for consistent JPEG quality. Clean up the temp file in a `finally` block. If the seek position exceeds the video duration, ffmpeg will fail — `throwOnError: true` propagates this as an exception, which Polly retries. *Discovered: 2026-05 (Phase 6).*

- **`ThumbnailPlugin` identifies video vs. image via file extension, not `AnalysisRequest`**: `AnalysisRequest` does not carry `MediaType`. The plugin checks `Path.GetExtension(request.FilePath)` against its own `VideoExtensions` set. This is safe because `FileScanner` and `DagEngine` already enforce that only `image/*` and `video/*` files reach this plugin. (D-034.) *Discovered: 2026-05 (Phase 6).*

---

## Gotchas and surprises

- **`Serilog.ILogger` vs `Microsoft.Extensions.Logging.ILogger` ambiguity in Host**: `PiKoRe.Host` uses `Microsoft.NET.Sdk.Web` which pulls in `Microsoft.Extensions.Logging` via ASP.NET Core. Any Host-project file that uses bare `ILogger` in a constructor or field gets a CS0104 ambiguity error. Always qualify as `Serilog.ILogger` in Host files. Plugin projects (`PiKoRe.Plugins.*`) use plain `Microsoft.NET.Sdk` and don't have this collision. *Discovered: 2026-05 (Phase 6).*

- **`NpgsqlConnection` + Dapper needs no pgvector registration for standard SQL types**: `PostgresMediaStore` works with bare `new NpgsqlConnection(connStr)` for all Phase 6 operations (TEXT, UUID, REAL, TIMESTAMPTZ). pgvector's `vector` type requires `NpgsqlDataSourceBuilder.UseVector()` which means switching from `NpgsqlConnection` to `NpgsqlDataSource`. This refactor is deferred to Phase 8 — do not attempt `UpsertEmbeddingAsync` without it. (D-033.) *Discovered: 2026-05 (Phase 6).*

- **Npgsql maps `Guid` to `uuid` natively — no `.ToString()` needed**: Unlike SQLite (which stores GUIDs as TEXT), Npgsql maps `Guid` to the PostgreSQL `uuid` type transparently in Dapper. Do not call `.ToString()` on GUIDs passed as Dapper parameters in `PostgresMediaStore`. *Discovered: 2026-05 (Phase 6).*

- **`IConfiguration` indexer is mockable with NSubstitute**: `config["SomeKey"].Returns("value")` works for the `string? this[string key]` indexer on `IConfiguration`. Use this in tests instead of pulling in a real `ConfigurationBuilder` + memory provider. Sufficient for simple single-key lookups like `config["Thumbnails:Directory"]`. *Discovered: 2026-05 (Phase 6).*

- **DbUp 6.x changed `IUpgradeLog`**: The old interface had `WriteError/WriteInformation/WriteWarning`. DbUp 6.x replaced these with `LogTrace/LogDebug/LogInformation/LogWarning/LogError(string)/LogError(Exception, string)`. Any `IUpgradeLog` adapter written for DbUp 5.x will not compile. *Discovered: 2026-05 (Phase 2).*

- **DbUp-SQLite extension method is `SqliteDatabase` (lowercase 'q')**: The method on `SupportedDatabases` is `SqliteDatabase`, not `SQLiteDatabase`. *Discovered: 2026-05 (Phase 2).*

- **Testcontainers 4.x `PostgreSqlBuilder` parameterless constructor is obsolete**: Pass the image string directly to the constructor (`new PostgreSqlBuilder("pgvector/pgvector:pg16")`) instead of chaining `.WithImage(...)`. The old form still compiles but emits a CS0618 warning. *Discovered: 2026-05 (Phase 2).*

- **Testcontainers PostgreSQL integration test requires `pgvector/pgvector:pg16` image**: The standard `postgres:latest` image does not ship the `vector` extension. Any test that runs the PostgreSQL migration (which calls `CREATE EXTENSION IF NOT EXISTS vector`) must use the pgvector image. *Discovered: 2026-05 (Phase 2).*

---

*This file grows as development progresses. When a session discovers something non-obvious — a library quirk, a performance characteristic, an undocumented behavior — write it here so it is not rediscovered.*
