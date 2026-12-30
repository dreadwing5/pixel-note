# Pixel Note

A note app for Linux that lets you search your own handwriting. An open source take on OneNote, in the same pixel style as [Pixel PDF](https://github.com/dreadwing5/pixel-pdf).

**Status: planned. The app is not built yet. There is a [design](docs/design.md) and a prototype you can click through.**

![Searching handwriting in the prototype](docs/search.gif)

## Why

I am so frustrated with OneNote. I have so much handwriting, and I can't search through it properly. It's bulky, and 5 GB of OneDrive, seriously? I ran out of that long ago.

So I'm trying to make an open source version of it. I know there are much better solutions out there, this is just for my own use case. But with AI we can now make our own software.

## What is planned

- **Search your handwriting**, not only typed text.
- **Import from OneNote**, with handwriting as real pen strokes, and a report that shows nothing was lost.
- **Your notes stay yours:** plain files in a folder, no account and no cloud.
- **Bring your own model:** a local one, Claude Code, Codex or whatever you want, like in Pixel PDF.
- **Plugins**, so you can add what you need.
- **Pixel art**, like the rest of my apps.

It will be packaged for Linux. I have no plans for Windows. Let's see what happens in the future: I can't promise anything, but if this keeps me interested, I'll keep working on it.

## Try the prototype

Download this repo and open `prototype/index.html` in a browser. The notes in it are made up, nothing is saved, and it sends nothing anywhere. You can search, draw, type, move text, erase, bring over a sample export and see its report, and switch between the light and the dark theme.

It shows how the app could look and work. It does not read handwriting (it knows what its sample says), has no AI in it and cannot open OneNote files.

## Read more

- [docs/design.md](docs/design.md): how it could work, what was tested, and the questions still open
- [docs/decisions.md](docs/decisions.md): what is proposed and why

## Made with AI

The design was written with Claude Opus 5.6, and the app will be made with AI too. The idea is mine, and I take full responsibility for anything that is wrong with it.

## Licence

[MIT](LICENSE). The prototype uses icons from [pixelarticons](https://github.com/halfmage/pixelarticons) (MIT) and fonts whose licences are in `prototype/fonts/LICENSE.txt`.
