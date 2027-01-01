# Mosaic: how to do things

This file is the Guide tab of the app. One `##` heading is one task. Keep it short: steps, not explanations.
The keys of a screen are also listed at the bottom of that screen.

## Start and stop

1. In a terminal: `scripts/up`. It builds what changed, brings neolinux up to date, starts the database, the server, the runner on neolinux, and this app.
2. To stop everything: close the app, or press `Ctrl+C` in that terminal.

- No neolinux (switched off, not at home)? The script says so and runs the tools on the laptop instead, slower.
- Something does not start: the logs are in `data/logs/` (`server.log`, `runner-neolinux.log`).
- A screen looks stale: `F5` in Verify; the other screens ask again by themselves.

## Find faces in photos

1. **Samples**: pick a root and a folder, press Scan. Then make a sample of it (a sample is a fixed set of photos).
2. **Runs**: tick one or more tools, pick the sample, press Start. Each ticked tool gets its own run.
3. Watch it in **Runs**; look at the boxes in **Results**, also while it runs.

- `insightface` is the strong one (uses the GPU of neolinux). `yunet` is fast and finds more, also more that is wrong.
- Tick the tools you usually want and press **Keep as default**: they are ticked the next time.
- A run can be stopped, resumed, and its failed files tried again. Deleting a run deletes what it found, never what you verified.

## Compare two detectors

1. Run both tools on the same sample (**Runs**, two ticks).
2. **Compare**: the first and the second run. It shows the photos where they differ.
3. Blue boxes: only the first has them. Pink: only the second. Amber: both.
4. The **Smallest face** slider hides small boxes, so the differences that matter come first.
5. Once you have judged some faces, the two lines at the top give each run its numbers: right, wrong, missed.

- Precision: of what the tool found, how much was right. Recall: of the real faces, how many it found.
- A click opens a photo large. `J` goes on to judging the differences.

## Judge faces (Verify)

1. **Verify**: pick a run. The faces come as small pictures; the photo of the current one is on the right, the box in question lit.
2. Answer with one key: `Y` a face, `N` not a face, `I` ignore. It moves on by itself. `U` takes the last answer back.
3. Say who it is: `P`, type a name, `Enter`. Or press the number of a name shown under the box (`1` to `9`).

- **Face**: an eye and the nose or mouth can be seen, also when dark, blurred or half hidden.
- **Not a face**: a hand, a lamp, a pattern; the back of a head; a second box on a face that has a better one.
- **Ignore**: something is there but should not count: too small, too blurred, a poster. A tool gets neither a plus nor a minus, and it is not asked again.
- The box is bad (half a face, far too big): drag the right box on the photo.
- A face no tool found: drag a box around it on the photo.
- Show **To do**, **Judged** or **All** with the first picker.

## Judge only what two detectors disagree on

1. In **Compare** pick the two runs and press `J` (from a large photo: it starts at that photo).
2. Verify opens with only the differences, photo by photo: blue only the first run, pink only the second.
3. `Y`: it is a face, so the other run missed it. `N`: not a face, so this run was wrong.
4. A photo full of wrong boxes: `Shift+N`, none of the rest in this photo is a face.
5. Back in **Compare** the judged boxes are solid, and "Open differences" shows what is left.

## Crowds and small faces

1. Move the **Smallest face** slider (Compare and Verify share it). Smaller boxes disappear from the lists. They stay unjudged and count for nothing.
2. Order **Largest faces first**: the easy ones come first.
3. In a crowd: judge the faces that matter, then `Shift+I`: the rest of this photo is ignored.

- Nobody has to judge every dot. What is not judged is simply not counted.

## Group faces and name people

1. **Verify**, a run with faces. Set the **Smallest face** slider first (2 to 4 % is a good start): small faces are then left out of the grouping, they group badly.
2. Pick the method (Density or Whispers) and press `G`. The faces are shown group by group, the largest group first, in a group the largest faces first.
3. Look through a group. `PgDn` / `PgUp` go to the next / previous group.
4. A face that does not belong: `X` takes it out of the group (`X` again puts it back). Something that is no face at all: `N`.
5. Name the group: `P`, the name, `Shift+Enter`. Every face left in the group gets the name; for the ones taken out it is noted that they are not that person. One `U` takes all of it back.
6. A face named by mistake later: go to it and press `X`: its name is taken back.

