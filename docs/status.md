# Status

Updated at the end of every session. The first thing to read at the start of the next one.

## Now

Code exists and is tested (2026-12-29): **81 tests, all pass** (`scripts/dev test`).

| Task | State |
|---|---|
| 1.1 Skeleton | Done |
| 1.2 Scan | Done. Tried on the real `kumplisagok/2004`: 1,020 files (928 photos, 71 videos), no failures |
| 1.3 Thumbnails and the grid | Built and tested. **Left: Boo looks at the real sample in the app** (below) |
| 2.1 Runs, queue, worker, stand-in tool | Done |
| 3.1 Persons and facts | Done (ahead of order, see `plan.md`) |
| 4.1 Scoring | Only the rule for boxes in `Mosaic.Core`, with tests |

## Next

1. **Boo: look at the 2004 sample** to close task 1.3. The development database already holds the scan and a sample
   called `2004`:

   ```
   scripts/dev server      # needs src/Mosaic.Server/appsettings.Local.json with the kumplisagok root (it is there on the laptop)
   scripts/dev desktop     # in a second terminal; pick the sample "2004"
   ```

   Is scrolling smooth? Is the first load of thumbnails bearable over the network mount? Write the answer here.
2. **Task 2.2**: InsightFace as the first real tool (`tools/insightface/`, own `uv` environment, CPU on the laptop).
   It will need what the draft tool contract leaves open: embeddings, and the GPU memory check in the worker.
3. **Task 2.3**: the Runs and Results places in the desktop app, with live updates (SSE is not built yet).

## What exists

- `Mosaic.Server`: `/health`, `/roots`, `/scans`, `/assets/{id}` (+ `/image?size=thumb|view|work`, `/original`,
  `/facts`), `/samples`, `/runners`, `/tools`, `/runs` (+ `stop`, `resume`, `retry-failed`, `items`, `findings`),
  `/work/lease`, `/work/result`, `/persons`, `/facts` (+ `withdraw`, `restore`). Three migrations.
- `Mosaic.Worker`: says hello, takes items, runs a tool as a long-lived process, sends results per item.
- `Mosaic.Desktop`: the Samples place (scan a folder, make a sample, grid, large view). The other four places
  are shown as "later".
- `tools/standin`: invents boxes; can be told to fail, crash, hang or return a bad box. Used by the tests.
- `Mosaic.Core`: media types, dates from file names, `Box` and overlap, fact kinds, the scoring rule.

## Facts about the surroundings

- Laptop `pipin-tarupin`: development, no GPU. .NET 11 SDK, `uv`, Docker, system `libvips` (reads HEIC), `python3`.
- The archive is on lara, mounted read-only on the laptop over sshfs at
  `~/mnt/lara-archive-reader/kumpli-history/archive/archive/`. The first sample is `fenykepek/kumplisagok/2004`.
- Over that mount a first scan does about 5 to 6 files a second (3 minutes for 2004); a second scan of the
  same folder takes under a second.
- neolinux: GPU with 6 GB, also used by Ollama. Not used before task 7.1.
- The development database (Docker volume `mosaic-dev_pgdata`) holds the real 2004 scan. `scripts/dev db-wipe`
  throws it away.

## Broken or unfinished

- Nothing is known to be broken.
- Not built yet, though the architecture names them: live updates (SSE), embeddings and pgvector tables, the GPU
  memory check, guest runners' cache rules, engines, pictures of videos, pre-making thumbnails after a scan.
- The desktop grid keeps every loaded thumbnail in memory. Fine for a thousand; needs a limit before a whole year
  of 8,000.

## Ideas (not in the plan)

- Hash and read large videos in one pass with progress; a first scan of the whole archive over sshfs will take
  long, so scan on lara itself once deployed.
- A `scripts/dev sample` helper that copies a folder of the archive to a local folder for faster development.

## Log

| Date | What |
|---|---|
| 2026-12-29 | Restart. Vision, architecture, decisions 1-24, guidelines and plan written |
| 2026-12-29 | Tasks 1.1, 1.2, 2.1, 3.1 done; 1.3 built; scoring rule in Core. 81 tests |
