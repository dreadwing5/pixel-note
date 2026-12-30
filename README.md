# Pixel Note

A note app for Linux to write, draw and type in, in the same pixel style as [Pixel PDF](https://github.com/dreadwing5/pixel-pdf). An open source take on OneNote.

**Status: the note app works and is new. Importing from OneNote and searching handwriting are planned, not built.**

![A page with typed notes, lists, highlighting and shapes](docs/page.png)

## Why

I am so frustrated with OneNote. I have so much handwriting, and I can't search through it properly. It's bulky, and 5 GB of OneDrive, seriously? I ran out of that long ago.

So I'm trying to make an open source version of it. I know there are much better solutions out there, this is just for my own use case. But with AI we can now make our own software.

## What it does

- **Write by hand** with a fountain pen, ballpoint, pencil or highlighter. The pen's pressure counts.
- **Erase** whole strokes or just a part. **Lasso** anything to move, resize, recolour or copy it.
- **Shapes:** draw one and hold still, and it becomes a clean line, circle or box.
- **Type anywhere:** titles, headings, bullets, numbers, to-dos, and any font on your PC. Typing `# `, `- ` or `[] ` starts one.
- **Tables and pictures**, also by pasting or dropping them in.
- **Paper:** lines, grid, dots, Cornell, music, blank, or *real paper* with fibres, holes and rough edges. Any colour, and A4, A5, B5, Letter, square, wide like a screen, or a page without an end.
- **Notebooks, sections and pages,** with bookmarks, names and drag to reorder. Ctrl+F finds typed words in all of them.
- **Delete a page and it gets crumpled up.** It lands in a bin, so you can get it back.
- **Export** a page, a section or a notebook as PDF or pictures, or print it.
- **Your notes stay yours:** plain files in `~/Notes`, no account and no cloud.

![The shelf with notebooks, in the dark theme](docs/shelf.png)

## What is planned

- **Search your handwriting**, not only typed text.
- **Import from OneNote**, with handwriting as real pen strokes, and a report that shows nothing was lost.
- **Backups.**
- **Bring your own model:** a local one, Claude Code, Codex or whatever you want, like in Pixel PDF.
- **Plugins**, so you can add what you need.

This is how searching handwriting could look, in the prototype:

![Searching handwriting in the prototype](docs/search.gif)

It is for Linux only. I have no plans for Windows. Let's see what happens in the future: I can't promise anything, but if this keeps me interested, I'll keep working on it.

## Install

There is no release yet. On Ubuntu 24.04 or later, with the .NET 10 SDK (`dotnet-sdk-aot-10.0`):

```
git clone https://github.com/dreadwing5/pixel-note
cd pixel-note
./install.sh
```

It goes into your home folder and needs no password. `./install.sh --remove` takes it away and leaves your notes alone. F1 in the app lists all shortcuts.

## Read more

- [docs/development.md](docs/development.md): how it is built, and how notes are stored
- [docs/decisions.md](docs/decisions.md): what was chosen and why
- [docs/design.md](docs/design.md): the study for the OneNote import, and the questions still open
- `prototype/index.html`: the first sketch of the app, to click through in a browser

## Made with AI

The design and the app were made with Claude Opus 5.6. The idea is mine, and I take full responsibility for anything that is wrong with it.

## Licence

[MIT](LICENSE). Icons from [pixelarticons](https://github.com/halfmage/pixelarticons) (MIT), GTK in C# through [GirCore](https://github.com/gircore/gir.core) (MIT). Font licences are in `src/PixelNote/Assets/fonts/LICENSE.txt`.
