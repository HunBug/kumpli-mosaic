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

**Next step:** step 1 in `docs/architecture.md`: scan the first sample (our photos from 2004) and show it in the desktop
app.

## Docs

- `docs/vision.md`: what it is for, use cases, principles, non-goals
- `docs/architecture.md`: the parts, the concepts, the tool contract and the build steps
- `docs/decisions.md`: what is decided, what is only proposed, what is open
- `docs/archive/`: the old Mosaic and PiKoRe documents
