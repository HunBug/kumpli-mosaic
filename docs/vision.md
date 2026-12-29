# Vision

Rewritten on 2026-12-29 after Boo's answers to four questions (see `decisions.md`, rows 4-7). It replaces the merged
vision written earlier the same day. The older Mosaic and PiKoRe texts are in `archive/`.

## In one sentence

Mosaic is **our own AI lab on top of our own memories**: a place where Boo can point any model or tool at a piece
of the archive, see what it finds, compare it with another one, and keep what is good, so that the archive
step by step becomes searchable, explorable and surprising.

The lab is the means, not the end. We look for the best tools and engines, and build our own where none is good
enough, because we want to **use** what they produce: a good memory browser for Boo and Maa.

## Why lab first

- New models appear every month. The lasting need is not "face recognition" but "try the new thing on our files
  tonight and see if it is better".
- The lab is where results are made. Search, timeline and albums are views over results the lab has already
  produced, so they come almost for free later.
- Both earlier attempts built machinery and stopped before anything could be used. The lab is therefore defined
  below by what Boo does with it, not by its parts. A lab without a result on the screen is not a lab.

## Who it is for

| Who | Role | When |
|---|---|---|
| Boo | Builds it, operates it, the only user at first. Works in a **desktop app** (lab and admin). Rough edges are fine | From the first version |
| Maa, and Boo as an end user | Use the finished views in a **web page**: find, browse, rediscover, name people | Later, when a view is pleasant enough |
| AI coding agents | Write most of the code | Always; the goal is the result, not learning a stack |

## What it works on

20+ years and several TB of photos, videos, audio and text. The archive stays where it is, read-only.

| Type | Examples | What can be got out of it |
|---|---|---|
| Photo | phone and camera photos, screenshots, scans | date, place, faces, objects, text in the image, captions, quality |
| Video | phone clips, old family videos, timelapses | the same on frames, plus scenes, speech, sound, highlights |
| Audio | voice notes, recordings, the sound of videos | transcript, who spoke, sound events, mood |
| Text | notes, documents, chats, SMS, diaries; also speech turned into text and writing in photos | full text, meaning, people, dates and places mentioned |

Things that belong together should end up linked across types: a trip's photos, its videos, a voice note and the
diary page.

## The core loop

```
pick a sample -> run something on it -> look at the results -> compare and judge -> promote to the whole archive
```

Everything in the first version serves this loop. Everything after it reuses what the loop produced.

## Use cases

### 1. Lab (first)

| # | Boo wants to | So that |
|---|---|---|
| L1 | Pick a sample: "200 random photos from 2014", "these 10 videos", a folder, a saved search | Experiments are quick and cheap |
| L2 | Run a model, a tool or a whole engine on the sample, with chosen settings | He sees what it can do on our files, not on a demo |
| L3 | Watch results arrive while it runs, and stop it when they look wrong | No blind multi-hour runs |
| L4 | See each result on the media itself: boxes on the photo, transcript next to the player, caption under the picture | He can judge it at a glance |
| L5 | Put two runs side by side on the same files: where they differ, how long they took, how much GPU memory | He can choose between them |
| L6 | Mark results good or bad, and keep a small set of files with known right answers | Later runs can be scored, not only looked at |
| L7 | Add a new tool in an evening | A model released today can be tried today |
| L8 | Delete an experiment with everything it made, in one step | Experimenting never leaves a mess |
| L9 | Promote a run: "do this for the whole archive", in the background, resumable | A good experiment becomes lasting knowledge |
| L10 | Let an LLM or agent work with the results ("which clips have Maa laughing?") | New kinds of AI can be tried on our own data |

### 2. Verify (with the lab, from the start)

Even Google Photos gets many faces wrong. We do not just accept what an algorithm finds.

| # | Boo wants to | So that |
|---|---|---|
| V1 | Confirm or reject what a model found: "yes, this is Maa", "no, this is not a face" | The catalog knows what is checked and what is only a guess |
| V2 | Go through many of them quickly, the uncertain ones first | An evening of checking gives a large verified set |
| V3 | See everywhere whether something is human verified or a model's guess | He knows what to trust |
| V4 | Use the verified set as the answer key for every later model | "Better" becomes a number, on our own faces |
| V5 | Later, tune or train a model on the verified set | We can do better than a general model on our family, pets and old photos |

The verified set is ours for good. It outlives every model and engine.

### 3. Find