- One person in two groups: give both groups the same name.
- After the first names, the persons a face looks like are offered first under the name box (green, with a distance: small is alike). `1` takes the first, `Shift+1` for the whole group.

## Name a group fast: ask about one name

The quickest way through a group: say once whose group it is, then answer face by face.

1. Go to the group (`PgDn`). Press `Q`, type the name or pick one below with `↓` `↑`, `Enter`. With nothing typed, `Enter` takes the first name below (the one the face looks like most). Nothing is written yet; a blue line says "Is this …?".
2. For each face:
   - `Y` it is they (a face, with that name),
   - `N` it is **not** they (kept: this face is never offered that name again),
   - `F` not a face at all,
   - `I` ignore (too small, too blurred),
   - `Space` later: it comes back after the others.
3. When only that person is left in the group: `Shift+Y` gives the name to all the rest at once.
4. `Esc` ends the question. Going to another group (`PgDn`, a click) ends it too, so a name never spills into the next group.

- `U` takes the last answer back, also a `Shift+Y`.
- A face that is somebody else you know: press the number of that name below the box; the question stays on.
- **Show: No name yet** lists only faces that still have no name: good for a second pass.

## Find more faces of one person

When a person has some named faces, the app can look for the rest.

1. **Verify**, the **Looks like** picker: choose the person. Every person is offered, also one named only on another year's photos: the named faces of all runs of the same face model are compared with.
2. The list is now the faces **without a name** that look like that person's named faces, the likeliest first (the number under a face: 0 the same, larger is less alike). The question "Is this …?" is on.
3. `Y` it is they, `N` not they, `F` not a face, `I` ignore, `Space` later. The first ones are nearly always right; stop when the wrong ones take over.
4. `F5` looks again with what you have named since: more named faces find more.
5. `Esc`, or **Looks like: (nobody)**, brings the usual list back.

- Faces you said are not that person are never offered for them again.
- The picker shows for each person how many faces wait: "Malac (37 to check)". It is counted in the background after every load, one person after the other; "(…)" means not counted yet.
- This looks through the whole run, not one group: it finds the person in other groups and among the faces in no group.

## How far a group is

- Above the buttons, a line and a bar say how far the current group is: "Group 3: 12 of 40 answered, 10 named, 28 to go".
- When nothing is left it turns green: "✔ Done: PgDn goes to the next group". While a name is asked about, the app stays in the group on purpose, so the name cannot spill into the next one.

## Name a face you click

- **Click** a box on the photo: that face is the one in question. Then a number key, `P`, or `Y` / `N`.
- **Ctrl+click** a box: the same, and the name box opens at once: type, `Enter`.

## A person in the photo with no face seen

For somebody who is in the photo from behind, covered or too far away: there is no face box to name.

1. **Verify**, on any face of that photo. Press `A`.
2. Type the name or pick it below, `Enter`. The name appears under "Also in this photo, no face seen".
3. Wrong? Click the name: it is taken back.

- Do not draw a face box on the back of a head to name it: that would count as a face.
- A photo no tool found a face in cannot be reached this way yet.

## Labels: what is seen of a body

A tool that says what is seen in a photo and how far it goes. Nothing is hidden or blurred by it.

1. **Runs**: tick `nudenet-640m`, pick the sample, **Start**. It runs on the CPU.
2. **Results**, that run. Each box carries a label: "female breast, exposed", "belly, covered", "buttocks, exposed" …
3. The corner of each photo shows its level: **none**, **mild**, **nude** or **explicit** (the highest of its boxes).
4. The **Label** picker keeps only the photos with one label or one level, with how many there are.

