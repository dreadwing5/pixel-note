# How it is built

C# on .NET 10, compiled to machine code with Native AOT. GTK 4 and libadwaita for the windows through GirCore, Cairo and Pango to draw the page. No other packages. [decisions.md](decisions.md) says why, and what each choice costs.

## Build it

You need the .NET 10 SDK with Native AOT (`dotnet-sdk-aot-10.0` on Ubuntu), GTK 4.14 and libadwaita 1.5.

```
./install.sh                        # builds it and installs into your home folder; no password needed
./install.sh --remove               # takes the program away, leaves your notes
./package.sh                        # builds the .deb into dist/
dotnet test tests/PixelNote.Tests   # runs the tests
dotnet tool restore && dotnet csharpier format src tests
```

To try a change without touching your own notes, give it a home of its own: `HOME=/tmp/try XDG_CONFIG_HOME=/tmp/try/.config dotnet run --project src/PixelNote`.

## The code

| Folder | What is in it |
|---|---|
| `src/PixelNote/Notes` | Notebooks, sections, pages and what is on them, their files, the bin, finding words. Knows nothing of windows |
| `src/PixelNote/Draw` | Drawing a page: paper, ink, text, tables. The same code for the screen, small pictures, PDF and print |
| `src/PixelNote/Data` | Settings |
| `src/PixelNote/Ui` | The windows. `Canvas*` is the page area, `Pixel` the cat and the scenes |
| `tests/PixelNote.Tests` | Tests, on notes they write themselves in a temporary folder |

A page is a `Leaf`, which never changes: an edit makes a new one, and undo goes back to an earlier one. `Typist` is the text editor, without a window, so it can be tested. The page area draws tiles away from what moves and lays the stroke being drawn on top.

## Files on your PC

| Where | What |
|---|---|
| `~/Notes` | The notes. Another folder can be chosen in the settings |
| `~/.config/pixel-note/settings.json` | Settings, and where you were in each notebook |

```
Notes/
  Physics/
    notebook.json          name, colour, order of the sections
    Lab work/
      section.json         name, colour, order of the pages
      <page id>/
        page.json          paper, texts, tables, places of the pictures
        ink.inkml          strokes with pressure and time, in the W3C format InkML
        files/             the pictures
  .bin/                    what was thrown away
```

Every file is written beside the old one first and then swapped in. A page that cannot be read is shown as such, and its files are never written over.
