# Status

Updated at the end of every session. The first thing to read at the start of the next one.

## Now

Code exists and is tested (2027-01-01): **137 tests, all pass** (`scripts/dev test`). `main` is three commits ahead
of GitHub (pushed up to `91036aa`); pushing is Boo's step.

**Where Boo is:** giving levels in the Labels place on the 2008 sample (518 levels: 116 none, 161 mild, 186 nude,
53 explicit; 16 box answers). Faces: 957 face facts and 880 names, 15 persons, nearly all of them on 2004.

**Read first:** "Quality first" at the top of `AGENTS.md` (decision 87), and `docs/next-session.md`.

| Task | State |
|---|---|
| 1.1 Skeleton, 1.2 Scan, 1.3 Thumbnails and grid | Done. Boo looked at the real 2004 sample: fine |
| 2.1 Runs, queue, worker, stand-in tool | Done |
| 2.2 InsightFace | Done, on the CPU and **on the GPU of neolinux**: the 2004 sample in 114 seconds, 82 ms a photo (CPU: 784 ms), the same 1,186 faces box for box, 512 MB of GPU memory. Since version `-2` also a rough age and sex (stored, shown nowhere) |
| 2.3 Runs and Results places | Done |
| 3.1 Persons and facts | Done. Facts can say a value since 2026-12-31 (kinds `level`, `body`) |
| 3.2 Verify | Done, validated by Boo. A slider hides small boxes in Verify and Compare |
| 4.1 Scoring | Done for boxes, with "ignore". Right or wrong person waits for a tool that names faces |
| 4.2 Second face tool | Done: YuNet + SFace. On 2004 (Boo's run 4): 1,449 faces, 346 that InsightFace does not have, many of them wrong |
| 4.3 Compare | Done but for GPU memory in the table and differences in names. Judging goes through Verify (J) |
| 5.1 Grouping | Built and **used by Boo on 2004**. Ask about one name (Q), looks-like lists with counts (every person offered, also one named in another run), group progress, checking names, folder order |
| 5.2 Promote and "who is this?" | Built: default tools, name suggestions sorted by likeness, the run the views use (★). The ★ not tried by Boo |
| 5.3 Immich | Not started. What it needs on neolinux is there |
| 6.1 Labels (NSFW) | **Used by Boo on 2008.** Tools: `nudenet-640m` (boxes; "maybe better" than the removed small one, still misses male genitalia), four whole-photo classifiers (`nsfw-freepik`, `-marqo`, `-adamcodd`, `-falconsai`). The Labels place: levels by key, boxes right / wrong / relabel / drawn, every tool scored. **Not tried by Boo:** our own level model (`T`), "Most useful first", the bars, `siglip-so400m` |
| 6.1b Data ahead of use | `siglip` (small), `siglip-so400m` (large, new), `photostats`, InsightFace age and sex |
| 6.1c Pets | `tools/animals` built (boxes + crop embeddings), never run on an animal. Naming pets on those boxes is **not built** |
| A person in a photo with no face | Built in its simplest form: fact kind `present`, set in Verify (A) |
| Photos: zoom, move, lighten, close-up | Done, on every large photo |
| Pictures in the app | The large picture has its own lane; the newest thumbnail asked for goes first (after Boo's stuck previews). Tested against a slow made-up server only |
| 6.4 Scale | First round done: measured at 100,000 made-up faces, the slow spots fixed (table below). The app still loads a whole run; Labels loads a whole sample |
| Guide tab | Done: `docs/guide.md` shown in the app, by task |
| neolinux as a runner, `scripts/up` | Done for development (decision 46). Not task 7.1: the centre is still the laptop |
| Runs that go on alone | **Not built, waits for Boo's choice** (see Next, 1) |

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

1. **Boo decides: runs that go on alone.** Boo wants long runs to go on by themselves while we build. Two ways,
   put to him on 2027-01-01, no answer yet:
   - **A (recommended): the centre on lara, the worker on neolinux, both as services.** Runs go on with the laptop
     off. The laptop keeps its own copy for trying new code; a tested build is moved to lara with one command. This
     is task 7.1. It changes both servers, needs to know how lara runs services (Docker, the `server` repo's
     habits), and the levels, names and runs must be moved from the laptop's database (facts also from
     `data/facts`).
   - **B: detached on the laptop.** Server and workers keep running when the app, the terminal or the AI session
     closes. Can be built without touching the servers. The laptop must stay on.
2. **Boo: try what is new in Labels.** Restart `scripts/up` (1.7 GB more per machine). Runs: `siglip-so400m` on
   2008. Labels: `T`, read the two `own-levels:…` lines and the note under the bars, then order "Most useful first".
   If `nsfw-*`, `nudenet-640m` and `animals` have not run on 2008 yet: those too. Guide: "Train our own model on
   your levels".
3. **Other models for NSFW (Boo asked, not started).** In this order: a vision-language model as one more opinion
   and for what NudeNet misses (male genitalia), then Sapiens (body parts per pixel; it has no class for genitals,
   it would mainly remove false boxes). **Quality first: the largest that can run, and say what was left out.**
   What I believe, not tried: on neolinux's 6 GB a 3B model fits (Qwen2.5-VL 3B, Moondream); a 7B one only with
   part of it on the CPU (maybe 10–30 s a photo: warn Boo, he decides); JoyCaption needs about 9 GB or more.
   An RTX 3090 (TD-Office) would run all of them, but decision 19 forbids private files there; Boo raised it as a
   question, he has not lifted it. Run such a model only on the photos `own-levels` calls not plain.
4. **Pets in Verify (6.1c):** Verify, grouping, naming and "looks like" for the kind `animal`; pets out of the face
   suggestions (Hógolyó and Pocok are named on face boxes now and pull in every face: 1,285 and 1,968 "to check").
5. **A better body detector:** export the corrected boxes (YOLO format), fine-tune NudeNet's 640m (`640m.pt` is in
   the same Hugging Face repository as the ONNX file). Needs a few hundred judged or drawn boxes first; there are 16.
