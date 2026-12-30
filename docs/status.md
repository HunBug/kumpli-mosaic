# Status

Updated at the end of every session. The first thing to read at the start of the next one.

## Now

Code exists and is tested (2026-12-30): **116 tests, all pass** (`scripts/dev test`).

| Task | State |
|---|---|
| 1.1 Skeleton, 1.2 Scan, 1.3 Thumbnails and grid | Done. Boo looked at the real 2004 sample: fine |
| 2.1 Runs, queue, worker, stand-in tool | Done |
| 2.2 InsightFace | Done, on the CPU and **on the GPU of neolinux**: the 2004 sample in 114 seconds, 82 ms a photo (CPU: 784 ms), the same 1,186 faces box for box, 512 MB of GPU memory |
| 2.3 Runs and Results places | Done |
| 3.1 Persons and facts | Done (ahead of order) |
| 3.2 Verify | Done. Boo tried it, it was reworked from his feedback, he validated it. A slider hides small boxes in Verify and Compare |
| 4.1 Scoring | Done for boxes, with "ignore". Right or wrong person waits for a tool that names faces |
| 4.2 Second face tool | Done: YuNet + SFace. On 2004 (Boo's run 4): 1,449 faces, 346 that InsightFace does not have, many of them wrong |
| 4.3 Compare | Done but for GPU memory in the table and differences in names. Judging goes through Verify (J) |
| 5.1 Grouping | Built and **used by Boo on 2004** (nearly all important faces named). Ask about one name (Q), looks-like lists with counts, group progress, checking names, folder order |
| 5.2 Promote and "who is this?" | Built: default tools, name suggestions sorted by likeness, the run the views use (★). The ★ not tried by Boo |
| 5.3 Immich | Not started. What it needs on neolinux is there |
| 6.1 Labels for what is seen of a body | Built: `tools/nudenet`, labels and levels in Results. **Not run on real photos yet** |
| A person in a photo with no face | Built in its simplest form: fact kind `present`, set in Verify (A) |
| Photos: zoom, move, lighten, close-up | Done, on every large photo |
| 6.4 Scale | First round done: measured at 100,000 made-up faces, the slow spots fixed (table below). The app still loads a whole run |
| Guide tab | Done: `docs/guide.md` shown in the app, by task |
| neolinux as a runner, `scripts/up` | Done for development (decision 46). Not task 7.1: the centre is still the laptop |

## Numbers at 100,000 faces (made up, 2026-12-30, on the laptop)

20,000 photos, 333 people, 2 % of the faces named, 128 numbers a face. Before / after this round where it changed.

| What | Time |
|---|---|
| Server: the whole review (42 MB) | 1.3 to 1.9 s |
| Server: one page of 200, filtered and ordered | 0.6 to 1.0 s |
| Server: looks like one person (1,251 faces) | 0.15 s |
| Server: faces waiting, for every person | 170 s → 10 s |
| Server: who is this, one face | 0.05 s |
| Server: a fact added | 0.01 s |
| Server: score of the run | 0.5 s |
| Server: grouping (density) | not feasible (20,000 took 18 s, growing with the square) → 30 s |
| App: open Verify, every face laid out | 2.5 s |
| App: a step to the next face, the view model alone | 5 ms → 0.3 ms |
| App: a step with the screen brought up to date | about 35 ms (with 1,000 faces: 15 to 30 ms) |
| App: order or filter changed | 0.1 s |

The same with **512 numbers a face** (what InsightFace gives): looks like one person 3.9 s, the counts for every
person 33 s, grouping 87 s; everything else as above. The app's requests now wait up to 15 minutes (they gave up
after 60 s, which grouping at this size would have hit).

## Night run of 2026-12-31

