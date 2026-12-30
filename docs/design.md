# Pixel Note: design

Status: proposal, 30 December 2026, for the import from OneNote and what builds on it. The note app itself was built first and differs in places: [decisions.md](decisions.md) says where. The [prototype](../prototype/index.html) shows the first idea of the screens.

**Verified** means I read the source or ran it. **Assumed** means I did not. Tests used only public sample files, never your notes.

## 1. Goal and answer

Pixel Note is a native Linux note app in the style of Pixel PDF. It exists for one reason above all: **searching handwriting**, which OneNote does not do well enough for its owner, without a bulky program or a full OneDrive.

Its first job is to bring over all your OneNote notebooks: handwriting above all, then text, images, tables, attachments, audio, tags, page layout and the notebook, section and page tree.

**Handwriting can come over as real strokes with pen pressure, on Linux.** The way is to read the OneNote section files (`.one`) directly. On one public sample I recovered all 252 strokes, every one with pressure. Your own files are not tested yet.

**No existing importer should be trusted without checks.** The best C# library returned 14 of those 252 strokes and no pressure, and gave no warning. Pixel Note therefore needs its own ink reader and a strict completeness check. Both are in this design.

## 2. The notes to bring over

The notebooks are online in OneDrive, with next to no copies on disk. How many pages there are, and how much of them is handwriting, is not known yet. An old Windows installation may still hold notes that never synced, so it is **not erased until the import is proven**.

What was found on the owner's own PC is in `private/`, which stays out of Git.

### Getting the notebooks out

