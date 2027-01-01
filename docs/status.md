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
| 6.1 Labels for what is seen of a body | Built: `tools/nudenet-640m` (the small `nudenet` was removed 2027-01-01), whole-photo classifiers, the Labels place. Boo is giving levels on 2008 |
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

Done: 00:49 to 02:54, no failed file in any scan or run. Driven by `data/night-run-2026-12-31.py` (not in git; logs
`data/logs/night-run.log`, `night-up.log`, `night-wait.log`) on `scripts/up --no-app --local`, which was stopped
when the last run ended. The first start used Boo's app session; closing the app at 00:51 stopped that server in the
middle of the 2005 scan, and the second start went on from there (hence the failed scan 4 with 900 files).

| Sample | Photos | InsightFace `-2` faces | YuNet faces | Body parts (photos) | Runs |
|---|---|---|---|---|---|
| 2004 | 928 | (earlier run 6, version `-1`: no age, sex) | (run 4) | 567 (259) | 15–17 |
| 2005 | 1,277 | 1,615 | 1,956 | 833 (387) | 18–22 |
| 2006 | 1,274 | 1,532 | 1,951 | 728 (341) | 23–27 |
| 2007 | 2,875 | 2,600 | 3,525 | 1,315 (660) | 28–32 |
| 2008 | 3,803 | 2,395 | 3,247 | 1,944 (959) | 33–37 |

Every photo of the five samples (10,157) also has a nudenet level, a photostats line and a siglip vector.
Scans: 2005 2,110 files seen, 2006 1,682, 2007 3,076, 2008 3,955 (the samples hold the photos only).

Time per photo, laptop CPU / neolinux: InsightFace 0.9–1.7 s / 0.5–1.2 s (the first run on a sample also pays for
reading the original from lara and making the smaller copy, so this is not the model's speed); YuNet 0.12 / 0.2 s;
nudenet 0.05 / 0.1 s; photostats 0.02 / 0.06 s; siglip 0.19 s on CPU / 0.06–0.1 s on neolinux's GPU. A whole year
of 3,800 photos with all five tools: 34 minutes after a 27 minute scan. Database 129 MB, `data/` 3.8 GB, laptop
disk 37 GB free.

Not looked at, only counted:
- nudenet levels over the 10,157 photos: none 8,159, mild 1,369, nude 481, explicit 148. Boo found many mistakes on
  2004, so these are not to be trusted.
- photostats calls 1,814 photos blurred (18%), 933 dark, 19 washed out. 18% blurred looks too many: the limit was
  set on three test paintings and wants a look on real photos.
- Nothing is grouped or named on 2005–2008 yet; InsightFace's age and sex are stored but shown nowhere.

## Next

1. **Boo: run the whole-photo tools and judge.** `scripts/up` (it installs five new tools on first start, about
   1.1 GB of model files on each machine), Runs: tick `nsfw-freepik`, `nsfw-marqo`, `nsfw-adamcodd`,
   `nsfw-falconsai`, `nudenet-640m`, start them on one sample; then **Labels**. Guide: "Find the photos that are
   not plain, and give them a level" and "Say which boxes of a body detector are right".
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
| 2026-12-31 | Night run of 2005–2008 done (10,157 photos, five tools each, no failure). Looks like offers every person. Five more tools (four whole-photo classifiers, NudeNet 640m). Facts with a value (`level`, `body`), the Labels place with scores. 131 tests |
| 2027-01-01 | Picture lanes in the app; small NudeNet removed; `animals` tool; our own level model with honest scores, "Most useful first", bars for how many levels there are. 137 tests |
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
