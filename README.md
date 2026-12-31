# Pixel Note

A note app for Linux to write, draw and type in, in the same pixel style as [Pixel PDF](https://github.com/dreadwing5/pixel-pdf). An open source take on OneNote.

If you like cats like me, and taking notes, you may want to check this app out. It has two themes, Lo-fi and Dusk, both inspired by my own site, [dreadwing5.dev](https://dreadwing5.dev).


![A page being written by hand, with a photo of Linus Torvalds and his middle finger, the Claude star and a cat](docs/pixel-note.gif)

## Why I made it

I always wanted OneNote to be great. It has been my favourite and my main way of taking notes ever since college.

But Microsoft, being Microsoft, has really poor support for Linux. And what's the point of Copilot? I don't want Copilot, I just want to search through my handwriting. Is that possible? Not properly, no. Then there is the 5 GB of OneDrive, which I ran out of long ago.

<a href="https://tenor.com/view/space-force-microsoft-microsoft-update-update-fuck-gif-24955862"><img src="docs/fuck-microsoft.gif" width="420" alt="John Malkovich in Space Force, shouting: Fuck Microsoft!"></a>

So I'm making my own.

Congratulations OneNote, you are being open sourced.

<a href="https://tenor.com/view/rogue-one-k2so-please-do-not-resist-dont-resist-star-wars-gif-22411289"><img src="https://media1.tenor.com/m/ugCW15BSaooAAAAC/rogue-one-k2so.gif" width="420" alt="The droid K-2SO in Rogue One: Please do not resist."></a>

There might be other note apps that are way better than this one. This is for my own use, but it's going to be my daily driver on Ubuntu, so I'll be adding a lot to it. It's my main focus now.

<a href="https://tenor.com/view/plan-gif-19575319"><img src="https://media1.tenor.com/m/JE0YXVxsu_4AAAAC/plan.gif" width="420" alt="Star-Lord in Guardians of the Galaxy: I have part of a plan!"></a>

I hope this inspires you to make whatever Windows alternative you have been thinking about. I also made a PDF reader, [Pixel PDF](https://github.com/dreadwing5/pixel-pdf), as my alternative to Edge and Adobe Acrobat, so go check that out. I just like making cool stuff with a simple design.

## What it does

**Write and draw**

![Notes about black holes, with formulas and drawings, written by hand](docs/write.gif)

**Type**

![Typing a heading, a list, a table and to-dos](docs/type.gif)

**On any paper**

![The same page on a grid, on dots and on real paper](docs/paper.gif)

![Für Elise, written by hand on a music sheet](docs/music.gif)

**Delete it, and get it back**

![A page is crumpled up and thrown away, then brought back](docs/crumple.gif)

**Dusk and Lo-fi**

![Switching between the light and the dark theme](docs/themes.gif)

Your notes are plain files in `~/Notes`. No account, no cloud.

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

## Made with AI

To be honest, the design and the art style are mine, and everything else was done by Claude Opus 5.6. So that's 99% Claude. I just did the 1%, because I'm a dumb human.

Me, talking to Claude about stuff I don't know about:

<a href="https://tenor.com/view/star-lord-like-plan-sucks-let-me-gif-18108880"><img src="docs/your-plan-sucks.gif" width="420" alt="Star-Lord in Avengers: Infinity War: I like your plan, except it sucks, so let me do the plan and that way it might be really good."></a>

Me, trying to get this done:

<a href="https://tenor.com/view/xqc-claude-faster-whiplash-gemini-gif-17858988130879537003"><img src="https://media1.tenor.com/m/99ffFYT9_2sAAAAC/xqc-claude.gif" width="420" alt="xQc as the teacher in Whiplash, shouting at the drummer to go faster"></a>

But I'm going to read the whole code. That's my goal for 2027. A lot of people called me out when I shared my personal website, and I took it to heart. So this is my principle now: I make a prototype, and then I learn everything about it. Making things is not the same as learning, and we humans need to adapt and learn a lot too.

The idea is built, and that's the great part: I have something solid to work towards, and it will keep me motivated. If anything is wrong with it, I take full responsibility.

## Licence

[MIT](LICENSE). Icons from [pixelarticons](https://github.com/halfmage/pixelarticons) (MIT), GTK in C# through [GirCore](https://github.com/gircore/gir.core) (MIT). Font licences are in `src/PixelNote/Assets/fonts/LICENSE.txt`.