- The levels are ours, set on top of the model's labels: explicit = genitalia or anus exposed; nude = female breast or buttocks exposed; mild = those covered, a bare belly, a bare male chest; none = the rest.
- It makes mistakes (it still misses male genitalia). The runs of the first, small `nudenet` stay in the lists; that tool itself was removed. Faces are left to the face tools.

## Find the animals in photos

1. **Runs**: tick `animals`, pick the sample, **Start**.
2. **Results**, that run: a box around each animal with its label (cat, dog, bird …). The **Label** picker keeps only one kind.

- Naming pets on these boxes is not built yet. Until it is, better not to name pets on face boxes: the face tools know human faces only, and a pet named there pulls in every face.

## Find the photos that are not plain, and give them a level

Several tools say of a whole photo how far it goes; you say what is true; the tools get a score from that.

1. **Runs**: tick the whole-photo tools and start them on the sample: `nsfw-freepik` (four levels), `nsfw-marqo`, `nsfw-adamcodd`, `nsfw-falconsai` (these three only say "plain or not": **none** or **nsfw**), and `nudenet-640m` (a level from its boxes).
2. **Labels**, pick the sample. The photos are sorted **Likeliest first**: the ones a tool is surest are not plain. The amber corner is the tools' guess with its score.
3. Look at the large photo. Under it, each tool's answer. Press `0` none, `1` mild, `2` nude, `3` explicit. The photo gets a green frame and the next one without a level comes.
4. `Space` skips a photo. `U` takes the last answer back. Another number on a judged photo corrects it.
5. The table at the top fills in: for each tool and for "mild or more", "nude or more", "explicit": **P** (of the photos it calls so, the share that are), **R** (of the photos that are, the share it calls so), **AP** (how well its score sorts them to the front; 1 is best).

- **Sort by** one tool to see what that tool alone would put first. **Tools disagree most** shows where one says plain and another does not: the quickest way to find each tool's mistakes.
- Give plain photos their **none** too, a few dozen at least: without them no tool can be shown wrong.
- The numbers only count photos with a level. The first ones you judge are the ones the tools put first, so early numbers flatter the tools; they get honest as plain photos from further down get a level.
- What each level means for us: none = nothing to speak of; mild = swimwear, underwear, a bare chest or belly; nude = a bare breast or bottom; explicit = bare genitals, or sex.

## Train our own model on your levels

A small model of our own learns your levels from the photos' `siglip` vectors. It then takes part like any tool.