6. **Quality first, applied to what exists:** `animals` uses YOLOX-S (an X size exists); InsightFace `buffalo_l`
   against `antelopev2`; the giant SigLIP 2 if SO400M clearly beats B/16 (may not fit 6 GB).
7. **6.4 Scale, what is left**: Labels, Results and Samples in pages; grouping as a background job; vectors sent as
   bytes. **Disk:** the server's smaller copies are about 0.4 MB a photo (3.7 GB for 10,157); the laptop has 36 GB
   free, so the whole archive (97,000 photos) does not fit: one more reason for lara.
8. **6.3 A real second opinion for grouping**, **5.3 Immich**, **6.6 Video** (open points with Boo first),
   **6.5 Verify over several runs**.

## What exists

- `Mosaic.Server`: `/health`, `/roots`, `/scans`, `/assets/{id}` (+ `/image?size=thumb|view|work`, `/original`,
  `/crop`, `/facts`, `/seen`), `/samples` (+ `/assets`, `/labels`, `/labels/{asset}`, `/labels/box-score`,
  `/labels/train`, `/labels/useful`), `/runners`, `/tools`, `/runs` (+ `stop`, `resume`, `retry-failed`, `items`,
  `findings`, `review`, `score`, `group`, `groupings`, `promote`, `demote`, `looks-like`, `looks-like/{person}`,
  `compare/{other}`, `compare/{other}/review`), `/work/lease`, `/work/result`, `/persons`, `/facts` (+ `withdraw`,
  `restore`), `/findings/{id}/who`, `/settings/default-tools`. Nine migrations.
