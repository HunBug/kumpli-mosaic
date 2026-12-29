# Kumpli Mosaic

A self-hosted home for our memories: photos, videos, audio and text, 20+ years and several TB. It makes the
archive searchable, explorable and surprising, runs on our own machines, and never touches the originals.

"Universal" means two things: **every media type**, and **every kind of thing we want to do with them** (find,
understand, curate, create, experiment).

## Status

**Restarted from scratch on 2026-12-29.** This project merges the first Kumpli Mosaic plan (January 2026) and PiKoRe
(May 2026); ideas were carried over, code was not. The first code is in: scan, pictures, samples, a desktop grid, runs
with a work queue and a worker, and the protected store for verified facts. See `docs/status.md`.

**Direction (2026-12-29):** lab first. Mosaic starts as our own AI lab over the archive: pick a sample, run a
model or tool, look, compare, keep what is good. Our UI and catalog on top, borrowed engines underneath.

**Shape:** core, worker and desktop app (Avalonia) in C#; model tools as Python leaves; one Postgres.

**Next step:** see `docs/status.md`. Development: `docs/dev.md` and `scripts/dev`.

## Docs

- `AGENTS.md`: how an AI coding session works here, and the red lines. Start here
- `docs/status.md`: where the work stands and what is next
- `docs/plan.md`: the tasks, in order, each with its "done when"
- `docs/coding.md`: coding guidelines; `docs/dev.md`: how to build, test and run
- `docs/tool-contract.md`: how a tool talks to the worker (draft)
- `docs/vision.md`: what it is for, use cases, principles, non-goals
- `docs/architecture.md`: the parts, the concepts, the tool contract and the build steps
- `docs/decisions.md`: what is decided, what is only proposed, what is open
- `docs/borrowed.md`, `docs/discoveries.md`: borrowed parts with licences; surprises found on the way
- `docs/archive/`: the old Mosaic and PiKoRe documents