1. The photos need an embedding: run `siglip-so400m` on the sample (the large model; on neolinux's GPU). The night run made the small one (`siglip`) for 2004–2008; with both there, the model is trained on each and you see two lines, `own-levels:siglip2-so400m16-512-webli` and `own-levels:siglip2-b16-webli`.
2. **Labels**: give levels. The bars under the summary show, for "mild or more", "nude or more" and "explicit", how many photos you have on each side and whether that is enough (8 on each side to learn at all, about 100 for a good set).
3. Press `T` (**Train our own model**). It takes some seconds. It learns from the levels of every sample, not only this one.
4. `own-levels:…` is now a line in the table and a tool under **Sort by**. Its numbers are honest: of a photo you gave a level, it says what a model trained without that photo says.
5. The line "Our own model: …" says how well it sorts photos it had not seen, what it reached with half of your levels, and so whether more levels would still help.
6. Order **Most useful first**, and judge from the top: the photos the model is least sure of or thinks likely, without near copies of photos you judged or that come earlier. Then `T` again.

- Before the first training, **Most useful first** goes by how far the ready tools are apart.
- A round that works: 50 to 100 levels from **Most useful first**, `T`, look at the line, again.
- The model is retrained from scratch each time; only the newest one per sample is kept.

## Say which boxes of a body detector are right

1. **Labels**, a photo with boxes (dashed amber, with the label and score). `Tab` lights the next box, or click it.
2. `Y` the box is right, `N` wrong, `I` ignore (counts for nothing). The next box without an answer is lit.
3. Right place, wrong label: choose what it is under **A box shows**, then `R`.
4. Something the tools missed: choose what it is under **A box shows**, then drag a box on the photo.
5. The line "Boxes of …" at the top counts right, wrong and missed for each detector; hover it for the numbers label by label.

- `B` hides the boxes. With two detectors run, both their boxes are shown, each with its tool's name.
- A box you confirmed for one detector is a miss for another that did not find it. So judging one tool's boxes scores them all.
- These answers are also what a detector of our own can be trained on later.

## Check the names you gave

1. **Verify**, the **Named** picker: choose a person. Only the faces with that name are shown, with how many there are.
2. Order them "Group by group, folder by folder" to see them occasion by occasion.
3. A wrong one: go to it and press `X`. The name is taken back and it is noted that this face is not that person. Then give it the right name (`P`, or a number).
4. Back to the usual list: **Named: (everyone)**.

- The numbers in the picker are from the last load; `F5` counts again.

## Faces of one occasion side by side

- Order **"Group by group, folder by folder"**: in a group the faces come folder by folder, then file by file. The same person in the same surroundings is easier to recognise.
- The folder of the current photo is in the line above the photo.
- "Group by group" (largest faces first) is still there: use it for the first, easy pass.

## Two faces in one box

1. Press `F` (not a face) on the box: one box for two people is a wrong box.
2. On the photo, drag a box around each face. Each becomes a face of its own; name it with `P`.

- `F` first matters: a box drawn over an open guess is taken as a correction of that guess.
- If neither face matters to you: `I` (ignore) and go on.

## See a photo better: zoom, move, lighten

Works on every large photo (Samples, Results, Compare, Verify).

1. **Zoom:** mouse wheel on the photo, at the pointer. Up to 12 times.
2. **Move:** hold the right (or the middle) button and drag.
3. **The whole photo again:** right double click. A new photo also starts whole.
4. **Lighten:** `L`, or the tick at the bottom right. Dark photos and faces in the shade get their levels set right. In Verify the small face pictures are lightened too, each one for itself.
5. **Close-up:** `C`, or the tick at the bottom right. The photo zooms to the face in question by itself, face after face. Small faces fill about a third of the photo; a large face leaves the photo whole.

- All of this is only how the photo is shown. The file, the boxes and what a tool gets do not change.
- Zoomed in, boxes are drawn and clicked as before (left button).
- The photo is a reduced copy: zoomed far in, it gets soft.
- `F1` hides the tips at the bottom (and shows them again): more room for the photo.

## Pick a known name

1. `P` (or `Q`) opens the name box. Under it are the known names, **the likeliest first**: persons whose named faces look like this face, the nearest first (green with a distance when it is a real guess), then the others.
2. Type a few letters to narrow the list. `↓` `↑` move the white frame, `Enter` takes the framed name.
3. A name that is not in the list is a new person. `Ctrl+Enter` always makes a new person (two people with the same name).

## Compare two groupings

1. Group once with **Density**, then pick **Whispers** and press `G` again. The older grouping is put beside the new one ("against").
2. Faces the two put differently carry **≠**. Tick "Only where they differ" to see only those.
3. The line under the summary gives each grouping its numbers once people are named: pairs right, wrongly joined, wrongly split.

- **Wrongly joined** is the bad mistake: two different people under one name. **Wrongly split** only means more groups to name.
- The grouping picked on the left is the one whose groups you name. Both stay, and can be deleted in **Runs** (`group-faces`).

## Show the results in the photos

1. **Runs**: pick the run you trust most and press **★ Use in the views**. One run per kind; press again to take it back.
2. **Samples**: open a photo large. Solid green boxes are what you verified, with the name. Dashed boxes are that run's guesses where you have said nothing.

- What you verified always wins over a run. What you rejected or ignored is not shown.
- A run that is used in the views cannot be deleted until that is taken back.

## The colours

- Dashed: a tool's guess. Amber by default; with two runs blue is only the first, pink only the second.
- Solid: said by a person. Green a face, red not a face, grey ignored.
- White frame, the rest dimmed: the face in question.