Started 00:49 by `data/night-run-2026-12-31.py` (not in git; log in `data/logs/night-run.log`): scans 2005, 2006,
2007 and 2008 of `kumplisagok` one after the other (9,208 photos), makes a sample of each and starts five runs on
it: InsightFace (version `-1`, on neolinux's GPU, the same as the 2004 run), YuNet, nudenet, photostats, siglip.
On 2004: nudenet, photostats, siglip. It uses the server of Boo's open app session and a second worker on the
laptop (which has the new tools; neolinux's runner was started before they existed). Closing the app stops the
server; the runs then wait and go on with the next `scripts/up`. **Write here what it gave.**

The app was closed at 00:51, which stopped that server in the middle of the 2005 scan. Started again at 00:52 as
`scripts/up --no-app --local` (log `data/logs/night-up.log`): neolinux got the new tools, so InsightFace runs as
version `-2` (with age and sex) and siglip on the GPU. The scan of 2005 went on where it was.

## Next

1. **Boo: run the labeller.** `scripts/up` (it installs the new tool on first start), Runs: tick `nudenet`, start it
   on the 2004 sample; then Results, the **Label** picker. Guide: "Labels: what is seen of a body".
2. **6.4 Scale, what is left**: real vector length (512), grouping as a background job, then the app on pages.
3. **6.3 A real second opinion for grouping**, measured on the names Boo gave on 2004.
4. **5.3 Immich** as a baseline: a session of its own. Read Immich's API documentation first.
5. **6.6 Video**: decide the open points with Boo first.

## What exists

- `Mosaic.Server`: `/health`, `/roots`, `/scans`, `/assets/{id}` (+ `/image?size=thumb|view|work`, `/original`,
  `/crop`, `/facts`), `/samples`, `/runners`, `/tools`, `/runs` (+ `stop`, `resume`, `retry-failed`, `items`, `findings`, `review`, `score`, `group`, `groupings`, `promote`, `demote`, `compare/{other}`, `compare/{other}/review`),
  `/work/lease`, `/work/result`, `/persons`, `/facts` (+ `withdraw`, `restore`), `/findings/{id}/who`, `/assets/{id}/seen`,
  `/settings/default-tools`. Six migrations.
- `Mosaic.Worker`: says hello, takes items, runs a tool as a long-lived process, sends results per item.
- `Mosaic.Desktop`: Samples (scan a folder, make a sample, grid, large view), Runs (start, watch, stop, resume,
  retry, delete; several tools at once; the runners), Results (the sample's pictures with the run's boxes, also
  while it runs), Compare (two runs, the pictures they differ in, each side's boxes in its own colour, judged
  boxes solid, open differences first; J opens Verify on them), Verify (the faces of a run, or the differences of
  two runs, as a grid of crops; face, not a face, ignore, name, skip and undo with the keys; an answer for the
  rest of a photo; the box in question lit on the photo; a missed or badly boxed face is drawn on the photo;
  grouping with two methods, groupings compared, a face taken out of its group, a name for a whole group, names
  offered from the faces already named), Guide (how to do things, by task). Every screen lists its keys at the
  bottom. One slider hides small boxes. Samples shows the faces of a large picture: facts, then the promoted run.
- `scripts/up`: everything at once and stopped again; `scripts/tools-setup`: a machine's tools made ready;
  `dev/runners.local`: the other machines (now: neolinux).
- `tools/insightface`: faces with box, score, five landmarks and a 512-number embedding.
- `tools/yunet`: faces with box, score, five landmarks and a 128-number embedding. Another model family, CPU only.
- `tools/standin`: invents boxes; can be told to fail, crash, hang or return a bad box. Used by the tests.
- `Mosaic.Core`: media types, dates from file names, `Box` and overlap, fact kinds, box matching (one rule for
  scoring and comparing), the scoring rule, grouping by embeddings.

## Facts about the surroundings

- Laptop `pipin-tarupin`: development, no GPU. .NET 11 SDK, `uv`, Docker, system `libvips` (reads HEIC), `python3`.
- The archive is on lara, mounted read-only on the laptop over sshfs at
  `~/mnt/lara-archive-reader/kumpli-history/archive/archive/`. The first sample is `fenykepek/kumplisagok/2004`.
- Over that mount a first scan does about 5 to 6 files a second (3 minutes for 2004); a second scan of the
  same folder takes under a second.
- neolinux: RTX 2060, 6 GB, also used by Ollama; driver 620, EndeavourOS. Reached as SSH host `NeoLinux` (user
  `hunbug`). Mosaic keeps its worker, tools and `uv` in `~/mosaic` there (3.6 GB, most of it the CUDA libraries).
  Nothing of Mosaic runs there unless `scripts/up` is running on the laptop.
- The development database (Docker volume `mosaic-dev_pgdata`) holds the real 2004 scan. `scripts/dev db-wipe`
  throws it away.

## Broken or unfinished

- Nothing is known to be broken.
- Grouping compares every face with every other: fine for thousands, too slow and too large for the whole
  archive. It will need the pgvector index then.
- The development database holds runs made while building: 5 and 6 (GPU checks), 8, 10 and 11 (groupings of run 3).
- The mark "taken out of the group" (X) on a group that is not named yet lives only in the app: F5 or a restart
  forgets it. Name the group in the same sitting.
- A remote runner started by `scripts/up` gets every photo of a run over SSH from the laptop, which reads it from
  lara over sshfs: fine for a sample, the wrong way round for the whole archive (task 7.1).
- `scripts/up` was tried without the desktop app (`--no-app`). With the app it has not been run yet.
- When the laptop also runs a worker (`--local`), it takes items too, on the CPU: slower ones mixed in.
- Not built yet, though the architecture names them: an event stream (the app asks again instead), guest runners'
  cache rules, engines, pictures of videos, pre-making thumbnails after a scan, the GPU build of onnxruntime.
- The failures list in Runs shows asset numbers, not file names.
- A server started before a rebuild keeps running the old code. If something new seems missing, restart it.
- The desktop grid keeps every loaded thumbnail in memory. Fine for a thousand; needs a limit before a whole year
  of 8,000.

## Ideas (not in the plan)

- A face in a photo where no tool found anything cannot be drawn: the photo never shows up in Verify. Boo has not
  met the case yet. It needs a way to open any photo of the sample for drawing.
- The slider for the smallest face is forgotten when the app closes.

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
| 2026-12-30 | Boo's first try of Verify and Compare. Reworked: ignore, rest of a photo, differences judged in Verify, the box in question lit. `scripts/up`; neolinux as a GPU runner (82 ms a photo). 102 tests |
| 2026-12-30 | Boo validated Verify and Compare: 3.2 ticked. Tips on every screen, the slider for the smallest face, task 5.1 built (grouping in the server, a name for a whole group). 109 tests |
| 2026-12-30 | Part of 5.2: default tools kept on the server; "who is this?" suggestions with number keys. 111 tests |
| 2026-12-30 | Grouping: whispers as a second method, groupings compared and scored, X takes a face out. The run the views use (5.2). The Guide tab. 116 tests |
| 2026-12-30 | Naming made quick: ask about one name (Q) and answer yes / not they / not a face / later; "not they" kept; names in the box sorted by likeness, picked with the arrows; "No name yet" filter. 117 tests |
| 2026-12-30 | Checking names (Named picker), folder by folder order, two faces in one box. Photos zoom, move, go close-up and lighten. 120 tests |
| 2026-12-30 | Looks-like lists with counts, group progress, Ctrl+click. NudeNet labeller and labels in Results. Fact kind `present`. Plan: 6.1 changed (no filter), 6.3 to 6.6 added. 122 tests |
| 2026-12-30 | 6.4 first round: scale test with made-up faces, review in pages on the server, counts in one question, grouping through cells above 20,000 faces, indexes, steps in Verify independent of the size. Licence limits written down. 125 tests |
