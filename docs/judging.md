# How to judge faces

The rules Boo judges by in the Verify place, so that the verified set means the same thing from one evening to the
next. They follow what public face datasets do (WIDER FACE and others), kept simple. Change them here when a rule
turns out wrong; a changed rule is a row in `decisions.md`.

## The three answers

| Answer | Key | Say it when | What it does to a tool's numbers |
|---|---|---|---|
| **Face** | Y | Part of the front or side of a face is inside the box: at least an eye and the nose or mouth, or their place can be seen (dark, blurred, sunglasses, half hidden are all still faces) | Finding it is right; not finding it is a miss |
| **Not a face** | N | There is no face in the box: a hand, a lamp, a pattern; **the back of a head**; a second box on a face that already has a better one | Finding it is wrong |
| **Ignore** | I | Something is there, but it should not count: too small or too blurred to ever say who it is, one of a crowd, a face on a poster or a screen, or you cannot decide | Nothing. Not right, not wrong, not a miss. It is never asked again |

Not judged at all (skipped) also counts for nothing, but it comes back in "To do". Ignore is "I have looked, leave it out".

## The cases that came up

- **The back of a head: not a face.** A face tool is for faces; a head seen from behind gives nothing to recognise
  a person by. Datasets with head boxes are a different task. If the person matters to you in that photo, that is
  for the fact "this person is in the photo" (A in Verify), not for a face box.
- **Seen from the side:** a face when an eye and the nose or mouth are there. Turned further away: ignore, or not a
  face when nothing of the face is left.
- **Two boxes on one face:** Face for the better one, Not a face for the other. In the numbers the tool gets one
  right and one wrong, which is what a double box is.
- **Two faces in one box:** Not a face for the box (F while a name is asked about), then drag a box on each face.
  The tool gets one wrong and two missed, which is what it did.
- **A face, but the box is bad** (half the face, far too large): drag the right box on the photo.
  - If the tool's box covers yours well enough (overlap 0.4 or more), your box answers the guess: the tool found
    the face, and your box is what is kept as the truth.
  - If not, your box is a face the tool missed, and the tool's box stays to be judged: Not a face. One wrong and
    one miss: the usual way a badly placed box is counted.
- **Crowds, many tiny faces:** judge only the faces that matter, then **Shift+I**: the rest of this photo is
  ignored. Or leave small faces out of the list altogether with the size filter (they stay unjudged and count for
  nothing). Nobody has to judge a hundred dots.
- **A photo full of false finds:** **Shift+N**: none of the rest in this photo is a face. One Undo takes all of it back.
- **A face no tool found:** drag a box around it. It becomes a miss for every run that has nothing there.

## Two runs that disagree

In Compare press **J** (or pick the second run in Verify). The list is then only what one run has and the other
does not, photo by photo, blue for the first run and pink for the second. Each answer decides who was right there:
Face means the other run missed it; Not a face means this run was wrong. What both found is not in the list
(untick "Only differences" to see it).