- By person, pet, time, place, object, spoken or written words, and combinations.
- By meaning: "cosy", "rainy street", "celebration". Similar to this photo.
- Across all four types with one search. Saved searches as living albums.

### 4. Correct

- Name and merge people, fix labels, add notes and meaning. What a person says always wins over a model.
- Hide or set apart what should not show up everywhere: a sensitive-content (NSFW) score on every photo and
  video, with a filter in every view. Wanted early.

### 5. Browse and rediscover

- A fast timeline. "On this day", forgotten gems, cosy moments, "surprise me".

### 6. Curate and create

- Albums, best of a day, trip or year, print candidates, export packages.
- Highlight reels, monthly clips, trip recaps, mood collections.
- Restoration and upscaling of old family videos, always as new files.

### 7. Operate

- See what is running, what failed and why, and how much disk and GPU it uses. Retry, pause, cancel.
- Know for every result where it came from: source file, tool, version, settings, time.

## Ours on the surface, borrowed underneath

What must be ours, because it is the product:

- **The UI.** One Mosaic look and one place to go. Boo never has to open another app's interface for daily use.
- **The catalog.** Our own record of every file, every result, every run and every correction. It is the source
  of truth; nothing else is.
- **The glue.** Which tool runs on what, in which order, and what happens with the result.

What should be borrowed, whenever something good exists:

- **Whole apps as engines** (for example Immich for photo ML, a document system for text). They run hidden behind
  Mosaic; we read their results into our catalog.
- **Services, libraries and models**: database, search, media tools, speech, faces, vision and language models.
- **UI parts**: component libraries, players, maps, grids, viewers.

Rules for anything borrowed:

1. It sees the archive read-only.
2. What it finds is copied into our catalog, with a note of where it came from. Mosaic keeps working from the
   catalog alone.
3. It can be removed or swapped without losing results or corrections.
4. An engine is itself something the lab can test: "Immich's faces against model X" is a normal experiment.
5. Its licence is written down when it is added.

## Principles

1. **Originals are sacred.** The archive is read-only. Everything we make is stored elsewhere.
2. **Every result can explain itself:** source file, tool, version, settings, time.
3. **Results show up early.** Long runs give usable partial results and can be stopped and resumed.
4. **People beat models.** Automation never silently overwrites a correction. Verified and guessed are always
   told apart.
5. **Everything is replaceable.** A new model adds results next to the old ones, which stay comparable.
6. **Local only, for now.** No model in the cloud and nothing leaves our machines. This may be opened later by an
   explicit decision.
7. **Use before build.** A new part is added when an experiment needs it, not before.
8. **Fits our hardware.** It must be useful with one small GPU (6 GB) and files on another machine.

## What comes in which order

| Stage | Boo can | It is done when |
|---|---|---|
| 1. First experiment: faces | Run a face model or engine on a small sample, see the faces on the photos, confirm or reject them | There is a first verified set, and he knows how good that model is on our photos |
| 2. Lab | Do the whole loop L1-L8 and V1-V4 with several tools; a second kind of tool, the NSFW detector, comes here | He has chosen between two face tools by their score on the verified set |
| 3. Whole archive | Promote runs (L9) and search what they produced | He finds a specific old memory faster than by browsing folders |
| 4. Daily views | Timeline, people, rediscover, in the desktop app | He opens it without a reason |
| 5. Web page, Maa | The same views in a browser, usable without help | Maa finds something on her own |
| 6. Create | Reels, albums, prints, restoration | Something made by Mosaic is shown to someone else |

Each stage must be in use before the next one starts.

## Not goals

- A commercial or multi-user product, social sharing, permissions.
- Replacing phone backup, or taking in files from phones in real time.
- Moving, renaming or reorganising the archive.
- Writing ourselves what a good existing tool already does.
- Infrastructure for its own sake. Homelab practice and learning a language are not reasons to add something.
- Training models from nothing. Tuning an existing model on our verified set is wanted, but later (V5).
- Being part of the Kumpli-Lab hub. Mosaic stands alone; connectors may come later.
- A web page in the first stages. The desktop app comes first.

## Text means all text

Every text we can reach is read and made searchable, whatever its form: text files, chat and SMS exports, speech in
videos and voice notes, handwriting or print in a photographed page. Nothing is left out as too private; this is a
private system built to reach exactly these memories.

## Open points

None in the vision. Open points of the build are in `architecture.md` and `decisions.md`.
