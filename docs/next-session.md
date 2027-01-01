# Starting the next session

Written on 2027-01-01 at the end of a long session, for an AI session that starts with no memory of it. The
prompt to paste is at the bottom; everything it relies on is in this repository.

## What to read, in this order

1. `AGENTS.md`: the rules. New at the top: **Quality first**. New further down: **Working habits**.
2. `docs/status.md`: where the work stands, what is next, what was never tried on real photos.
3. `docs/plan.md`, tasks **6.1**, **6.1c** and **7.1**: what is built and what is open in each.
4. `docs/decisions.md`, rows **79 to 88**: the last two days.
5. `docs/guide.md`: what Boo does in the app, by task. The Labels sections are the newest.
6. `docs/coding.md` before writing code.

## The state in a few lines

- Boo and the AI built a lab over the family photos: scan, samples, tools run on a GPU machine, and places in a
  desktop app to judge what the tools say. Faces work well and Boo has named nearly everyone on 2004.
- The last two days were about NSFW labels. NudeNet is weak. Boo asked for whole-photo classifiers, judging tools,
  then a model of our own. All of that is built. He has given 518 levels on the 2008 sample.
- Built on the last day and **not tried by Boo yet**: our own level model (key `T` in Labels), the order "Most
  useful first", the large SigLIP 2 tool (`siglip-so400m`), the `animals` tool, the picture lanes in the app.
- `main` is three commits ahead of GitHub. Boo pushes, or says when to.

## What Boo asked for last, and is waiting on

1. **Runs that go on by themselves** while we build ("an independent runner"). Two ways are written in
   `docs/status.md`, Next 1. He has not chosen. **Ask him first**; way A changes lara and neolinux and is task 7.1.
2. **Other models**: a vision-language model without refusals, and Meta's Sapiens. What is believed about their
   size is in `docs/status.md`, Next 3. Nothing is tried. He asked whether the TD-Office machine with its RTX 3090
   is needed: it is not for a first try, and private files there are still forbidden (decision 19).
3. **Pets**: naming on animal boxes is not built (Next 4).

## How to work with the machines

- Everything runs from the laptop: `scripts/up` builds, updates neolinux over SSH, starts database, server,
  runners and app, and stops them all when it ends. `scripts/up --no-app --local` runs without the app.
- The archive is mounted read-only from lara. neolinux has an RTX 2060 with 6 GB.
- `scripts/dev test` runs all tests (137). They use their own databases in containers, never Boo's.
- A first start after new tools downloads model files on each machine (the last ones: 1.7 GB).

## The prompt

Paste this into the new session, started in the folder of this repository:

```
We continue Kumpli Mosaic, our private project (I am Boo). You have no memory of the earlier sessions; the
repository holds everything.

Read first, in this order: AGENTS.md (all of it: "Quality first" and "Working habits" are new),
docs/next-session.md, docs/status.md, then tasks 6.1, 6.1c and 7.1 in docs/plan.md and rows 79 to 88 of
docs/decisions.md. Read docs/coding.md before you write code.

Then tell me in a few lines where we stand and what you would do first, and ask me the one open question:
how long runs should go on by themselves (the two ways are in docs/status.md, Next 1).

How I want to work: I give several wishes at once; build them, test them, commit each finished step, and
tell me plainly what you did not try. Quality comes first, not speed: the most capable model first, and warn
me when a photo takes about 10 seconds or more. Do not push unless I say so. Never open or describe the real
photos; counts and timings are fine. My database on this laptop holds my real scans and all my answers:
never wipe it.
```
