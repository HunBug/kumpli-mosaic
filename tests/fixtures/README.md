# Test files

Everything here is made up or free to use. **No real family data, ever** (`AGENTS.md`, red line 2).

`archive/` plays the part of the archive. Tests scan it in place and prove that it is unchanged afterwards. Tests
that need to move, add or break files work on a temporary copy.

| File | What it is for | Where it came from |
|---|---|---|
| `trip/IMG_20140718_103000.jpg` | Date in the metadata and in the file name | ffmpeg test pattern, date set with exiftool |
| `trip/DSCN0042.JPG` | Upper-case ending, date only in the metadata | ffmpeg test pattern |
| `trip/turned.jpg` | 600x400 stored, orientation 6: upright it is 400x600 | ffmpeg test pattern |
| `trip/no-date-anywhere.png` | Only the file system date | ffmpeg mandelbrot |
| `trip/phone.heic` | HEIC as phones write it | converted from `DSCN0042.JPG` with libvips |
| `trip/broken.jpg` | A picture by name only | plain text |
| `trip/VID_20190501_120000.mp4` | A video, date in the name | ffmpeg test pattern, 1 second |
| `Válogatás 2009/másolat a kirándulásról.jpg` | Accents and spaces; the same bytes as `DSCN0042.JPG` | copy |
| `notes/2011-03-15 napló.txt` | Hungarian text | written for this |
| `notes/empty.txt` | A file of zero bytes | - |
| `sound/voice-note.wav` | Audio | ffmpeg sine tone, 1 second |
| `faces/mona-lisa.jpg` | One face | Leonardo da Vinci, public domain, Wikimedia Commons, made smaller |
| `faces/pearl-earring.jpg` | One face | Johannes Vermeer, public domain, Wikimedia Commons, made smaller |
| `faces/night-watch.jpg` | Many faces | Rembrandt, public domain, Wikimedia Commons, made smaller |