- `Mosaic.Worker`: says hello, takes items, runs a tool as a long-lived process, sends results per item.
- `Mosaic.Desktop`, its places: **Samples** (scan a folder, make a sample, grid, large view), **Runs** (start,
  watch, stop, resume, retry, delete; several tools at once; the runners), **Results** (the sample's pictures with
  the run's boxes and labels, a Label picker), **Compare** (two runs, where they differ; J opens Verify on that),
  **Verify** (faces: face / not a face / ignore, names, groups, ask about one name, looks like, draw a missed
  face, a person present with no face), **Labels** (levels for whole photos, body boxes, every tool scored, our
  own model trained, the order that helps training), **Guide**. Every screen lists its keys at the bottom.
- `scripts/up`: everything at once and stopped again; `scripts/tools-setup`: a machine's tools made ready;
  `dev/runners.local`: the other machines (now: neolinux).
- Tools (`tools/`, each its own Python environment through `uv`; sources and licences in `docs/borrowed.md`):

  | Tool | Gives |
  |---|---|
  | `insightface` | faces: box, landmarks, 512-number embedding, rough age and sex |
  | `yunet` | faces from another model family, 128-number embedding, CPU |
  | `nudenet-640m` | body boxes with labels, and a level from them, CPU |
  | `nsfw-freepik` | a level for the photo, four levels |
  | `nsfw-marqo`, `nsfw-adamcodd`, `nsfw-falconsai` | plain or not, for the photo |
  | `siglip-so400m` | one embedding per photo, 1152 numbers (the large one) |
  | `siglip` | the same from the small model, 768 numbers |
  | `animals` | boxes around animals with a label and an embedding of the crop |
  | `photostats` | sharpness, brightness, a difference hash; no model |
  | `standin` | invents boxes; for the tests |

- Made by the server itself, stored as runs: `group-faces` (groupings), `own-levels:<embedding model>` (our own
  level model: three logistic regressions on a photo embedding, in C#).
- `Mosaic.Core`: media types, dates from file names, `Box` and overlap, fact kinds, levels and body labels, box
  matching, the scoring rules for boxes and for levels, grouping by embeddings, the level model, "useful first".

## Facts about the surroundings

- Laptop `pipin-tarupin`: development, no GPU. .NET 11 SDK, `uv`, Docker, system `libvips` (reads HEIC), `python3`.
- The archive is on lara, mounted read-only on the laptop over sshfs at
  `~/mnt/lara-archive-reader/kumpli-history/archive/archive/`. The first sample is `fenykepek/kumplisagok/2004`.
- Over that mount a first scan does about 5 to 6 files a second (3 minutes for 2004); a second scan of the
  same folder takes under a second.
- neolinux: RTX 2060, 6 GB, also used by Ollama; driver 620, EndeavourOS. Reached as SSH host `NeoLinux` (user
  `hunbug`). Mosaic keeps its worker, tools and `uv` in `~/mosaic` there (3.6 GB on 2026-12-30, before the new
  tools; each tool with a GPU build brings its own CUDA libraries).
  Nothing of Mosaic runs there unless `scripts/up` is running on the laptop.
- The development database (Docker volume `mosaic-dev_pgdata`, container `mosaic-dev-db-1`) holds the real scans
  of 2004–2008 (samples 2004 … 2008, 10,157 photos), 43 runs and **all of Boo's facts**. `scripts/dev db-wipe`
  throws it away: never without Boo. The facts are also in plain files under `data/facts` (not in git).
- The laptop has about 36 GB free; `data/derived` 3.7 GB, `tools` 4.4 GB with their environments and models.

## Broken or unfinished

- Nothing is known to be broken. **Tried on made-up data only, never on real photos:** our own level model,
  "Most useful first" (its weights are first guesses, decision 86), the picture lanes, `siglip-so400m` (three
  paintings on the CPU, about 5 s a photo there; not timed on the GPU), `animals` (no animal has been through it).
- The whole-photo classifiers were checked by hand only on three paintings (all "none"): that their classes are
  mapped the right way round rests on their model cards, and on what Boo sees in Labels.
- `RunsAndResultsTests.Start_a_run…` failed once on 2026-12-30 ("boxes arrive") and never again; cause not found.
- Undo in Labels leaves a photo or box without an answer, also when the undone answer had corrected an earlier one
  (decision 82, awaiting Boo).
- Requests for thumbnails of rows scrolled out of view are not cancelled, only put behind the newer ones.
- `photostats` calls 18 % of the photos blurred: its limit was set on three paintings and wants a look.
- Labels, Results and Samples load a whole sample; grouping blocks its request while it runs.
- The development database holds runs made while building and the small NudeNet's runs (tool removed, runs kept).
- The mark "taken out of the group" (X) on a group that is not named yet lives only in the app: F5 or a restart
  forgets it. Name the group in the same sitting.
- A remote runner started by `scripts/up` gets every photo of a run over SSH from the laptop, which reads it from
  lara over sshfs: fine for a sample, the wrong way round for the whole archive (task 7.1).
- When the laptop also runs a worker (`--local`), it takes items too, on the CPU: slower ones mixed in. With
  `siglip-so400m` that is about 5 s a photo.
- Not built yet, though the architecture names them: an event stream (the app asks again instead), guest runners'
  cache rules, engines, pictures of videos, pre-making thumbnails after a scan.
- The failures list in Runs shows asset numbers, not file names.
- A server started before a rebuild keeps running the old code. If something new seems missing, restart `scripts/up`.
- The desktop grid keeps every loaded thumbnail in memory.
- Decisions marked "awaiting Boo" in `docs/decisions.md` that he has in fact accepted in words ("All your changes
  are good from you, accepted", 2026-12-31): 62, 66, 78. Later ones (81, 82, 85, 86, 88) he has not seen.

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
| 2026-12-31 | Night run of 2005–2008 done (10,157 photos, five tools each, no failure). Looks like offers every person. Five more tools (four whole-photo classifiers, NudeNet 640m). Facts with a value (`level`, `body`), the Labels place with scores. 131 tests |
| 2027-01-01 | Picture lanes in the app; small NudeNet removed; `animals` tool; our own level model with honest scores, "Most useful first", bars for how many levels there are. 137 tests |
| 2027-01-01 | Quality first written into `AGENTS.md` (decision 87). `siglip-so400m`; the level model trained once per embedding model. Status and hand-over written for the next session. 137 tests |
