# Plan

The order of work for stages 1 and 2 of `vision.md`, cut into tasks of about one coding session each. A task says
what must be true at the end, not how to write it: the how is in `architecture.md` and `coding.md`, and the session
chooses the details.

Rules for this file:

- Do the tasks in order. A task may start only when the ones before it are ticked, unless Boo says otherwise or the
  task clearly needs nothing from the open ones (say so in `status.md`).
- Tick a task (`[x]`) only when its "done when" is true and was seen.
- If a task turns out too big, split it here before coding and say so in `status.md`.
- "Not now" lists what a session must leave alone, even if it looks easy.

Until task 7.1 everything runs on one machine (the laptop), on CPU, with the test files or a local copy of the
sample. No task before 7.1 touches lara or neolinux.

## Step 1: our photos in our app

### [x] 1.1 Skeleton

- **Goal:** an empty but complete house: the five projects, the test project, one way to build, test and start
  everything for development, Postgres with pgvector in a container.
- **Done when:** one command builds all, one runs all tests (one real test per project is enough), one starts
  the database and the server, and the server answers a health request that also proves the database is reachable.
  The desktop app opens a window that shows the server's health.
- **Also:** `tests/fixtures/` with a handful of made-up or freely licensed pictures, some with faces, with a note of
  where each came from. `docs/borrowed.md` started.
- **Not now:** any table beyond what health needs, any real feature, deployment.

### [x] 1.2 Scan

- **Goal:** the server learns what is in a folder without touching it.
- **Done when:** scanning the fixture folder records each file once (content hash, size, type, paths, dates and
  where each date came from); a second scan does no work for unchanged files; a moved or copied file is the same
  asset with another path; a broken file is recorded as failed and the scan goes on; the folder's hashes are the same
  before and after.
- **Not now:** watching for changes, video or audio handling beyond recognising the type, any model.

### [x] 1.3 Thumbnails and the grid

Boo looked at the whole 2004 sample on 2026-12-29: scrolling and picture loading are fine.

- **Goal:** Boo sees the sample in the desktop app.
- **Done when:** the server makes thumbnails into the derived folder (also for HEIC and rotated photos) and serves
  them and the original through the API; the desktop app shows a sample as a grid that stays smooth with the whole
  2004 sample; clicking a photo opens it large; a sample can be made from a folder or as a random pick of N.
- **Not now:** search, timeline, video playback, filters.

## Step 2: a model looks at them

### [x] 2.1 Runs and the queue, with a stand-in tool

- **Goal:** the whole path from "start a run" to "findings stored", without a real model.
- **Done when:** a run of a stand-in tool (it invents a box per picture) on a sample can be started, watched,
  stopped, resumed and deleted from the API; the worker gets items from the server, starts the tool as described in
  the tool contract, and sends findings back per item; two workers never get the same item; an item whose worker was
  killed comes back and is finished by another; a tool that crashes is retried and then marked failed.
- **Not now:** GPU handling, a real model, the desktop screens for it, more than one tool kind.

### [x] 2.2 The first real face tool

Tried by hand on the three test paintings (CPU): 1, 18 and 1 faces, about 2 seconds a picture, 512-number
embeddings stored. Not yet tried on a GPU.

- **Goal:** InsightFace as a tool, findings with boxes and embeddings.
- **Done when:** the tool runs in its own locked environment, on CPU for development and on GPU when there is one;
  a run on the fixtures stores faces with box, score and embedding; the model's source and licence are in
  `borrowed.md`; the worker checks free GPU memory before loading and waits when there is too little.
- **Not now:** grouping, naming, a second tool.

### [x] 2.3 Runs and results in the desktop app

The places ask the server again every one or two seconds while open (decision 29); no event stream yet.

- **Goal:** Boo starts a run and watches boxes appear.
- **Done when:** the Runs place starts a run on a sample, shows progress, speed and failures live, and can stop,
  resume and delete it; the Results place shows a photo with the boxes and scores of a chosen run, and they appear
  while the run is going; the runners and what each is doing are listed.
