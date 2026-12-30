# Architecture

Written on 2026-12-29 on top of `vision.md`. It replaces the proposal from earlier the same day. What Boo decided is
in `decisions.md` (rows 1-15); the rest here is an AI proposal (P1-P14 there) and the coding sessions may
challenge it.

## In short

- **Core in C#**, on lara: the catalog, the runs, the scoring, the API.
- **Desktop app in C# (Avalonia)**, on the laptop: the lab. It talks only to the core's API.
- **Worker in C#**, on neolinux (GPU) and on lara (CPU): fetches work from the core and runs tools.
- **Tools are the leaves.** Python or anything else, each in its own folder with its own environment. Engines
  (whole apps such as Immich) are reached through a small adapter.
- **One Postgres** with pgvector holds everything we know. Derived files are in a plain folder next to it.

## Lessons kept from the first two attempts

- Mosaic (January) planned Kubernetes, Temporal and NATS before the first result. It never reached code.
- PiKoRe (May) built scanner, queue, plugin host and debug API, and stopped before anything could be looked at.
- So: every step below ends with something on the screen, and the tool contract stays minimal until three real
  tools exist.

## Where things run

```
 laptop (pipin-tarupin)        lara: the centre (always on)            neolinux: the heavy lifting (GPU, 6 GB)
+------------------+   HTTP   +------------------------------+  HTTP  +----------------------------------+
| Mosaic Desktop   | <------> | Mosaic Server (C#)           | <----> | Mosaic Worker (C#)               |
| Avalonia         |   SSE    |  API, scanner, runs, queue,  |        |  starts and feeds tools          |
+------------------+          |  scoring, thumbnails         |        |  tools/insightface, nsfw-... (py)|
                              | Postgres + pgvector          |        |  engines: Immich, Ollama         |
                              | derived files, facts files   |        |  local file cache                |
                              | archive, mounted read-only   |        +----------------------------------+
                              +------------------------------+          more runners can join later
```

- **lara decides, neolinux computes** (decision 24). lara holds everything that must not be lost and hands out the
  work. neolinux runs the models and the engines, and holds nothing that cannot be made again.
- Light work that needs no model (hashing, metadata, thumbnails) is done by the server itself on lara.
- **An engine that wants a folder of files** (Immich) gets one from the worker: the worker downloads the sample into
  its cache and gives that folder to the engine read-only. For a whole-archive run a read-only network mount of the
  archive on neolinux can replace the download.

- The desktop app and the workers need **no mounts and no database access**. They get files and send results
  through the API. This also keeps "the archive is read-only" true by construction: only the server can see it, and
  it mounts it read-only.
- A worker downloads the file it works on (or a smaller version when the tool allows it) and keeps a small local
  cache. On the LAN this is fast enough; a read-only mount can be added later as a shortcut.
- A worker may come and go (the laptop sleeps, neolinux is switched off). Work it held goes back to the queue after
  a timeout.
- For development everything also runs on one machine with a sample folder, CPU only.

## Runners: any number, anywhere

The picture shows one GPU worker, but nothing is tied to neolinux. A runner is any machine where `Mosaic.Worker` is
started with the server's address and a token (decision 16).

- **It announces itself:** name, GPU model and memory, CPU, which tools it has installed. The Runs place in the
  desktop app lists the runners, what each is doing, and lets Boo pause one or take it out.
- **The server hands out work that fits:** a tool that needs 10 GB of GPU memory only goes to a runner that has it.
  So a bigger GPU elsewhere (the TD-Office machines, when they are free) opens up models that neolinux cannot hold.
- **Several runners share one run.** Each asks for the next few items; nothing is assigned ahead, so a runner that
  disappears loses only what it held, and that returns to the queue after a timeout.
- **Runners are told apart in the results:** each `run_item` records which runner did it and how long it took, so
  speed can be compared per machine.
- **A runner outside the home network** reaches the server through the VPN (Tailscale). It needs only outgoing
  HTTPS to the server; nothing has to be opened towards it.
- **Each runner has a trust level** set by Boo: `home` or `guest`. A guest runner keeps files only in memory or in a
  cache that is wiped after each item, and a run or sample can be marked "home runners only". The office machines
  belong to the company, so they would be guests: private photos and texts would pass through them while a run is on.
  Whether that is acceptable, and for which samples, is Boo's call each time, not a default.
- **The GPU is shared and a runner is never reliable.** neolinux is meant to be on all the time, but it restarts,
  loses the network, and other programs use its GPU too (Ollama, for one). So the worker checks free GPU memory
  before it loads a model and waits when there is too little; a tool that dies or runs out of memory is restarted
  and the item retried a few times, then marked failed with the error; results are sent per item, so a crash loses
  at most the item in hand; and a run simply continues when a runner comes back.
- **Installing a tool on a runner** is `scripts/tools-setup` (in development `scripts/up` copies the tools over and runs it); the worker reports the tool
  versions it has, and the server gives a run only to runners with the same tool version.

## Parts

