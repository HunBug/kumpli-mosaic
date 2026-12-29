# Kumpli Mosaic

A self-hosted home for our memories: photos, videos, audio and text, 20+ years and several TB. It makes the
archive searchable, explorable and surprising, runs on our own machines, and never touches the originals.

"Universal" means two things: **every media type**, and **every kind of thing we want to do with them** (find,
understand, curate, create, experiment).

## Status

**Restarted from scratch on 2026-12-29. No code yet.** This project merges the first Kumpli Mosaic plan (January
2026) and PiKoRe (May 2026). Ideas were carried over, code was not.

**Direction (2026-12-29):** lab first. Mosaic starts as our own AI lab over the archive: pick a sample, run a
model or tool, look, compare, keep what is good. Our UI and catalog on top, borrowed engines underneath.

**Shape:** core, worker and desktop app (Avalonia) in C#; model tools as Python leaves; one Postgres.

**Next step:** task 1.1 in `docs/plan.md`.

## Docs

- `AGENTS.md`: how an AI coding session works here, and the red lines. Start here
- `docs/status.md`: where the work stands and what is next
- `docs/plan.md`: the tasks, in order, each with its "done when"
- `docs/coding.md`: coding guidelines
- `docs/vision.md`: what it is for, use cases, principles, non-goals
- `docs/architecture.md`: the parts, the concepts, the tool contract and the build steps
- `docs/decisions.md`: what is decided, what is only proposed, what is open
- `docs/borrowed.md`, `docs/discoveries.md`: borrowed parts with licences; surprises found on the way
- `docs/archive/`: the old Mosaic and PiKoRe documents
