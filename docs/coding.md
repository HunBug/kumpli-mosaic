# Coding guidelines

Rules for writing Mosaic's code. They are guidelines, not designs: the shape of each part is in `architecture.md`,
the order of work in `plan.md`. Where a rule here and a decision in `decisions.md` disagree, the decision wins;
tell Boo.

## 1. How to work

1. **One task, one thin slice.** Build the smallest thing that makes the task's "done when" true, from the database
   to the screen. Do not build a layer "for later".
2. **Something to look at after every task.** If a task ends with nothing Boo can see or run, it was cut wrong;
   say so.
3. **Use before build.** No interface, base class, option or setting until a second real case needs it. Three
   similar lines are better than an early abstraction.
4. **Borrow before write.** Before writing more than a small helper, look for a well-kept library or tool that
   does it. Write down what you chose (rule 6.3).
5. **Read before change.** Read the files you touch and the tests next to them. Keep the style that is there.
6. **Small commits with a plain message** saying what changed and why.

## 2. Where code goes

| Project | Holds | Must not hold |
|---|---|---|
| `Mosaic.Core` | Concepts and rules: regions, matching findings to facts, scoring, which fact wins | Database, web, file or UI code |
| `Mosaic.Contracts` | The shapes sent between server, worker and desktop | Logic |
| `Mosaic.Server` | API, database access, scan, queue, thumbnails, events | Model code, UI code |
| `Mosaic.Worker` | Getting work, starting tools and engines, sending results | Knowledge of the database; rules about facts |
| `Mosaic.Desktop` | Screens and their state | Database access, direct file access to the archive, scoring rules |
| `tools/<name>/` | One model or tool | Knowledge of Mosaic beyond the tool contract |

- The desktop app and the worker talk **only** to the server's API. They never open the database or the archive.
- A rule that decides something (does this finding match this fact, which value is shown) lives in `Mosaic.Core`
  and has tests. It is not repeated in the server, the desktop or SQL.
- One project per program plus Core and Contracts. Do not add projects without a decision.

## 3. C#

1. The latest .NET, one version for all projects, set in one place. Nullable on, warnings are errors.
2. Asynchronous code for everything that waits (files, network, database), with a cancellation token passed all
   the way down. No `.Result`, no `.Wait()`.
3. Plain SQL through Dapper and Npgsql. No ORM. Every query uses parameters, never string building with values.
4. Schema changes only as numbered migration files, applied at server start. Never change a migration that was
   committed; add a new one. Never change the schema by hand.
5. Structured logging with the ids that matter (run, item, asset, runner, tool). No `Console.WriteLine` outside
   command-line output. Never log file contents, names of people or text from the archive at normal level.
6. No silent `catch`. Either handle the error in a way a user would understand, or let it fail and be recorded.
7. No magic strings for kinds, states and settings keys: one definition, used everywhere.
8. Settings come from configuration (file and environment), with safe defaults for development. No machine names,
   paths or tokens in code.
9. Names say what a thing is in the words of `architecture.md` (asset, region, finding, fact, run, sample, runner,
   tool). Do not invent a second word for the same thing.

## 4. Database

1. One Postgres. No second store, queue product or search engine (see "Left out" in `architecture.md`).
2. **Facts are only added.** Give the fact table no update or delete path in code, and make the database itself
   refuse them. A correction is a new row that names the one it replaces.
3. Every finding belongs to a run. Deleting a run removes its findings and derived files and nothing else.
4. Assets are known by content hash. Never use a path or a database number as the lasting name of a file in
   anything that leaves the database (facts files, exports).
5. Work is handed out so that two workers can never get the same item, and an item whose worker vanished comes
   back after a timeout. Test both.
6. Tests that need a database use a real Postgres with pgvector in a throwaway container, not a fake.

## 5. The archive and files we make

1. Open archive files read-only, always. The server's container mounts the archive read-only as well.
2. Everything Mosaic makes goes to the derived folder or the database. Never next to the originals.
3. A file that cannot be read (broken, unknown format, permission) is recorded as failed with the reason and the
   work goes on. One bad file never stops a scan or a run.
4. Expect what a 20-year family archive has: accents and spaces in names (`Válogatás 2009`), very long paths,
   upper- and lower-case endings, HEIC, RAW, old AVI and 3GP, zero-byte files, the same photo in several places,
   wrong file dates.