| Part | What it does | Built from |
|---|---|---|
| `Mosaic.Server` | API, scan of the archive, samples, runs and their queue, verification, scoring, thumbnails, live updates | ASP.NET Core, Npgsql + Dapper, DbUp, Serilog; NetVips (libvips, reads HEIC), ffmpeg and exiftool as programs |
| `Mosaic.Core` | The concepts and rules below, without web or database code, so they can be tested alone | plain C# |
| `Mosaic.Contracts` | The shapes the server, desktop and worker exchange | plain C#, shared by all three |
| `Mosaic.Worker` | Runs on any number of machines. Asks the server for work, starts the right tool, feeds it files, sends results back, one GPU tool loaded per GPU at a time | .NET generic host |
| `Mosaic.Desktop` | The lab: samples, runs, results on the media, verify, compare | Avalonia, CommunityToolkit.Mvvm, LibVLCSharp for video, later Mapsui for maps |
| `tools/<name>/` | One model or tool each | Python with `uv` (own locked environment per tool), or any program |
| Engines | Whole apps we borrow | Docker on neolinux, adapter in the worker |
| Database | Everything we know | Postgres 18 + pgvector, in Docker on lara |

Later, not now: `Mosaic.Web` for end users (stage 5 of the vision). It will be a second client of the same API.

## Concepts

| Concept | Meaning |
|---|---|
| Asset | One original file: content hash, media type, size, dates. Its paths can change, its identity does not |
| Region | The part of an asset something is about: a box in an image, a time range, a frame, a text passage. Empty means the whole asset |
| Tool | Something that can be run: a model, a program or an engine. Has a name, a version and settings |
| Sample | A saved set of assets: a fixed list or a query |
| Run | One execution of one tool with given settings over a sample. Kind: `experiment` or `archive` |
| Finding | What a tool said about a region in a run: "a face here, score 0.93, this embedding". A model's guess |
| Fact | What a person said about a region: "this is a face", "this is Maa", "no face here", "not sensitive". Human verified |
| Person | Someone or some pet we name. Facts point at persons; findings only suggest them |
| Derived file | A file we made: thumbnail, face crop, frame, extracted audio. Kept outside the archive |

Three rules make the vision's promises hold:

1. **Findings belong to a run; facts belong to nobody.** Deleting an experiment removes its findings and derived
   files and leaves every fact in place (L8, V-rules). Confirming a finding copies its region and meaning into a
   fact; rejecting it writes a "no" fact.
2. **Scoring is findings against facts.** For any run the core counts, on the assets that have facts: found and
   right, found and wrong, missed (boxes matched by overlap), and for names: right person, wrong person. The compare
   view shows these numbers and the files behind each number (L5, V4).
3. **Views read facts first, then the findings of the run that was promoted** for that kind of thing. So a new
   model never overwrites a correction, and "verified" or "guess" is known for every item on screen (V3).

**Text** is every text we can get, whatever its origin: a text file, a chat or SMS export, speech from a video,
writing in a photographed diary page. All of it ends up as text on a region (facts or findings), and one search
covers it. An importer splits a chat export into messages with sender and time.

### Facts are never lost

Verified data is the most valuable thing Mosaic holds, because it costs our own evenings. Four layers protect it:

1. **Facts are only added, never changed or removed.** A correction is a new fact that replaces the old one; "undo"
   is a new fact too. The whole history stays, and no bug in an update can damage old facts.
2. **No run, tool or engine can touch them.** Only a person's action in the app writes a fact. Deleting an
   experiment, a tool or even every finding leaves all facts in place.
3. **A second copy as plain files.** Every fact is also written as one JSON line to a folder outside the database,
   with the file's content hash and the region, not a database number. So the facts can be read without Mosaic and
   loaded into an empty database, and they still fit the photos if paths or the schema change.
4. **Backups.** The database and the facts folder are on lara and go into lara's existing backups. A restore test
   ("empty database, load the facts files, all facts are back") is part of the test suite.

## Main tables

`asset`, `asset_path`, `sample`, `sample_asset`, `tool`, `runner`, `run`, `run_item` (one row per asset per run: waiting,
working, done, failed, with error and timing; this is the queue and the progress at once), `finding` (run, asset,
region, kind, score, data as JSON), `finding_embedding` (per model, pgvector), `person`, `fact` (asset, region,
kind, value, person, who, when, from which finding), `derived_file`.

No second database, no queue product, no search engine. Postgres does the queue (`FOR UPDATE SKIP LOCKED`), the
vectors (pgvector) and later the text search.

## The tool contract (kept minimal on purpose)

A tool is a folder:

```
tools/insightface/
  tool.json        name, version, what it reads (image), what it finds (face), needs GPU and how much, settings
  pyproject.toml   its own dependencies, locked with uv
  main.py          the leaf
```

The worker starts it once (`uv run main.py`) and talks to it over standard input and output, one JSON object per
line: a request names a local file and the settings, the answer is a list of findings (kind, region, score, data,
optional embedding, optional derived files). The model stays loaded between files. No ports, no registration, no
shared environment; a tool that crashes is restarted and the item is retried.

- **Python only here.** If a model is plain ONNX and its pre- and post-processing is small, it can be a C# leaf
  instead. We do not port a model's Python code just to avoid Python.