- **Not now:** verify, compare, promote.

## Step 3: we say what is true

### [x] 3.1 Persons and facts

Done ahead of 2.2 and 2.3 on 2026-12-29, because it needs no real model and is the base that must not be wrong.

- **Goal:** the protected store for human-verified data.
- **Done when:** facts can be added through the API ("a face here", "no face here", "this is person X", "not X")
  and can never be changed or deleted, by code or in the database; a correction and an undo are new facts; every
  fact is also written to the facts files, keyed by content hash and region; a test deletes all runs, loads the
  facts files into an empty database and gets every fact back.
- **Not now:** any screen, scoring, other kinds of fact than faces.

### [x] 3.2 The Verify place

**Built 2026-12-30. Boo tried it the same day and it was reworked from what he found** (the box in question was
hard to find, crowds, heads from behind, bad boxes, no way to judge a difference). **Boo tried it again and said
it is validated (2026-12-30).** Now also: a slider for the smallest face shown (shared with Compare), ignore, "the rest of this photo", To do / Judged / All, small faces left out, a
click on a box, a drawn box that corrects a guess, and the differences of two runs as the list. The rules for
judging are in `docs/judging.md`. Measured on the 2004 run (1,186 faces in 696 photos): the list loads in 0.1 to
0.5 seconds, a crop takes 50 ms the first time. Not built: going through one large face at a time without the grid.

- **Goal:** a large verified set after one evening.
- **Done when:** Boo can go through the faces of a run one by one or as a grid of crops, the least certain first,
  and with keys only: confirm, reject, name (pick or make a person), skip, undo; a face the model missed can be
  drawn by hand; everything on screen shows verified or guess the same way; it stays fast with all faces of the 2004
  sample.
- **Not now:** suggestions of who it is, grouping, bulk rules.

## Step 4: two tools, with numbers (stage 1 of the vision is done here)

### [ ] 4.1 Scoring

**Mostly done (2026-12-30):** the rule is in `Mosaic.Core` (`BoxMatching`, `Scoring`) with tests; `/runs/{id}/score`
gives right, wrong, missed, not judged, precision and recall, and the boxes behind each number for every judged
file; Compare shows the numbers of both runs. Left: right or wrong **person**, which needs a tool that names faces
(step 5).

- **Goal:** "better" becomes a number.
- **Done when:** for any run the core computes, on the assets that have facts: found and right, found and wrong,
  missed, and for names right and wrong person; the rules are in `Mosaic.Core` with tests on small hand-made cases
  (overlapping boxes, two faces close together, a rejected face); the API gives the numbers and the list of
  items behind each number.
- **Not now:** charts, tuning thresholds automatically.

### [x] 4.2 A second face tool

YuNet + SFace (OpenCV), `tools/yunet`, done 2026-12-30 ahead of order because Boo asked for it. Tried by hand with
InsightFace on the three test paintings: 20 faces found by both, 1 only by YuNet, boxes overlap 0.82 on average.
YuNet took 0.4 seconds a picture on the laptop CPU, InsightFace 3.

- **Goal:** something to compare with.
- **Done when:** a face tool from another model family runs as a tool and stores findings in the same form; what
  had to change in the tool contract is written in `decisions.md`.
- **Not now:** Immich (task 5.3).

### [ ] 4.3 The Compare place

**Partly done (2026-12-30), ahead of order:** two runs are compared box by box without facts (`/runs/{a}/compare/{b}`),
the place shows the pictures they differ in (most disagreement first), each side's boxes in its own colour, the
overlap of the boxes both found, and time per photo. Several tools can be started at once in Runs. The scores of both runs are
shown once facts exist. A difference is judged from there (J opens Verify on exactly the differences, decision 44);
judged boxes are drawn solid and "Open differences" is the default filter. Left: GPU memory in the table,
differences in names.