5. Dates: keep what the file says and where it came from (metadata, file name, file system). Do not "fix" silently.

## 6. Tools, engines and other borrowed parts

1. **Python only inside `tools/`.** Each tool has its own folder, its own dependencies locked with `uv`, and no
   import from another tool. No shared Python package until three tools show the same need.
2. A tool knows nothing about the database, the server or other tools. It gets a local file and settings, and
   returns findings in the form of the tool contract. It writes only inside the work folder it was given.
3. Every borrowed part (library, model, engine, UI component) is written into `docs/borrowed.md` when added:
   name, version, what for, licence, where the model file comes from. Model weights often have a different licence
   than the code; note both.
4. Pin versions. A run records the tool version and the model it used, so an old result can be explained.
5. An engine (Immich, Ollama) is reached only through its documented API, through an adapter. Never read or write
   an engine's own database.
6. **The tool contract is shared ground.** Until `plan.md` marks it stable, change it when a real tool needs it,
   change all tools with it, and note it in `decisions.md`. After that, ask first.
7. Models are downloaded by an explicit step with a known source, kept outside git, and never fetched silently in
   the middle of a run.

## 7. Runners and failure

Assume the worst about a runner: it restarts, loses the network, runs out of GPU memory, shares the GPU.

1. Results are sent per item as soon as they exist. A crash loses at most the item in hand.
2. Check free GPU memory before loading a model; wait and report when there is too little.
3. A tool that dies is restarted and the item retried a few times, then marked failed with the error text. The run
   continues.
4. Anything that can be repeated must be safe to repeat: the same item done twice gives one set of findings.
5. Stop, resume and delete of a run work at any moment, also in the middle of an item.

## 8. Desktop app

1. Screens hold state and call the API; they contain no rules about data.
2. Never block the window. Lists with thousands of thumbnails load only what is visible.
3. Everything shown says whether it is **verified** (a fact) or a **guess** (a finding), in the same way on every
   screen.
4. Verifying is done with the keyboard. Every verify action can be undone (as a new fact).
5. Words on screen are plain and in English for now; keep them in one place so they can be translated.
6. An error is shown where it happened, with what the user can do. Never a silent empty screen.

## 9. Tests

1. Each task adds tests for what it built. The rules in `Mosaic.Core`, the queue, the fact protections and the
   read-only archive are always tested.
2. Tests use only the files in `tests/fixtures/`: made-up or freely licensed pictures, sound and text. No real
   family data, ever.
3. Tests run without a GPU and without neolinux or lara. A model test uses a tiny stand-in tool; a real model is
   tried by hand on the sample and the result written into `status.md`.
4. A test that proves the archive is untouched: hash the fixture folder before and after a full scan and run.
5. A test that proves facts survive: delete runs, load the facts files into an empty database, compare.
6. A failing test is a result. Do not delete, skip or weaken it to get green.

## 10. Privacy in daily work

1. The real sample is used only by running the programs, never copied into the repository, a test, a log excerpt
   in the docs, or a commit message.
2. Paths to the real archive live in a local settings file that git ignores.
3. Docs may name folders and counts (`kumplisagok/2004`, 928 photos). They do not name people other than Boo and
   Maa, and never describe what is in a picture.

## 11. Before saying "done"

- [ ] The task's "done when" is true, and you saw it yourself.
- [ ] It builds without warnings; all tests pass.
- [ ] No rule in `AGENTS.md` (red lines) is broken.
- [ ] New borrowed parts are in `borrowed.md`; new decisions in `decisions.md`; surprises in `discoveries.md`.
- [ ] `status.md` says what was done, what is next, and what is not finished.

## Tips on every screen

Boo, 2026-12-30: "tips should appear on the screen, so I can learn these and don't have to ask again."
Every screen lists at the bottom of the window what can be done on it: each key and each mouse move that is not a
plain button. They come from the screen's view model (`Tips` in `ViewModelBase`). A new key without its tip is not
done; a test checks that every screen has tips and that they are shown.

## The guide

`docs/guide.md` is the Guide tab of the app (decision 58): one `##` heading per task, numbered steps, `- ` notes,
keys in backticks. When a feature changes what Boo does, change its task there in the same commit. Keep it to
steps; the why belongs in the other docs.
