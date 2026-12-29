# Archive

Old planning documents, copied unchanged. They are a source of ideas, not the plan: where they disagree with
`docs/vision.md`, `docs/architecture.md` or `docs/decisions.md`, the new documents win. Links and file paths
inside them refer to the old layouts.

## `2026-01-mosaic/`: the first Kumpli Mosaic plan (docs only)

- `README.md`: the original README.
- `01` vision and requirements, `06` roadmap: the richest lists of use cases.
- `02` architecture, `04` building blocks: Temporal, k3s and NATS based. Superseded.
- `03` glossary and contracts: still the clearest wording of asset, artifact, run, lineage and collection.
- `05` first milestone: the failure drills (crash, cancel, full disk, bad settings) are worth reusing.
- `3rd_party_options_*`: tool survey from January 2026. Re-check versions and licences before choosing.

## `2026-05-pikore/`: PiKoRe's design documents

Copied from the `pikore` repo at commit `f887736`. The code and the C# lessons (`learning/`) stay there.

- `architecture.md`: plugin design, pitfalls list, package inventory.
- `DECISIONS.md`: 34 decisions with alternatives and reasons.
- `DISCOVERIES.md`: library quirks (pgvector, FFMpegCore, ImageSharp, DbUp, Testcontainers). Useful if the new code is C#.
- `CURRENT_STATE.md`, `ACTION_PLAN.md`: where it stopped (phase 6 done, UI and search not started).
