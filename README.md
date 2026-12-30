# Pixel Note

A note app for Linux to write, draw and type in, in the same pixel style as [Pixel PDF](https://github.com/dreadwing5/pixel-pdf). An open source take on OneNote.

If you like cats like me, and taking notes, you may want to check this app out. It has two themes, Lo-fi and Dusk, both inspired by my own site, [dreadwing5.dev](https://dreadwing5.dev).

**Status: the note app works and is new. Importing from OneNote and searching handwriting are planned, not built.**

![A page with typed notes, lists, highlighting and shapes](docs/page.png)

## Why I made it

I always wanted OneNote to be great. It has been my favourite and my main way of taking notes ever since college. That's 8 years now, even at work.

But Microsoft, being Microsoft, has really poor support for Linux. And what's the point of Copilot? I don't want Copilot, I just want to search through my handwriting. Is that possible? Not properly, no. Then there is the 5 GB of OneDrive, which I ran out of long ago.

So I'm making my own, and it's open source. There might be other note apps that are way better than this one. This is for my own use, but it's going to be my daily driver on Ubuntu, so I'll be adding a lot to it. It's my main focus now.

I have ditched Windows completely. The C drive gets nuked next, and then I'm finally Windows free.

Fuck Windows, let's open source everything.

<a href="https://tenor.com/view/space-force-microsoft-microsoft-update-update-fuck-gif-24955862"><img src="docs/fuck-microsoft.gif" width="420" alt="John Malkovich in Space Force, shouting: Fuck Microsoft!"></a>

Congratulations, you are being open sourced.

<a href="https://tenor.com/view/rogue-one-k2so-please-do-not-resist-dont-resist-star-wars-gif-22411289"><img src="https://media1.tenor.com/m/ugCW15BSaooAAAAC/rogue-one-k2so.gif" width="420" alt="The droid K-2SO in Rogue One: Please do not resist."></a>

I hope this inspires you to make whatever Windows alternative you have been thinking about. I also made a PDF reader, [Pixel PDF](https://github.com/dreadwing5/pixel-pdf), as my alternative to Edge and Adobe Acrobat, so go check that out. I just like making cool stuff with a simple design.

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

To be honest, the design and the art style are mine, and everything else was done by Claude Opus 5.6. So that's 99% Claude. I just did the 1%, because I'm a dumb human.

But I'm going to read the whole code. That's my goal for 2027. A lot of people called me out when I shared my personal website, and I took it to heart. So this is my principle now: I make a prototype, and then I learn everything about it. Making things is not the same as learning, and we humans need to adapt and learn a lot too.

The idea is built, and that's the great part: I have something solid to work towards, and it will keep me motivated. If anything is wrong with it, I take full responsibility.

## Licence

[MIT](LICENSE). Icons from [pixelarticons](https://github.com/halfmage/pixelarticons) (MIT), GTK in C# through [GirCore](https://github.com/gircore/gir.core) (MIT). Font licences are in `src/PixelNote/Assets/fonts/LICENSE.txt`.
