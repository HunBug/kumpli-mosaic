# The tool contract

**Draft, not stable.** Written from the stand-in tool (task 2.1) and InsightFace (task 2.2). It will change when the first real tools
need it and is fixed in task 6.2. Until then: change it when a real tool needs it, change every tool with it, and
note it in `decisions.md`.

## A tool is a folder

```
tools/<name>/
  tool.json     what the tool is
  ...           its program and, for Python, its own locked environment
```

`tool.json`:

| Field | Meaning |
|---|---|
| `name`, `version` | A run records both. Change the version when results could change |
| `reads` | Media types it takes: `photo`, `video`, `audio`, `text` |
| `finds` | Kinds of finding it gives, for example `face` |
| `gpuMemoryMb` | GPU memory it needs; 0 when it never uses a GPU. The worker offers the tool only when that much is free, or when the machine has no GPU at all (the tool then runs on the CPU) |
| `command` | The program and its arguments, started in the tool's folder |
| `startTimeoutSeconds` | How long it may take to get ready (loading a model). Default 120 |
| `itemTimeoutSeconds` | How long one file may take. Default 120 |

A Python tool has `pyproject.toml` and `uv.lock`, and `setup.py` when it has model files to fetch.
`scripts/tools-setup` makes every tool ready on a machine and does nothing when it already is. A tool that can
use a GPU has two extras, `cpu` and `gpu` (see `tools/insightface/pyproject.toml`); the script picks one.

## How the worker talks to it

The worker starts the program once and keeps it running, so a model stays loaded between files. They exchange one
JSON object per line: requests on the tool's standard input, answers on its standard output. Whatever the tool
writes to standard error is its log. When its input ends, the tool exits.

1. When ready, the tool prints `{"ready": true}`.
2. Per file the worker sends:

   ```json
   {"id": "12-345", "file": "/work/12-345/<sha256>.jpg", "mediaType": "photo", "settings": {}, "workDir": "/work/12-345"}
   ```

3. The tool answers with the same `id`, either findings or an error:

   ```json
   {"id": "12-345", "findings": [{"kind": "face", "region": {"box": [0.31, 0.12, 0.2, 0.27]}, "score": 0.93, "data": {}}]}
   {"id": "12-345", "error": "why this file could not be done"}
   ```

## Rules

- **Photos arrive upright, as JPEG, longest side at most 2048** (the server's `work` size). Other media arrive as
  the original file. The file name is the content hash.
- **A box is `[x, y, width, height]` as fractions of the picture**, (0,0) top left. Not pixels. A region can also
  be `{"time": [start, end]}` in seconds. No region means the whole file.
- `score` is between 0 and 1 when the tool has one. `data` is a JSON object for whatever else the tool knows.
- **A label goes into `data.label`**, in plain words ("female breast, exposed", "level: nude"). The app shows it on
  the box and offers it as a filter in Results. A tool may give one finding with no region for the photo as a whole;
  its label is shown in the corner of the tile.
- **A level for the whole photo** is a finding of kind `nsfw` with no region: `data.level` is one of `none`,
  `mild`, `nude`, `explicit`, or `nsfw` from a tool that only knows "plain or not"; `score` is how sure the tool is
  that the photo is not plain. The Labels place lists and scores every tool that gives this.
- **A labelled box of a body** is a finding of kind `body` with a box and `data.label` in the words of
  `BodyLabels` (Core), so the boxes of different detectors and boxes drawn by hand can be held against each other.
- **An animal** is a finding of kind `animal`: a box around the whole animal, `data.label` its kind ("cat"), and
  an embedding of the crop.
- A finding with no region may carry an embedding too: one vector for the whole file (`tools/siglip`).
- A finding may carry `"embedding": {"model": "<name>", "vector": [numbers]}`. The model name matters: only
  vectors of the same model are ever compared. The server keeps them in pgvector, apart from the finding.
- **Only answers go to standard output.** Model libraries print while loading; a Python tool sends its own
  standard output to standard error first and keeps the real one for answers (see `tools/insightface/main.py`).
- A file the tool cannot do is an **error answer**; the tool stays alive. A tool that dies, hangs or prints
  something else is restarted by the worker, and the file is tried again, three times in all.
- The tool writes only inside `workDir`, which is emptied after the file.
- The tool knows nothing of the server, the database or other tools.
- The server refuses a result with a region outside the picture; that item fails at once, without another try.

## Not settled yet

Files a tool makes (face crops), tools that read another tool's findings (grouping is done by the server itself for
now, decision 50), batches of files per request,
how a tool's model files get onto a runner (now: `scripts/tools-setup` runs each tool's `setup.py` once per machine).