- **An engine or service** (Immich, Ollama) is used through an adapter in the worker that calls its API and turns
  the answer into findings. For the rest of the system it is a tool like any other, and it can be scored like one.
- This contract is designed from the face tools only. Expect one redesign after the NSFW tool and the first
  video or audio tool; only then call it stable.

## Faces: the first experiment

Candidates for the first comparison (versions and licences to be checked when each is added):

| Tool | How it is reached | Why |
|---|---|---|
| InsightFace `buffalo_l` (detector SCRFD + recogniser ArcFace) | Python leaf on neolinux | The usual strong baseline. Weights are for non-commercial use, which fits us |
| Immich as an engine | Immich on neolinux with the sample as a read-only external library; adapter reads its faces and people | Our baseline: what a whole, popular app gives, including its grouping into people |
| A second model family (for example YuNet + SFace, or RetinaFace + FaceNet via DeepFace) | Python leaf | A real alternative, so that "compare" compares something |

No Google Photos baseline: there is no Takeout, and our own verified set is the only yardstick we need.

**First sample:** `fenykepek/kumplisagok/2004` (928 photos), the earliest year of our own photos. A recent year
(2024 has about 8,300) follows as a second sample, because the hard part for face models is the same person 20
years apart, and old compact-camera photos against phone photos.

Grouping faces into people is its own tool (reads embeddings, writes "these belong together" findings), so grouping
methods can be compared too. Tuning a model on our facts (V5) comes after stage 2.

**NSFW next** (the second kind of tool): candidates are NudeNet (finds body areas, gives regions), a small
classifier such as Marqo `nsfw-image-detection-384` or Falconsai `nsfw_image_detection`, and a score computed from
CLIP embeddings once those exist. Facts of kind "sensitive: yes/no" make these scoreable in the same way.

## Desktop app

One window, five places:

1. **Samples**: make one from a folder, a random pick, a year, or by hand. A thumbnail grid.
2. **Runs**: start a tool on a sample with settings; see progress, speed, failures; stop, resume, delete, promote.
3. **Results**: the photo with its boxes and labels (later the player with its transcript), switchable per run.
4. **Verify**: one finding at a time or a grid of face crops, the uncertain ones first; keys for yes, no, name,
   skip. Built for speed.
5. **Compare**: two runs side by side on the same files, the score table, and "show me where they differ".

Live updates come from the server as a stream of events (SSE). The app keeps a thumbnail cache on disk.

## Steps (stage 1 and 2 of the vision)

Each step ends with something Boo can see and use. The steps are cut into tasks in `plan.md`.

| # | Step | Seen on screen |
|---|---|---|
| 1 | Server with Postgres, scan of a sample folder (about 500 photos), thumbnails; desktop grid | Our photos in our app |
| 2 | Worker and the InsightFace leaf, a run on the sample, findings stored | Boxes on the photos, arriving while it runs |
| 3 | Persons and facts; the Verify place | A first verified set after one evening |
| 4 | A second face tool, scoring, the Compare place | Two tools with numbers on our own faces. **Stage 1 done** |
| 5 | Grouping as a tool; delete an experiment; promote a run | People suggested, then confirmed |
| 6 | The NSFW tool; then fix the tool contract from what three tools needed | A sensitive filter in the grid. **Stage 2 well under way** |
| 7 | Deploy on lara and neolinux for real (until here one machine is enough), larger samples | Runs that survive a night |

After that the vision's stage 3: promote to the whole archive, text and speech tools, search.

## Left out until something hurts

Kubernetes, Temporal, NATS, an object store, a separate vector or search engine, a metrics stack, a plugin registry,
user accounts (one token on the LAN is enough), the web page, a general workflow graph (a run is one tool; a tool
that needs another tool's findings says so in `tool.json`).

## Repository layout

```
src/Mosaic.Core/  src/Mosaic.Contracts/  src/Mosaic.Server/  src/Mosaic.Worker/  src/Mosaic.Desktop/
tools/<name>/     tests/     deploy/ (compose for lara, compose and unit for neolinux)     docs/
```

## Existing pieces to look at

- `pikore` repo: scanner, thumbnail and metadata code in C#, and `DISCOVERIES.md` (pgvector with Npgsql, Avalonia,
  DbUp, Testcontainers quirks). Ideas and snippets, not a base.
- `kumpli-lab`: the same server pattern (C#, Postgres, SSE, deploy on lara through the `server` repo).
- `code_local/file-date-sorter`: 18 filename date patterns from our real files, for "the real date of a file".
- `code_local/duplicated`: duplicate finder.

## Language

Our target language is **Hungarian**; anything else is rare. Speech, handwriting and text tools are chosen and
scored on Hungarian first, text search uses Postgres' Hungarian rules and ignores accents on request, and meaning
search needs a multilingual model that is good at Hungarian.

## Platform

The latest .NET (11 at the time of writing) for all C# projects (decision 20).

## Open points

**May private files pass through the TD-Office machines** as guest runners? Not yet, to be decided later and
   done very carefully (decision 19). Until then only home runners exist.
