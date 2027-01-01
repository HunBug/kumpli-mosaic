# Working on Kumpli Mosaic

For every AI coding session (Claude Code, Codex or other). Read this first, every time.

Mosaic is a private project of Boo and Maa: our own AI lab over our family archive, growing into a memory browser.
Boo decides; AI writes most of the code. Boo is not a native English speaker: write docs and messages in short,
plain sentences.

## Quality first (Boo, 2027-01-01)

**Good results come first. Not speed, not size, not convenience.** Boo builds this because mainstream tools make
compromises and leave the fixing to the user. So:

- Try the **most capable** model, method and settings first, even when slow. That gives the baseline. If it is
  not good enough, smaller ones are not worth a look. If it is good, a faster one can be tried against it.
- Never pick the small variant "to start with" because it is quicker to download, run or wire up. If the best
  one cannot be used (no memory, no ready file, a licence), say so and name what was used instead.
- **Warn Boo and let him decide** when something will take about 10 seconds or more per photo, or needs a machine
  we do not have. Do not decide for him by choosing the fast one.
- When reporting a model, say which size it is and what larger ones exist.

## At the start of a session

1. Read `docs/status.md`: where the work stands and what is next.
2. Read the task you will work on in `docs/plan.md`. Work on **one task** per session unless Boo says otherwise.
3. Read `docs/coding.md` before writing code.
4. Look things up when needed, don't guess: `docs/vision.md` (why), `docs/architecture.md` (how),
   `docs/decisions.md` (what is settled).

## At the end of a session

1. Everything builds and all tests pass. If not, say so plainly in `docs/status.md`.
2. Update `docs/status.md`: what was done, what is next, what is broken or unfinished.
3. Tick the task in `docs/plan.md` only when its "done when" is really true and you have seen it yourself.
4. New decision or changed decision: add a row to `docs/decisions.md`. Never delete or rewrite old rows.
5. Something surprising about a library or tool: add it to `docs/discoveries.md`.
6. Commit when Boo asked for it. Never push unless Boo asks: the repository has a remote (GitHub), and pushing is his step.

## Red lines (never, without asking Boo first)

1. **Never write to, move, rename or delete anything in the archive.** Code opens archive files read-only. Tests
   prove it.
2. **Never put real family data in git:** no photos, faces, names, texts, face crops, embeddings, database dumps or
   screenshots that show them. Tests use the made-up files in `tests/fixtures/`.
3. **Nothing leaves our machines.** No cloud model, no telemetry, no upload, no API key for an outside service.
   Downloading a model or a package is fine; sending our data out is not.
4. **Never weaken the protection of facts** (human-verified data). Facts are only added. No code path updates or
   deletes a fact row, and no tool, run or engine writes one. See "Facts are never lost" in `docs/architecture.md`.
5. **Only home runners.** Do not set up or use a runner on a company (TD-Office) machine (decision 19).
6. **Do not run anything on lara or neolinux** (deploy, Docker, services, GPU jobs) unless the task says so or Boo
   asks. Development and tests run on the machine you are on. One thing is allowed since decision 46: `scripts/up`
   keeps a worker and the tools in `~/mosaic` on neolinux and runs them there while the script runs.

## Working habits Boo has asked for

- **Do a lot per turn.** Boo gives several wishes at once and wants them built, tested and committed, not asked
  back one by one. Ask only what is really his to decide; give a recommendation with it; carry on with the rest.
- **Commit each finished step** with a plain message, when the tests pass (`scripts/dev test`; its exit code
  decides). **Push only when Boo says so, each time anew.**
- **Every screen lists its keys and mouse moves at the bottom** (`Tips` of its view model). **The Guide tab
  (`docs/guide.md`) is updated in the same commit** as a feature that changes what Boo does.
- **Any model licence is fine** (private use), but its limits go into "Licence limits" in `docs/borrowed.md` in the
  same change, and a model file is fetched from a fixed revision and checked against a hash.
- **Real photos:** count them, time them, read their metadata; never open, describe or commit one. Screenshots Boo
  pastes into the chat are his to show. Tests and hand checks use `tests/fixtures`.
- **Boo's database is the development database** (his scans, runs and facts). Migrations run on it at server
  start. Never wipe it, never delete his runs; runs an AI made for a check are named in `docs/status.md`.
- **Stop only programs you started.** A running `scripts/up` may be Boo's own session.
- **Say what was not tried.** Most new code is tested on made-up data first; say so until Boo has used it.
- Boo writes fast and with typos, and is not a native English speaker: read for the meaning, answer in short plain
  sentences, lead with what he needs.

## When to stop and ask Boo

- The task cannot be done without breaking a rule in this file or a decision in `docs/decisions.md`.
- The task needs something the docs do not settle and the choice is hard to change later (a new service, a new
  language, a change of the tool contract, a change to how facts are stored).
- The "done when" of the task cannot be reached. Do not change the "done when" to fit what was built.
- You are about to do work that is not in the task ("while I am here"). Write it under "Ideas" in `docs/status.md`
  instead.

Small choices (a name, a file layout, a helper library with a common licence) you make yourself and note in the
session summary.

## Honesty

- Say "not done" and "not tested" when that is the case. A half-working feature reported as done costs more than
  an unfinished one.
- If a test fails, show the failure. Do not delete, skip or loosen a test to make it pass; fix the code, or ask.
- Do not claim a library can do something without checking its current documentation. Versions move fast.