- **Goal:** Boo chooses between two tools because of what he sees.
- **Done when:** two runs on the same sample are shown side by side on the same photo; the score table of both is
  shown with time per photo and GPU memory; "show where they differ" lists the photos where one found or named
  something the other did not, and each can be verified from there.
- **Not now:** more than two runs at once, export of reports.

## Step 5: people, clean-up, the baseline

### [ ] 5.1 Grouping as a tool

**Built 2026-12-30, waiting for Boo to try it.** The server groups the faces of a run itself (decision 50: C#, not a
Python tool, but stored as a run). Two methods: density (DBSCAN) and Chinese whispers. In Verify: G groups with the
picked method, the faces are shown group by group, PgDn/PgUp step through the groups, X takes a face out of its
group, Shift+Enter in the name gives the name to the rest (one fact per face, one undo). Two groupings can be held
against each other (≠ marks the faces they put differently) and each gets numbers from the named faces. Small
faces are left out of a grouping. On the 2004 InsightFace run, faces from 3 % of the photo: both methods give 25
groups (381, 163, 29, 24, …) and put only 2 of 1,073 faces differently, so the second method is not yet a real
second opinion there. Not built: joining two groups, settings in the app (the API takes them), grouping over
several runs or the whole archive, a grouping from another embedding model held against this one.

- **Done when:** a tool reads the embeddings of a run and writes "these faces belong together" findings; the Verify
  place offers a whole group to name or split at once; naming through a group writes one fact per face.

### [ ] 5.2 Promote and "who is this?"

**Built 2026-12-30, not tried by Boo:** the default tools are set in Runs ("Keep as default") and kept on the server;
for an unnamed face Verify offers the persons its named faces look like, nearest first, and a number key takes the
name; a run can be made "the run the views use" (★ in Runs), and the large picture in Samples then shows facts
first and that run's guesses where nothing is said. Deleting an experiment removes its findings and no fact; there
are no files per run to remove yet. Only Samples uses the promoted run so far: there is no other view yet.

- **Done when:** a run can be marked as the one the views use for faces; the tools to run by default for a kind
  (Boo: "default face detectors") can be set, and Runs ticks them; for an unverified face the app suggests the
  nearest verified persons; facts always win over the promoted run in every view; deleting an experiment removes its
  findings and derived files and no fact.

### [ ] 5.3 Immich as an engine

