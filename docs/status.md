# Status

Updated at the end of every session. The first thing to read at the start of the next one.

## Now

Code exists and is tested (2026-12-30): **98 tests, all pass** (`scripts/dev test`).

| Task | State |
|---|---|
| 1.1 Skeleton, 1.2 Scan, 1.3 Thumbnails and grid | Done. Boo looked at the real 2004 sample: fine |
| 2.1 Runs, queue, worker, stand-in tool | Done |
| 2.2 InsightFace | Done on the CPU. Boo ran it on the 2004 sample (2026-12-30): "really good face detections". **Not yet on a GPU** |
| 2.3 Runs and Results places | Done |
| 3.1 Persons and facts | Done (ahead of order) |
| 3.2 Verify | Built, tested with the test paintings, timed on the real 2004 run. **Boo has not tried it yet** |
| 4.1 Scoring | Done for boxes: `/runs/{id}/score`, shown in Compare. Right or wrong person waits for a tool that names faces |
| 4.2 Second face tool | Done: YuNet + SFace (`tools/yunet`). **Not yet on our photos** |
| 4.3 Compare | Mostly: where two runs differ, and each run's score from the facts. No judging from there yet (go to Verify) |

## Next

1. **Boo: compare and verify.** Restart the server and the worker (they must run the new code), then:

   ```
   scripts/dev server
   scripts/dev worker      # first time on a machine, per tool: cd tools/<name> && uv sync && uv run setup.py
   scripts/dev desktop
   ```

   - In Runs tick `yunet` only (InsightFace has run on `2004` already: run 3, 1,186 faces), sample `2004`, Start.
     A few minutes on the laptop. Then open Compare: it picks the two runs itself.
   - In Verify pick the InsightFace run. Keys: Y a face, N not a face, Space skip, U undo, P then a name and
     Enter. A face the tool missed: drag a box on the photo. The least certain come first (102 of the 1,186 have a
     score below 0.6).
   - Write here what you see: who misses what, what is slow or awkward with the keys.
   - After some judging, Compare shows for each run: right, wrong, missed, precision, recall.
2. **Step 5**: grouping faces by their embeddings (5.1), so a whole group is named at once; then promote and
   "who is this?" (5.2); Immich as a baseline (5.3).
3. Small things left from step 4: judging a difference right in Compare; GPU memory in the table.

## What exists

- `Mosaic.Server`: `/health`, `/roots`, `/scans`, `/assets/{id}` (+ `/image?size=thumb|view|work`, `/original`,
  `/crop`, `/facts`), `/samples`, `/runners`, `/tools`, `/runs` (+ `stop`, `resume`, `retry-failed`, `items`, `findings`, `review`, `score`, `compare/{other}`),
  `/work/lease`, `/work/result`, `/persons`, `/facts` (+ `withdraw`, `restore`). Three migrations.
- `Mosaic.Worker`: says hello, takes items, runs a tool as a long-lived process, sends results per item.
- `Mosaic.Desktop`: Samples (scan a folder, make a sample, grid, large view), Runs (start, watch, stop, resume,
  retry, delete; several tools at once; the runners), Results (the sample's pictures with the run's boxes, also
  while it runs), Compare (two runs, the pictures they differ in, each side's boxes in its own colour), Verify
  (the faces of a run as a grid of crops, least certain first; face, not a face, name, skip and undo with the keys;
  a missed face is drawn on the photo).
- `tools/insightface`: faces with box, score, five landmarks and a 512-number embedding.
- `tools/yunet`: faces with box, score, five landmarks and a 128-number embedding. Another model family, CPU only.
- `tools/standin`: invents boxes; can be told to fail, crash, hang or return a bad box. Used by the tests.
- `Mosaic.Core`: media types, dates from file names, `Box` and overlap, fact kinds, box matching (one rule for
  scoring and comparing), the scoring rule.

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
- Not built yet, though the architecture names them: an event stream (the app asks again instead), guest runners'
  cache rules, engines, pictures of videos, pre-making thumbnails after a scan, the GPU build of onnxruntime.
- The failures list in Runs shows asset numbers, not file names.
- A server started before a rebuild keeps running the old code. If something new seems missing, restart it.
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
| 2026-12-29 | 1.3 ticked by Boo. Tasks 2.2 (InsightFace, embeddings, GPU check) and 2.3 (Runs and Results places) done. 85 tests |
| 2026-12-30 | Boo ran InsightFace on 2004: good. Task 4.2 (YuNet + SFace), several tools per Start, and the first part of 4.3 (Compare without facts). 93 tests |
| 2026-12-30 | Task 3.2 built: the Verify place, `/runs/{id}/review`, face crops. 97 tests |
| 2026-12-30 | Task 4.1 for boxes: `/runs/{id}/score`, the scores in Compare. 98 tests |