1. **OneNote on the web, on Linux.** Right-click a notebook and choose **Export notebook**. You get a ZIP. This works only for notebooks in a personal OneDrive, and a very large notebook may be refused ([Microsoft](https://support.microsoft.com/en-us/office/export-and-import-onenote-notebooks-a4b60da5-8f33-464e-b1ba-b95ce540f309)). Do this for every notebook.
2. **OneNote on Windows.** Use File > Export > Notebook, format `.onepkg`. This is the better copy if Windows still starts, or in a Windows virtual machine. Sync first.

Keep both kinds for at least one notebook, so the two can be compared.

## 3. How OneNote stores ink

- **Desktop `.one`** is a "revision store": a graph of objects with old versions kept beside new ones ([MS-ONESTORE](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-onestore/ae670cd2-4b38-4b24-82d1-87cfb2cc3725)).
- **OneDrive `.one`** holds the same objects in a different wrapper (FSSHTTP). Bytes 48 to 63 of the file tell the two apart. Verified in the specification and on samples.
- **`.onepkg`** is a Windows cabinet archive holding a whole notebook folder.
- **Ink is not documented.** [MS-ONE](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-one/73d22548-a613-4350-8c23-07d15576be50) does not mention it; I searched the full text. Open source projects worked it out: each stroke is a list of X values, then Y, then pressure, using the simplest number packing from [ISF](https://learn.microsoft.com/en-us/uwp/specifications/ink-serialized-format), Microsoft's ink format. It is not a whole ISF file.
- **Ink sits in two places:** drawn on the page, or inside a text box when OneNote treats it as handwriting. The second place is the one importers miss.
- **Pressure is present in both `.one` formats** when the pen recorded it. Verified on samples.
- **Large attachments can sit outside the section**, in a `<section>_onefiles` folder. Whether the web export includes that folder is unknown.

## 4. Import routes

| Route | Ink | Layout | Effort | What is lost | Needs |
|---|---|---|---|---|---|
| **A. Read `.one` and `.onepkg` directly** | Strokes with pressure, colour and width | Exact positions | Large, less with a library | Locked sections; anything we fail to decode, which gets reported | A one-time export. No sign-in by the app. |
| **B. OneNote on Windows, through its COM interface** | Full ink as ISF (assumed) | Exact, as XML | Medium | Little known. Page history needs separate work. | Windows, desktop OneNote and your account |
| **C. Microsoft Graph** | InkML, if it works | Only top-level boxes keep positions | Medium | Fine layout, page background, some ink | Sign-in and an app registration |
| **D. PDF or `.mht` export** | A picture of the ink | Looks right, not editable | Small | Strokes, pressure, structure | Windows |

**On B:** [`GetPageContent`](https://learn.microsoft.com/en-us/office/client-developer/onenote/application-interface-onenote) can return ink and images inside the page XML. Microsoft's own MIT-licensed [WPF code](https://github.com/dotnet/wpf) shows how to read ISF in C#. That the ink inside is ISF comes from another project's source, not from Microsoft's page.

**On C:** Ink through `includeInkML=true` was announced as a [2017 beta](https://devblogs.microsoft.com/microsoft365dev/onenote-ink-beta-apis/). The post says some ink from the Windows app is not returned. The [current reference](https://learn.microsoft.com/en-us/graph/api/page-get?view=graph-rest-1.0) does not list the parameter, though Obsidian Importer still uses it. The limit is [400 requests an hour](https://learn.microsoft.com/en-us/graph/throttling-limits), and every image is a request. Microsoft itself [warns against using it for backups](https://learn.microsoft.com/en-us/graph/onenote-get-content).

### Existing open source

| Project | Language, licence, last change | Ink | Use for us |
|---|---|---|---|
| [OfficeIMO.OneNote](https://github.com/EvotecIT/OfficeIMO) 4.1.0 | C#, MIT, Dec 2026 | Page ink only; pressure lost | **Base library** |
| [onenote.rs](https://github.com/msiemens/onenote.rs) and one2html | Rust, MPL-2.0 and MIT, Dec 2026 | All strokes; pressure still in an [open pull request](https://github.com/msiemens/onenote.rs/pull/60) | Reference for the format |
| [oxnote](https://github.com/anweisen/oxnote) | Rust, MIT or Apache-2.0, Dec 2026 | All strokes; its documents disagree on pressure | **Second reader for checks** |
| [hrot-onenote](https://github.com/polednik-xyz/hrot-onenote) | Rust, MPL-2.0, Dec 2026 | Strokes with pressure, desktop files only | Reference |
| [BetterNotes](https://github.com/Nexus-2-1/BetterNotes) | C#, MIT, Dec 2026 | Pressure, desktop files only | Reference; the app is Windows only |
| Joplin converter | Rust, MPL-2.0, Dec 2026 | Ink becomes an SVG picture | No |
| [Obsidian Importer](https://github.com/obsidianmd/obsidian-importer) | TypeScript, MIT, Dec 2026 | SVG picture; same pressure mistake as OfficeIMO | No |
| [onenote-md-exporter](https://github.com/alxnbl/onenote-md-exporter) | C#, GPL-3.0, Dec 2026 | Lost, by its own table | No |
| [OneNoteViewer](https://github.com/emsi/OneNoteViewer) | Rust and GTK 4, GPL-3.0, Oct 2026 | Not drawn yet | Useful today for reading typed notes |
| [Notecraft](https://github.com/joshmaster2165/Notecraft) | Rust and web, no licence, Oct 2026 | Says yes, but not tested on real ink files | Cannot reuse |
| [libmson](https://github.com/blu-base/libmson) | C++, LGPL-2.1, Mar 2021 | Partial | Abandoned |

**Xournal++** is worth an export, not a storage format. It has fixed pages and [keeps a width per segment](https://xournal.sourceforge.net/manual.html), not pressure. It has no OneNote-style tables or tags.

### What I measured with OfficeIMO

I ran version 4.1.0 on 51 public sample files, in a temporary folder. It read 47. Of the four failures, one was an empty placeholder and three are parser test files with unusual headers.

- It read both `.one` formats and a compressed `.onepkg` test file. It also ran as a Native AOT program with no build warnings, which our stack needs.
- **Pressure was lost in every file.** The pressure identifier in its source has its bytes in the wrong order, so it never matches real files.
- **Handwriting inside text boxes was dropped** with no diagnostic: 14 of 252 strokes came back from one sample.
- **Both gaps can be closed from outside.** The library also exposes the raw objects. Using only those, I read all 252 strokes, 17,710 points and the pressure of each.
- It has no field for page colour or ruled lines, and it cannot open locked sections.
- Its default size limits are too small for big notebooks and must be raised. Another project found that [older version 3.6.2 failed](https://github.com/anweisen/oxnote/blob/main/docs/research/onenote-write-experiments.md) on files from a recent OneNote. I could not retest that.

## 5. Recommendation

**Main route: A**, in C#. Use OfficeIMO.OneNote for the file formats, text, tables and attachments. Write our own ink reader on top of its raw objects. Send both fixes back to the project, so our part can shrink later.

**Fallback: B**, for any notebook that A cannot carry completely. Run a small export tool once in a Windows virtual machine. It saves the page XML and the ink, and Pixel Note reads that folder. B also gives a trusted count from OneNote itself. A PDF of each notebook from Windows is a cheap safety copy whichever route is used.

**If OfficeIMO fails on your files:** use onenote.rs through a small C interface. It is mature, but adds a Rust toolchain and still needs the pressure patch. Writing a parser from nothing is the last resort.

**Do not use C.** It is the only route where you sign in to the app, and the least certain for ink.

## 6. Data model and files on disk

One notebook is one plain folder. There is no database that notes depend on.

```
Notebook/
  notebook.json                 name, colour, order of sections
  Section group/Section/
    section.json                name, colour, order and indent of pages
    Page title.3f9c/
      page.json                 text boxes, tables, tags, images and their positions
      ink.inkml                 strokes
      page.html                 a readable copy, made by the app
      files/                    images, attachments, audio, PDFs, with their real names
  _import/                      the report, and a copy of the original .one files
```

- **`page.json`** is the source of truth for everything except ink. It holds a list of blocks: text, table, image, file, audio, ink. Each has a position in points from the top left, a stacking order and an id. Unknown properties are kept under `unmapped`.
- **`ink.inkml`** uses [InkML](https://www.w3.org/TR/InkML/), an open W3C format. Each stroke keeps X, Y and pressure as OneNote's whole numbers, with colour, width, opacity and pen tip. Scaling is stored apart, so nothing is rounded.
- **`page.html`** opens in any browser with text and ink in place. It is rebuilt when a page is saved and never read back.
- **Search** uses an index under `~/.cache` that can be deleted at any time. It includes OneNote's own handwriting and picture recognition where the file has it.
- **Ids come from OneNote's ids**, so importing twice updates a page instead of doubling it. A page you have edited in Pixel Note is never overwritten; the new version is added beside it.
- Saves write a temporary file first, then replace the old one.

## 7. Proving that nothing was lost

The rule: **every object on a page is either written or listed as not carried over.** A count that does not balance marks the page incomplete. This would have caught the 238 missing strokes.

1. **Originals.** Open read-only. Take a SHA-256 of each file before and after, and keep a copy in `_import/`.
2. **Count the source.** Walk the raw objects of each page's current version, separately from the converter. Count strokes, points, strokes with pressure, paragraphs, characters, images, tables, cells, files, audio and tags. An object type we do not know is counted too.
3. **Count the result.** Read the saved page back from disk and count again. Compare file sizes and checksums for images and attachments.
4. **Ask a second reader.** During development, compare with oxnote, and with OneNote on Windows for at least one notebook.
5. **Look.** Compare pages with a PDF from OneNote. Counts do not catch a stroke in the wrong place.

The report opens after each import and is saved as HTML and JSON. It has one row per page, with source and result counts and a status:

- **Complete:** all counts match.
- **Partly carried over:** each lost item is named, with its reason.
- **Not readable:** for example a locked section.

It also lists sections named in the notebook's contents file but missing from the export. Deleted pages, old page versions and conflict copies are counted and shown as "not imported" unless you ask for them.

Expected gaps at first: locked sections, editable equations (kept as text), OneNote links to pages in notebooks that are not imported, and embedded web videos (kept as links).

## 8. First version

**In:**
- Import from a folder, ZIP, `.one` or `.onepkg`, with the report.
- Notebook, section and page tree, with search in typed text and handwriting.
- Pages on a free canvas that match OneNote's layout, with zoom.
- Pen with pressure, highlighter, eraser, select and move, undo.
- Text boxes with basic formatting, lists, to-do tags and pasted images.
- Export a page or section to PDF.

**Out, for now:** sync, phone or web versions, sharing, writing `.one` files, audio recording (imported audio opens in your player), table and equation editing, and Xournal++ export.

### Wanted, not designed yet

These came from the owner after the study above. Nothing about them was tested.

- **Searching handwriting.** OneNote's own recognition is imported where a file has it, but new ink and many old pages have none. Pixel Note then needs recognition of its own on this PC. Pixel PDF's recogniser is made for print and is not expected to read handwriting, so finding a model that does is a study of its own, **before milestone 4**.
- **Bring your own model.** Ask questions about your notes with a local model, Claude Code, Codex or Antigravity. Pixel PDF's `Ask/Helpers` can be copied. As there, a cloud model gets only what a question is about.
- **Plugins.** Native AOT cannot load C# code at run time, so a plugin would be a separate program that talks to Pixel Note, or a script. To be decided once the first version works.

Linux only. Windows is not planned.

## 9. Stack and look

- **Same stack as Pixel PDF:** C# on .NET 10 with Native AOT, GTK 4 and libadwaita through GirCore, installed in the home folder. I found no reason to change it. GTK reports [pen pressure](https://docs.gtk.org/gdk4/enum.AxisUse.html), and the GirCore version in use has the pen classes.
- **New code:** Pixel PDF stores pen strokes without pressure, so the ink canvas is new. Its PDF engine can draw printouts sharply.
- **Look:** Pixel PDF's Dusk and Lo-fi themes, its fonts, icons and the pixel cat, as the owner asked. Note paper stays light in Lo-fi, because imported ink was chosen for light paper.
- **Sharing code:** copy the theme, style and `Ui/Pixel` files first. Make a shared library once both apps are stable.
- **Three parts:** `PixelNote.Import` (no UI, also a command-line tool), `PixelNote.Notes` (model and files) and the app.
- **Repo:** on GitHub under the MIT licence. For now it holds only this design.

### What the prototype proposes

Open `prototype/index.html` in a browser. It is a sketch with made-up notes; none of its code goes into the app.

- **Search comes first.** The shelf has one large field under the picture. Ctrl+F opens the same field anywhere.
- **Results show your own ink**, cut out of the page, not the text that was read. You see at once whether a match is right. Words the app is unsure about are listed apart, under "Not sure about these".
- **Typing never moves the page.** The Find button, Enter or a click on a result does.
- **One field for finding and asking.** A question gets an answer with links to the pages it came from.
- **A page looks like paper** in both themes, with the title and date on top and everything else where you put it.
- **The tools are those of Pixel PDF.** Colours and sizes hide when they are not used, finished text can be dragged, and a closed side panel still marks which one it was. Marking an area can copy handwriting as text.
- **To-dos of all notebooks** are together in one panel.
- **The import ends with its report:** strokes in OneNote against strokes saved, for every page, and the reason wherever something is missing.

## 10. Milestones

1. **Prove the import on one real notebook.** A command-line tool reads one section file and one exported notebook, and prints counts only. **Stop here if strokes or pressure do not balance**, and move to the fallback.
2. **Save and report.** The folder format, the completeness report and `page.html`. You compare 20 pages with OneNote.
3. **Import all notebooks.** Fix or list every gap. Only now is it safe to give up Windows.
4. **Viewer.** Tree, canvas, themes, search, with handwriting if the study before it finds a model that reads it.
5. **Pen.** Pressure ink, eraser, select, undo.
6. **Text.** Typing, lists, tags, images, PDF export. This completes the first version.

After milestone 3 your notes are safe and readable in a browser, even if the app is never finished.

## 11. Risks

| Risk | What we do |
|---|---|
| OfficeIMO cannot read files from your OneNote version | Milestone 1 tests this first; then onenote.rs, then Windows |
| Ink is undocumented, so a rare kind may be missed | Unknown objects are counted and reported; raw data is kept |
| The web export leaves something out | Compare one notebook with its Windows `.onepkg` |
| Notes that never synced | Check the old Windows installation before erasing it |
| Very large notebooks use too much memory | Import one section at a time; read images from disk when needed |
| A library update changes results | Pin the version; run public samples with known counts as tests |
| No model on this PC reads the owner's handwriting well enough | Study it early, on samples; search what OneNote recognised meanwhile |
| Pixel Note turns into a long project | Milestones 1 to 3 are useful alone |

## 12. Questions for you

1. **Are all notebooks in a personal OneDrive?** Work or school notebooks need Windows to export.
2. **Does Windows still start?** If so, sync OneNote and export `.onepkg` files before anything else.
3. **May the import tool read your notes on this PC?** It would work offline and print only counts. Milestone 1 needs this.
4. **Are any sections locked with a password?** Unlock them in OneNote and remove the password before exporting.
5. **Do you need old page versions and deleted pages?** I would leave them out and keep the originals.
6. **Where should notebooks live?** I suggest one folder, included in a backup.
7. **Does the prototype work the way you want?** What is missing or in the way?
8. **Build, or adopt?** oxnote is the closest open project, but it is young and not native C#. If you mainly want to read old notes, milestones 1 to 3 plus a browser may be enough.
