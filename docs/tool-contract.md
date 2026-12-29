# The tool contract

**Draft, not stable.** Written from the stand-in tool alone (task 2.1). It will change when the first real tools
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
| `gpuMemoryMb` | GPU memory it needs; 0 when it runs on the CPU |
| `command` | The program and its arguments, started in the tool's folder |
| `startTimeoutSeconds` | How long it may take to get ready (loading a model). Default 120 |
| `itemTimeoutSeconds` | How long one file may take. Default 120 |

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
- A file the tool cannot do is an **error answer**; the tool stays alive. A tool that dies, hangs or prints
  something else is restarted by the worker, and the file is tried again, three times in all.
- The tool writes only inside `workDir`, which is emptied after the file.
- The tool knows nothing of the server, the database or other tools.
- The server refuses a result with a region outside the picture; that item fails at once, without another try.

## Not settled yet

Embeddings, files a tool makes (face crops), tools that read another tool's findings (grouping), GPU memory checks,
batches of files per request.