**Not started.** Checked 2026-12-30: neolinux has Docker (Boo's user may use it), the archive is mounted there
(`~/mnt/lara-archive-reader`), 80 GB are free. Frigate and Ollama run on the same machine and share the GPU. The
adapter needs Immich's current API read from its documentation first (it changes between versions).

- **Done when:** an adapter gives Immich a sample folder read-only, waits for it to finish, reads its faces and
  people through its API and stores them as findings of a run; the run can be scored and compared like any other;
  Immich's own database is never touched.

## Step 6: the second kind of tool

### [ ] 6.1 Labels for what is seen of a body (was: NSFW tool and filter)

Changed by Boo on 2026-12-30: **no filter, no hiding, no blur** ("these are my own photos, and i will see these").
What is wanted instead is more to say about a photo: what is seen, and how far it goes.

**Built 2026-12-30, not tried by Boo:** `tools/nudenet` (NudeNet's detector, local, CPU). Per photo it gives a box
with a label for each thing seen (breast, buttocks, genitalia, anus, belly, armpits, feet; covered or exposed) and
one level for the whole photo: none, mild, nude, explicit. Results shows the labels on the boxes, the level in the
corner of each tile, and a Label picker that keeps only the files with one label.

- **Done when:** Boo has run it on the 2004 sample and looked at what it says; the labels and levels are kept or
  changed from that.
- **Next for this task (Boo, 2026-12-31, after the first real run: "i already see many mistakes"): judging and
  fixing what a labeller says**, as for faces: a label right or wrong, a box corrected, a missed thing drawn and
  labelled, a level for the photo set by hand; then the labeller scored from that. The same for any other tool
  that gives labels. This comes before a second labeller: without it nothing says which one is better.
- **Boo after looking at the 2004 run (2026-12-31): "nudenet has too much mistakes. as a baseline it is ok, but we
  need better model, or prepare for annotation and fine tunning".** So NudeNet stays as the baseline, and the way
  on is: (1) judging and fixing labels in the app, which gives both a score for any labeller and data to train
  on; (2) better models tried against that score; (3) fine-tuning a detector on the corrected boxes, if no ready
  model is good enough. Export of the corrected boxes in a common format (YOLO or COCO) belongs to (1).
- **Built 2026-12-31 (second session), not tried by Boo.** Boo: NudeNet "misses big parts of the image, and (for
  humans) very obvious FP, FN mistakes. The current version is almost useless"; a reliable whole-photo classifier
  matters most, because the photos in question are few and hard to find; and judging tools come before any
  training.
  - Five tools: `nsfw-freepik` (four levels), `nsfw-marqo`, `nsfw-adamcodd`, `nsfw-falconsai` (plain or not),
    `nudenet-640m` (NudeNet's bigger model). All ONNX, tried by hand only on the three test paintings (all "none").
  - Facts can say a value. `level` (whole photo: none, mild, nude, explicit) and `body` (a box shows this label:
    yes / no / ignore, also drawn by hand).
  - The **Labels** place: a sample's photos sorted by what the tools say, a level by key, each tool's P / R / AP per
    level; the detectors' boxes right / wrong / ignore / relabel, missed ones drawn, right / wrong / missed per tool.
  - **Done when:** Boo has given levels to a few hundred photos of one sample (plain ones among them) and the
    table says which whole-photo tool finds them best.
- Boo after labelling on 2008 (2027-01-01): the bigger NudeNet is "maybe better", it "still misses the male
  genitalias"; the small one is removed (its old runs stay).
- **Built 2027-01-01, not tried by Boo:** our own level model (`own-levels`: three logistic regressions on the
  `siglip` vector, in C#), trained from the Labels place with `T` on the levels of every sample, scored on photos
  it had not seen (5 parts), with a note whether more levels still help (all levels against half of them); the
  order **Most useful first** (unsure or likely photos, near copies pushed back); bars for how many levels there
  are per question. Tried on made-up photos only. Boo has 516 levels on 2008 (116 none, 161 mild, 186 nude, 53
  explicit): enough for all three questions.
- **Quality first (decision 87), 2027-01-01:** `siglip-so400m` added (SigLIP 2 SO400M/16 at 512 px, 1152 numbers;
  about 5 s per photo on the laptop's CPU, not timed on neolinux's GPU). The level model is trained once per
  embedding model, so the table shows what the larger one buys.
- **Open, in this order:**
  - Boo runs `siglip-so400m` on 2008, trains (`T`), and we read the two `own-levels` lines beside the ready tools;
  - the giant SigLIP 2 (g-opt/16) if SO400M clearly beats B/16: try whether it fits neolinux's 6 GB;
  - the same look at the other tools under "quality first": InsightFace `buffalo_l` is its largest free pack
    (`antelopev2` is the other to try), YOLOX-S in `animals` is small (YOLOX-X exists), Freepik is the largest of
    the whole-photo classifiers we run;
  - export of the corrected boxes in a training format (YOLO), then fine-tuning NudeNet's 640m (its `.pt` file is
    where the ONNX one came from) if no ready detector is good enough;
  - NudeNet run per person (detect people, look at each crop), if the bigger model alone does not help;
  - a local vision-language model as one more opinion (needs a look at what fits in 6 GB);
  - the Labels place in pages (it loads a whole sample: fine for thousands, not for a hundred thousand), and over
    several samples at once;
  - labels and levels in the other views (Samples, search by label).

### [ ] 6.1b Data gathered ahead of its use

Boo, 2026-12-31: tools may run now "even if it doesn't have proper UI, just runs, so we will have some ready data
for later processing". Built for that, nothing in the app uses them yet beyond a label in Results:

- `tools/siglip`: one embedding for the whole photo (SigLIP 2, 768 numbers, GPU or CPU). For later: search by
  words (the half of the model that reads words is not fetched yet; it knows many languages), photos that look
  alike, sorting by what is on a photo.
- `tools/photostats`: sharpness, brightness, contrast and a 64-bit difference hash per photo, no model. For later:
  near-duplicates, the best of a series, a "blurred" filter.
- `tools/insightface` version `-2`: a rough age and sex per face in the finding's data. For later: a person's
  photos in order of time.

- **Open:** text in photos (OCR, with a model that reads Hungarian letters), objects and scenes as labels, a
  caption per photo. And a use for each of the above.

### [ ] 6.1c Pets

Boo, 2026-12-31: the face tools show many pet faces, with bad boxes and wrong matches; "we should add these animal
detections too". The face models know human faces only, so pets get their own path.

- **Built 2026-12-31, not tried by Boo:** `tools/animals`: a general detector (YOLOX-S) keeps its animals (cat,
  dog, bird, horse …) as boxes of kind `animal` with a label, and each box gets an embedding of its crop from the
  SigLIP 2 model. Results shows the boxes and the Label picker. Checked by hand only that its boxes sit right on
  the people of the test paintings; no animal has been through it.
- **Open:**
  - Verify, grouping, naming and "looks like" for the kind `animal` (they know only `face` today), so Hógolyó and
    Pocok are named on animal boxes; persons of kind pet;
  - whether SigLIP crops tell two cats apart well enough: measured on the names Boo gives;
  - pets out of the face suggestions (a pet named on a face box pulls in every face);
  - a detector for pet faces, if whole-body boxes are not enough.
- **Done when:** Boo has named the pets of one year on animal boxes and "looks like" finds more of them.

### [ ] 6.2 Fix the tool contract

- **Done when:** the contract is written down in `docs/tool-contract.md` from what the face tools, grouping, Immich
  and the labeller really needed; all tools follow it; adding a new tool is described as a short checklist; the
  contract is marked stable in `decisions.md`.

### [ ] 6.3 A real second opinion for grouping

Density and whispers work on the same distances and agreed on all but 2 of 1,073 faces: holding them against each
other shows nothing. Boo's aim: find which model groups best ("google photos makes the most mistakes in grouping").

- **Done when:** a grouping from a different source can be held against the present one in Verify and both get their
  numbers from the named faces: at least one of (a) the same method on another embedding model (SFace from the YuNet
  run; a third face model), (b) HDBSCAN as a Python tool. The 2004 names Boo gave are the measure.

## Step 6b: before the big sets

### [ ] 6.4 Scale: a hundred thousand faces

Everything before this assumed a run of about a thousand faces. Boo: "we should prepare hundred thousands of photos
and faces later".

**First round done 2026-12-30**, measured on a made-up run of 100,000 faces (20,000 photos, 333 people, 2 % named,
128 numbers a face; `MOSAIC_SCALE_FACES=100000 scripts/dev test`, numbers in `status.md`):

- Verify opens with every face loaded in about 2.5 s; a step to the next face costs the same as with a thousand.
- The server can give a review in pages (what to show, order, smallest size, person, group, limit and offset, with
  the numbers of the whole run): a page takes about a second. **The app does not use pages yet**; it still loads
  everything, which works at this size.
- "Looks like one person": 0.2 s. The counts for every person: one question, about 10 s, in the background.
- Grouping: every pair is compared up to 20,000 faces; above that the faces are sorted into cells and only near
  cells are compared (nearly all neighbours, not surely all). 100,000 faces: about 30 s, in one request.
- Indexes for the questions asked most (migrations 0007, 0008). The app asks "who is this?" only for a face it
  stays on.

**Left:**

1. With 512 numbers a face (measured): grouping 87 s, the counts 33 s, looks like one person 3.9 s. Vectors travel
   as text between database and server; as bytes they would load much faster. "Looks like" should use an index.
2. Grouping as a job in the background with progress, instead of one long request (the app's requests give up
   after 100 s). Grouping over several runs.
3. The app on pages: needed from a few hundred thousand faces, or when the laptop is far from the server (42 MB
   for 100,000 faces).
4. Results and Samples load every file of a sample (pages of 1,000, all of them).
5. A screen frame takes longer with a very long list (about 35 ms against 15): find out why.

- **Done when:** the points above are done or shown not to matter on a real big run; a made-up run of 100,000 faces
  with 512 numbers a face opens in Verify in under three seconds, groups in the background, and "looks like" with
  its counts answers in seconds; the numbers are in `status.md`.

### [ ] 6.5 Verify over several runs

Verify shows one run. With more folders of the same years there will be many runs, and a person is in all of them.

- **Done when:** Verify can be opened on a sample or on "everything", taking the promoted run of each sample;
  "Looks like", "Named" and the counts work across them.

### [ ] 6.6 Video: a first step

Boo, 2026-12-30: "we can think soon on the video support too". Not designed yet. What is known:

- A finding can already carry a time span instead of a box (`{"time": [start, end]}`), and `tool.json` has
  `reads: video`. Nothing else exists: no frames, no player, no thumbnails for video.
- **To decide with Boo before coding:** which videos first (phone clips, old camera files); frames every N seconds
  or scene changes; faces only, or labels too; how a face in a video is shown and judged (a still frame with a box
  is the cheap way).
- **Done when (first step):** the scan knows videos (length, size, a poster frame as thumbnail); a worker step cuts
  frames with ffmpeg and gives them to the photo tools; findings carry the time; Results shows the frame with its
  box and the time. Playing video in the app is not part of the first step.

## Step 7: the real machines

### [ ] 7.1 Deploy

- **Before starting:** ask Boo. This task changes lara and neolinux and goes through the `server` repo's habits.
- **Boo, 2027-01-01:** wants long runs to go on by themselves while we build ("an independent runner"). Put to him:
  this task (the centre on lara, the worker on neolinux, both as services; the laptop keeps its own copy for new
  code), or as a stopgap the same detached on the laptop. No answer yet. Also needed then: moving his facts, runs
  and scans from the laptop's database, and the disk (the laptop cannot hold the copies of the whole archive).
- **Already there (2026-12-30, decision 46):** neolinux works as a GPU runner for development, started and stopped by
  `scripts/up` from the laptop over SSH. The server and the database are still on the laptop. What is left of this
  task is the centre on lara and a runner that stays up by itself.
- **Done when:** the server and Postgres run on lara with the archive mounted read-only and the database and facts
  files inside lara's backups; the worker and the tools run on neolinux with the GPU; the desktop app on the laptop
  talks to lara with a token; a run on the 2004 sample survives a restart of neolinux and of the server.

### [ ] 7.2 A night on a big sample

- **Done when:** a run over a whole recent year finishes or resumes by itself; `status.md` holds the real numbers
  (photos per minute, failures and why, GPU memory, disk used); what hurt is written down as the input for the
  next plan.

## After this plan

**A person in the photo with no face seen** (Boo, 2026-12-30) is built in its simplest form: a fact of the kind
`present` about the whole photo, set by hand in Verify (A). Not yet used anywhere else (search, counts, views).

Stage 3 of the vision: promote to the whole archive, speech and text tools (Hungarian first), one search over all
text and all types. It gets its own plan when step 7 is done, from what was learned.
