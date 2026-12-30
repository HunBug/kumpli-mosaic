# Decisions

Add new rows; don't delete old ones. If a decision changes, add a row that says which one it replaces.

## Decided

| ID | Date | Decision | Why | By |
|---|---|---|---|---|
| 1 | 2026-12-29 | One project: Kumpli Mosaic. PiKoRe is closed and kept as a reference | Same idea twice; Mosaic has the broader scope and no code to carry | Boo, on an AI recommendation |
| 2 | 2026-12-29 | Code and code architecture start from scratch | Boo's wish | Boo |
| 3 | 2026-12-29 | Universal: all media types, and all the things we want to do with them | The point of the project | Boo |
| 4 | 2026-12-29 | Lab first: the first usable version is the experiment loop (sample, run, look, compare, promote). Search and daily views grow out of it | Boo's choice among find, browse, faces and lab | Boo |
| 5 | 2026-12-29 | Boo is the only user at first, on a desktop. Maa joins when a view is pleasant enough | Boo's choice. Answers open question 7 and part of 3 | Boo |
| 6 | 2026-12-29 | Our UI, our catalog and our glue; underneath, reuse as much as possible, including whole apps as hidden engines. Rules in `vision.md` | Boo's wish: full control on the surface, little built by ourselves | Boo |
| 7 | 2026-12-29 | The project is for the result and as an AI playground. Not for learning a stack or practising infrastructure; AI writes most of the code | Boo's choice. Narrows open question 2: pick the stack that gives results fastest | Boo |
| 8 | 2026-12-29 | The lab is the means; the end is a good memory browser that we use. We look for the best tools and engines and build our own where needed | Boo | Boo |
| 9 | 2026-12-29 | First experiment: faces. Human-verified results are kept apart from model guesses and form a validated dataset, used to score models and later to tune them | Even Google Photos makes many mistakes; we may do better | Boo |
| 10 | 2026-12-29 | An NSFW detector is the second kind of tool, wanted soon | Boo | Boo |
| 11 | 2026-12-29 | Desktop app for Boo, lab and admin. A web page for end users comes later. Answers open question 3 | Web pages have inconveniences and limits for this kind of work | Boo |
| 12 | 2026-12-29 | No cloud models, for now. Answers open question 9 | Boo; may change later | Boo |
| 13 | 2026-12-29 | Mosaic stands alone, not part of Kumpli-Lab. Connectors maybe later. Answers open question 1 | Boo | Boo |
| 14 | 2026-12-29 | All text is read, from every source: text files, chats, SMS, speech turned into text, photographed diary pages. No source is left out as too private. Answers open question 5 | The main point is to reach, remember and search old memories in any form | Boo |
| 15 | 2026-12-29 | Core in C#. Python only where needed: on the leaves and for third-party AI tools. The desktop app may be any lightweight technology. Answers open question 2 | Boo | Boo |
| 16 | 2026-12-29 | GPU runners are configurable and there can be several. Besides neolinux, the TD-Office machines can be used sometimes | More and bigger GPUs when they are free | Boo |
| 17 | 2026-12-29 | First sample: our own photos under `fenykepek/kumplisagok`, starting with an early year (proposed: 2004, 928 photos). Answers open question 6 | They focus on Boo and Maa, with many other people | Boo |
| 18 | 2026-12-29 | No Google Photos baseline. Our own verified set is the yardstick. Answers open question 10 | No Takeout exists, and Boo does not like their results | Boo |
| 19 | 2026-12-29 | Private files on the TD-Office machines: not yet. To be decided later and done very carefully. Until then only home runners | Company machines | Boo |
| 20 | 2026-12-29 | The latest .NET version. Answers open question 12 | Boo | Boo |
| 21 | 2026-12-29 | Hungarian is the target language; others are rare. Answers open question 13 | Boo | Boo |
| 22 | 2026-12-29 | neolinux is meant to run all the time and its GPU may be used freely, but runners must cope with restarts, network loss and other programs using the GPU. Answers part of open question 11 | Boo | Boo |
| 23 | 2026-12-29 | Immich may run as a hidden engine and serves as the baseline for faces. Answers the rest of open question 11 | Boo | Boo |
| 24 | 2026-12-29 | lara is the central server and orchestrator; neolinux does the heavy lifting, so most engines and all model tools run there | Boo | Boo |
| 25 | 2026-12-29 | Built as proposed and now in the code: P1, P2, P4, P5, P6, P7 (without trust rules yet), P8, P11 (boxes only), P12. They count as decided unless Boo objects | First implementation session | AI, for Boo to confirm |
| 26 | 2026-12-29 | Metadata is read with MetadataExtractor in-process, not exiftool; pictures through the system's libvips, not the bundled one. Changes P14 | One process less; the bundled libvips cannot read phone HEIC | AI |
| 27 | 2026-12-29 | Tools get photos upright, as JPEG, longest side 2048, and regions are fractions of the picture. In the draft tool contract | So a box means the same for every tool and every size, and HEIC needs no support in tools | AI, for Boo to confirm |
| 28 | 2026-12-29 | Fact kinds so far: `face` and `person`, each with answer yes, no or withdrawn. A new kind is added on purpose in `Mosaic.Core/Facts.cs` | Start with what the first experiment needs | AI |
| 29 | 2026-12-29 | The desktop app asks the server again every 1 to 2 seconds while a place is open, instead of an event stream (SSE). SSE comes when asking again hurts | Much less to build and to go wrong; fast enough for one user | AI, for Boo to confirm |
| 30 | 2026-12-29 | A guess is drawn dashed in amber, a verified box solid in green, on every screen | Vision V3: always see what is verified | AI, for Boo to confirm |
| 31 | 2026-12-29 | Embeddings are kept in one pgvector column without a fixed length, with the model's name beside it. Indexes are added per model when search needs them | Each model has its own length; nothing searches yet | AI |
| 32 | 2026-12-30 | The second face tool is YuNet + SFace from the OpenCV model zoo (`tools/yunet`). It looks at each photo in two sizes (640 and 1600) and merges the answers, because YuNet misses very large and very small faces at one size | Boo asked for a second good detector to see where two disagree. Another model family than InsightFace, free licences (MIT, Apache 2.0), tiny, fast on the CPU. Stronger candidates for a third: a YOLO face model, Immich | AI, for Boo to confirm |
| 33 | 2026-12-30 | The second tool needed **no change to the tool contract** | Task 4.2 asks to write down what had to change: nothing | AI |
| 34 | 2026-12-30 | Two runs are compared without facts: on the files both finished, boxes are paired by overlap (intersection over union, 0.4 or more is the same face, best pairs first, each box once). The same rule as scoring, in one place: `Mosaic.Core/BoxMatching.cs` | Boo: IoU is enough to catch the differences. One rule so "the same face" means the same in Compare and in the scores | Boo, AI |
| 35 | 2026-12-30 | A run stays one tool on one sample. "Several detectors at once" is done in the desktop app: every ticked tool gets its own run on the same sample, with the same settings | Keeps the queue, the scores and deleting simple; the runs are compared as any two runs | AI, for Boo to confirm |
| 36 | 2026-12-30 | In Compare everything is still dashed (all guesses): amber both found it, blue only the first run, pink only the second | Extends decision 30 | AI, for Boo to confirm |
| 37 | 2026-12-30 | Verified is always solid: green for "a face", red for "not a face". A guess stays dashed amber | Extends decision 30: a "no" from a person is verified too and must not look like a guess | AI, for Boo to confirm |
| 38 | 2026-12-30 | In Verify, naming a face adds two facts ("a face" and "this person"); "not a face" takes a name given before back; undo withdraws what the last key press added, after which the place is unjudged again. Judging never moves the tiles; the filter is applied only on load | Facts are only added, so undo is a fact too. A list that moves under the hands causes wrong answers | AI |
| 39 | 2026-12-30 | Face crops are made by the server (`/assets/{id}/crop`, a 192 pixel square, 1.6 times the box) and kept in the derived folder | The desktop app cannot hold a thousand large photos in memory to cut from | AI |
| 40 | 2026-12-30 | The Verify place does not ask the server again by itself (F5 does). The name written into facts is the desktop setting `User` (`MOSAIC_USER`), else the account name of the machine | The list must stay still while judging. Facts should say who stated them | AI |
| 41 | 2026-12-30 | The desktop app may use `Mosaic.Core` for concepts (fact kinds and answers), not only `Mosaic.Contracts` | One definition of the words instead of copies | AI |
| 42 | 2026-12-30 | A third answer for a fact: **ignore** (migration 0005). A place that is ignored counts neither for nor against a tool and is not asked again | Boo: "when there is so many small faces, crowd on the image, i don't want to judge all". Public face datasets do the same with "ignore" regions. Only the list of allowed answers grew; no fact changed | AI, to confirm |
| 43 | 2026-12-30 | The judging rules are written in `docs/judging.md`: the back of a head is not a face; of two boxes on one face one is right and one wrong; a bad box is corrected by drawing the right one | Boo asked what the common practice is. One written rule keeps the verified set consistent | AI, to confirm |
| 44 | 2026-12-30 | Differences of two runs are judged in **Verify**, not in Compare: Verify takes a second run and lists what the two disagree on; Compare opens it with J | One place and one set of keys for every answer, instead of two that drift apart | AI, to confirm |
| 45 | 2026-12-30 | A box a person draws over a tool's guess (overlap 0.4 or more) answers that guess, and the drawn box is the fact's region | "It is a face, but wrong box" then needs one drag, and the better box is kept for later training | AI, to confirm |
| 46 | 2026-12-30 | `scripts/up` starts everything and stops it again. A runner on another machine is reached over SSH: the script copies the published worker and the tools, and the worker talks to the server through that SSH connection (`-R`) | Boo asked for one script and for neolinux as a runner. The server stays on 127.0.0.1 with no token and no open port. This is the development way; task 7.1 (lara as the centre) is still to do | Boo asked; AI chose the way |
| 47 | 2026-12-30 | A Python tool that can use a GPU has two extras, `cpu` and `gpu`, in one lock file; `scripts/tools-setup` installs the one that fits the machine. The GPU build brings its own CUDA and cuDNN as Python packages | No CUDA installed by hand on a runner; the same folder works on the laptop and on neolinux | AI |
| 48 | 2026-12-30 | Every screen lists its keys and mouse moves at the bottom of the window (`Tips` of the view model). A new key without its tip is not done | Boo: "tips should appear on the screen, so I can learn these and don't have to ask again" | Boo |
| 49 | 2026-12-30 | One slider, "smallest face", in Compare and Verify hides smaller boxes. It only hides: nothing is stored, the boxes stay unjudged, and bulk answers act only on what is shown | Boo: thousands of tiny faces get in the way of the ones that matter | Boo asked; AI chose the way |
| 50 | 2026-12-30 | Grouping faces is done by the **server itself, in C#** (`Grouping.ByDensity` in `Mosaic.Core`, DBSCAN on cosine distance), not by a Python tool. The result is still a run (`group-faces`) with findings of kind `group`, so a grouping can be redone with other settings and deleted. The review of a run carries the newest grouping | A tool gets one file at a time; grouping needs all faces at once, and the contract has no shape for that yet. 1,186 faces take 0.3 s. A grouping tool in Python (HDBSCAN and others) can come later through the contract and write the same findings | AI, to confirm |
| 51 | 2026-12-30 | Starting values for grouping: faces at most 0.5 apart (0.6 for SFace), at least 3 together. Not tuned on our photos | 0.5 and 3 are what Immich uses for the same ArcFace model. On the 2004 run: 26 groups, 734 of 1,186 faces grouped, the largest 387; at 0.6 the largest jumps to 523, which looks like two people run together | AI, to confirm |
| 52 | 2026-12-30 | "Who is this?" compares a face with the faces already named (same embedding model, cosine distance, nearest first, nothing beyond 0.75). A named face is a finding whose place a person fact covers exactly. It is only offered under the name box; a number key takes it | Naming gets faster the more is named, with no training step. A face drawn by hand has no embedding and is not used yet | AI, to confirm |
| 53 | 2026-12-30 | The default tools (ticked in Runs when the app starts) are kept on the server, in a small `setting` table (migration 0006) | Boo: "it would be nice if we could set default face detectors". On the server, so every app sees the same | Boo asked; AI chose the way |
| 54 | 2026-12-30 | A second grouping method, Chinese whispers, beside density grouping. A grouping is scored on the pairs of named faces: right, wrongly joined, wrongly split. Two groupings of one run are held against each other face by face (groups paired by the faces they share) | Boo: "at least two grouping algorithms, so we can do similar differences tooling". Wrongly joined is the mistake that matters: Google Photos makes it most | Boo asked; AI chose the way |
| 55 | 2026-12-30 | Taking a face out of its group (X) is a mark in the app until the group is named; then a fact "this face is **not** that person" is written (person, answer no). On a face already named, X takes the name back and writes that fact at once | Boo: "I have to have the ability to remove mis-grouped faces". The "no" is kept because it is exactly what a later fine-tuning needs: faces that look alike and are not the same person | AI, to confirm |
| 56 | 2026-12-30 | Small faces are left out of a grouping (the slider's value when G is pressed), and lists can be ordered largest face first | Boo: "small boxes cause the most difficulty, we should do the easiest things first". On the 2004 run 113 of 1,186 faces are below 3 % of the photo | Boo asked; AI chose the way |
| 57 | 2026-12-30 | One run per kind of finding can be "the run the views use" (`run.kind = promoted`, ★ in Runs). A view shows facts first, then that run's guesses where nothing is said; what was rejected or ignored is not shown. Such a run cannot be deleted until that is taken back. So far only the large picture in Samples uses it | The rest of task 5.2. Nothing else is derived per run yet, so deleting an experiment has no files to clean | AI, to confirm |
| 58 | 2026-12-30 | The app has a Guide place, arranged by task. Its text is `docs/guide.md`, built into the app. A new feature is not done until its task is in the guide | Boo: "a quick guide tab in the app, arranged around tasks, so I don't have to ask you every time" | Boo |
| 59 | 2026-12-30 | Naming has a quick mode: **ask about one name** (`Q`), then answer face by face: yes (they), no (not they), not a face, ignore, later. "Not they" is a person fact with the answer no; the review carries it, and that person is not offered for the face again. The question holds for one group only | Boo: "opening the group, give a default name, and then with keys: yes (it is they), no (it is not they), skip (for later)… other options like not face" | Boo (the keys and details: AI) |
| 60 | 2026-12-30 | The name box lists the known names sorted by likeness to the face (nearest named face first, then persons with no named face); arrows pick, Enter takes | Boo: "choose from existing names too, sorted by similarity" | Boo |
| 61 | 2026-12-30 | Verify can show one person's named faces (the **Named** picker) to check them; X on a wrong one takes the name back. Lists can be ordered group by group, folder by folder (an asset carries its folder) | Boo: "how can i see, check the named faces?"; "easier for the annotator to see the faces grouped by the folders" | Boo |
| 62 | 2026-12-30 | One box over two faces is "not a face"; each face is then drawn by hand | The box is wrong as a face box, and two drawn boxes are what is true. Asked by Boo | AI, awaiting Boo |
| 63 | 2026-12-30 | Large photos zoom (wheel), move (right drag), go close-up to the face in question (C) and can be lightened (L); the small face pictures are lightened too. Done in the app on what is shown: no file, cache or tool input changes. Lighten is a levels curve (cut 0.5 % at both ends, stretch, lift the middle to mid grey), the same for all three colours | Boo: "zooming, panning, and (darkness, level) normalisation on the big previews, and maybe on the face boxes too" | Boo (how: AI) |
| 64 | 2026-12-30 | "Looks like a person": Verify lists the unnamed faces of the run nearest to that person's named faces (same model, cosine distance up to 0.75, nearest first) and asks "is this they?" for each. A guess from the server, never stored | Boo: "select Malac or Bogar, and show all the recommended, non tagged faces" | Boo (the bar 0.75: AI) |
| 65 | 2026-12-30 | A line and a bar show how far the current group is; asking about a name stays in its group when the group is done, and says so in green | Boo: "make it more obvious… how many faces belong to this group, and show the progress" | Boo |
| 66 | 2026-12-30 | The tips bar can be hidden with F1 (it is on when the app starts) | The tips had grown so long that a small window left no room for the photo. Changes how rule "tips on every screen" is applied; awaiting Boo | AI, awaiting Boo |
| 67 | 2026-12-30 | **No NSFW filter, hiding or blur.** Task 6.1 becomes "labels for what is seen of a body": what, where, and a level. Replaces the filter part of 6.1 | Boo: "we do not need filters, skip, etc, these are my own photos, and i will see these"; "more labels or categories under the NSFW" | Boo |
| 68 | 2026-12-30 | The first labeller is NudeNet's detector (320n, in the `nudenet` package, AGPL-3.0), run locally on the CPU as `tools/nudenet`. 16 labels with boxes; faces left to the face tools | It is the one small local model that gives body parts with boxes, which is what "reasons" need. Its licence is fine for private use; it matters if Mosaic is ever given to others | AI; Boo said yes on 2026-12-30 |
| 69 | 2026-12-30 | The levels none / mild / nude / explicit are ours, set on top of the model's labels (table in `tools/nudenet/main.py`). There is no age-style rating (14+, 18+): no local model gives one that could be trusted | Boo asked for a ranking; this is the honest version of it | AI; Boo said yes on 2026-12-30 |
| 70 | 2026-12-30 | A tool's label is `data.label`; Results shows it on boxes, in the tile corner (whole photo) and as a filter | So any future labeller shows up without new code in the app | AI; Boo said yes on 2026-12-30 |
| 71 | 2026-12-30 | A third kind of fact, `present`: "this person is in this photo" with no face seen. About the whole photo, needs a person, a region is optional. Set by hand in Verify (A) | Boo: "mark pictures with persons, even when there is no face… with manual tagging" | Boo (the shape: AI) |
| 72 | 2026-12-30 | Added to the plan: 6.3 a real second opinion for grouping, 6.4 scale to 100,000 faces, 6.5 Verify over several runs, 6.6 video first step | Boo: "all your not in the plan yet… good ideas"; "we can think soon on the video support too" | Boo |
| 73 | 2026-12-30 | Any model may be used whatever its licence, because Mosaic is for private use only. Each model's licence limits are written down in `borrowed.md` ("Licence limits"), so they are known if that ever changes | Boo: "we can use anything, it is 100% private use, but we can note this somehow, the license limitations" | Boo |
| 74 | 2026-12-30 | Body parts with boxes plus a classification with several labels is the shape wanted for what is seen of a body | Boo: "body parts, and classification with multiple labels is fine" | Boo |
| 75 | 2026-12-30 | Above 20,000 faces grouping does not compare every pair: faces are sorted into cells (k-means, about the square root of their number) and compared within the 12 nearest cells. Nearly all neighbours are found, not surely all. Up to 20,000 it stays exact | Every pair at 100,000 faces would take many minutes; a group hangs together through many neighbours, so a few missed pairs change little. Checked in a test against the exact way | AI; Boo said yes on 2026-12-31 |
| 76 | 2026-12-30 | Scale is measured, not guessed: an opt-in test makes a run of made-up faces and times server and app (`MOSAIC_SCALE_FACES`). The app keeps loading a whole run until the numbers say it must not | At 100,000 faces loading everything takes 2.5 s; rewriting Verify to pages would have cost a lot and bought nothing yet | AI; Boo said yes on 2026-12-31 |
| 77 | 2026-12-31 | A rough number of look-alikes is enough: from about 20 waiting faces "there are plenty", and about 100 found for a person is enough for a round of judging. Finding every match comes later | Boo: "when we have, lets say 20+, face recommendations, then we know there are plenty… when we find 100 for one face, then it is already enough to a judgement etap" | Boo |
| 78 | 2026-12-31 | Tools may be added and run before anything uses their data. First three: a whole-photo embedding (SigLIP 2 ViT-B/16, picked because its word half knows many languages, Hungarian among them, and Immich publishes it as ONNX), plain photo numbers with a difference hash, and age / sex from InsightFace's own small model | Boo: "what else model can we add for the night run? even if it doesn't have proper UI, just runs, so we will have some ready data for later processing" | Boo (which models: AI) |
| 79 | 2026-12-31 | What a labeller says (NudeNet, and any later tool that gives labels) must be verifiable and fixable like faces: right / wrong, corrected, added by hand | Boo: "we should support the nudenet, and any other net verification, fixes, i already see many mistakes" | Boo |

## Proposed (AI), to confirm while building

Details in `architecture.md`. P3 of the first list (a first slice with search over all four types) was dropped after
decision 4.

| ID | Proposal | Replaces |
|---|---|---|
| P1 | One Postgres with pgvector for everything: catalog, queue, findings, facts, vectors, later text search | PiKoRe's SQLite + Postgres (D-001) |
| P2 | No Kubernetes, Temporal or NATS; the queue is a table | Mosaic `02` and `04` |
| P4 | A finding or fact can point at a region of a file (box, time range, text passage), not only the whole file | - |
| P5 | Findings (model, belong to a run) and facts (human, belong to no run) are separate. Facts win, and survive the deletion of any run | - (Mosaic contract 6) |
| P6 | Desktop app in Avalonia, talking only to the core's API | PiKoRe D-016 kept; answers the rest of open question 3 |
| P7 | Three C# programs: server on lara, worker on any number of machines, desktop on the laptop. Runners announce what they can do and have a trust level (`home` or `guest`). Workers and desktop need no mounts and no database access | Answers open question 4 |
| P8 | A tool is a folder with `tool.json` and its own environment (`uv` for Python), started by the worker and spoken to over standard input and output, one JSON object per line | PiKoRe's HTTP plugin protocol (D-002, D-021) |
| P9 | Engines and services (Immich, Ollama) are reached through an adapter in the worker and count as tools | - |
| P10 | The tool contract stays minimal and is fixed only after three real tools (two face tools and NSFW) | Framework first, in both old plans |
| P11 | Scoring is findings against facts, done by the core; the compare view shows the numbers and the files behind them | - |
| P12 | Facts are only ever added (a correction is a new fact), no run or tool can touch them, they are also written out as plain JSON lines files keyed by content hash, and a restore from those files is tested | - |
| P13 | First face tools to compare: InsightFace `buffalo_l`, Immich as an engine, one other model family | - |
| P14 | Images through libvips (NetVips, reads HEIC), video through ffmpeg, metadata through exiftool; Npgsql + Dapper + DbUp as in PiKoRe | PiKoRe's ImageSharp and MetadataExtractor |

## Open questions

1. **How does Mosaic relate to the Kumpli-Lab hub?** The hub already catalogs a small archive collection and has a blob
   store, and its proposed Milestone 5 includes thumbnails and a gallery. Suggestion (AI): Mosaic stays its own app with
   its own database and sends the hub only events and status; the hub's gallery idea then moves here. Decide this first,
   otherwise the same thing gets built twice again.
2. **Language.** C# core with Python for models (both old plans), or Python throughout? Answered by decision 15.
3. **UI.** A web page (reachable by Boo and Maa on any device), or a desktop app (PiKoRe chose Avalonia)?
   Answered by decision 11; technology proposed in P6.
4. **Where it runs.** The archive is on lara, the GPU (RTX 2060 Mobile) is in neolinux. How do files reach the GPU?
5. **What is "text"?** Which sources count: documents, notes, chat exports, diaries? Some are very private.
   Answered by decision 14: all of it.
6. **Which sample** of the archive to start with? Now: about 500 photos with many known faces.
7. **Does Maa use it from the first version?** That affects the UI and how private items are handled.
   Answered by decision 5: no.
8. **Which experiment first?** Answered by decision 9: faces.
9. **May a run ever use a cloud model,** when Boo chooses it for a sample? Or never? Answered by decision 12.
10. **Is there a Google Photos Takeout** to use as a baseline for faces? Answered by decision 18: no.
14. **May private files pass through the TD-Office machines** as guest runners, and for which samples? Still open
    (decision 19).
11. **Is neolinux on all the time,** and may Immich run on lara as a hidden engine? First half answered by
    decision 22; Immich on lara is still open.
12. **Which .NET version** (suggestion: the same as Kumpli-Lab)? Answered by decision 20.
13. **Which languages** are in the archive (for speech and text tools)? Answered by decision 21.
