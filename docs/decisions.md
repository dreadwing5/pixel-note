# Decisions

What was chosen, why, what it costs, and when to look at it again. Newest first. The entries about the import are **proposed** and wait for the owner's approval; `design.md` has the evidence.

## 2026-12-31: The title and the date are on the page

**Decision.** Every page has its title at the top, with the day it was begun below it, as in OneNote. It is the same title as in the bar and on the side, and it is in exports and prints. A click on it writes in it, and Enter goes on below.

**Why.** The owner wants to write a heading where one would on paper, and have that be the name of the page.

**Trade-off.** Pages made before this may have notes in that place. The title and the date are left out there, so nothing is covered, and the title is only in the bar. A page remembers in `headed` that its title was there first, so underlining it does not hide it. A title written by hand is not read, so it does not name the page.

## 2026-12-31: Texts have two handles and no frame

**Decision.** With the text tool, a text has a handle left of its first line, which moves it, and a thin grip on its right edge, which makes it narrower or wider. The words wrap again while it is dragged, and the letters keep their size. The grip only shows under the mouse. The handle also stays while the text is typed, and typing goes on where it was. A table has only the handle, as its columns have their own edges.

**Why.** The owner wants texts to work as in OneNote, with less to look at. A bar and a frame were tried first and were distracting, and faint dots were too hard to see.

**Trade-off.** The handle covers a little of what is left of a text while it is typed. The grip has to be found with the mouse.

## 2026-12-31: Infinite pages, one at a time

**Decision.** A new notebook gets infinite pages, as in OneNote: they fill the view and grow to the right and downwards. The size is chosen for a whole section, so a section can also have A4 or another size, and then its pages lie one below the other as before. A PDF or a print cuts an infinite page into sheets of a chosen size. This replaces "Pages of a size, not one endless surface" as the usual way.

**Why.** The owner wants to write without edges, and a size only matters when something leaves the app.

**Trade-off.** Infinite pages cannot lie below each other, so only one is shown at a time. In the file they are what endless pages were, so older versions can still read them. A page that has more on it than fits a size stays infinite when its section gets that size, so nothing is cut off.

## 2026-12-31: Toolbar and tool options

**Decision.** The bar over the page is the toolbar. What floats below it, with the colours and sizes of the tool in hand, is the tool options. Sections, pages and notebooks have a menu on a right click and no button for it. Menus say what they do in one verb: Rename, Duplicate, Delete.

**Trade-off.** Nothing on the screen shows that there is a menu.

## 2026-12-31: Handlers are let go of on the window's thread

**Decision.** Everything that gets a handler and may go away while the app runs is marked with `Kept()`, from `Ui/Handlers.cs`. This keeps its handlers until the window's own thread frees them.

**Why.** GirCore 0.8.1 frees a widget on the window's thread but its handlers on the thread of the garbage collector. When both happened at once, GLib ended the app: `invalid_closure_notify: assertion failed`. Choosing colours makes the strip of tools anew each time, so that is where it struck. With `DOTNET_GCgen0size=0x8000`, which makes the collector run all the time, the app fell over after 129 colours. With this it was still there after 700.

**Trade-off.** It is easy to forget `Kept()` on something new, and it reads a private field of GirCore, so an update of GirCore can break it.

**Revisit when** GirCore frees handlers on the right thread. The preview of 0.9.0 does not yet.

## 2026-12-30: The note app first, the import later

**Decision.** Writing, drawing, typing and organising are built first. Backups, the OneNote import and AI follow. This turns the milestones in `design.md` around.

**Why.** The owner asked for a good note app first, made with the later parts in mind.

**Trade-off.** The page model was made before a real OneNote page was read. The old Windows partition has to stay until the import is proven.

**Revisit when** the import starts. It may need things a page cannot hold yet, such as attachments and audio.

## 2026-12-30: Pages of a size, not one endless surface

**Decision.** A section is a pile of pages, one below the other, each with its own paper. A page can also be endless: it grows downwards as it is filled.

**Why.** Real paper, printing and PDF need a size, and it is what GoodNotes and Samsung Notes do. The endless page is there for OneNote pages, which have no size.

**Trade-off.** An endless page grows down, not sideways, so a very wide OneNote page will have to be made wider when it is imported.

**Revisit when** imported pages do not fit.

## 2026-12-30: Our own text editor on the page

**Decision.** Text and table cells are edited by our own code (`Typist`), drawn with Pango. Not by a GTK text field laid over the page.

**Why.** The text looks the same while it is typed, on the finished page, in the small pictures and in a PDF, at any zoom and on ruled lines.

**Trade-off.** Everything a text field does by itself had to be written: caret, selecting, undo, input methods. Screen readers cannot read the page. There is no spell check, and text from right to left was not tested.

**Revisit when** one of those is needed.

## 2026-12-30: Ink lies above everything else

**Decision.** Texts, tables and pictures can be put before or behind each other. Ink is always on top, and a highlighter mixes with what is under it.

**Why.** One writes on a picture or a table, hardly ever under it.

**Trade-off.** Ink in OneNote that lies behind a picture will be seen before it.

**Revisit when** imported pages look wrong because of it.

## 2026-12-30: A bin instead of a question

**Decision.** Nothing asks "are you sure?" when it is thrown away. It goes into `.bin` in the notes folder and stays there until the bin is emptied.

**Why.** Undo is quicker than answering a question, and it also helps when the mistake is noticed late.

**Trade-off.** The bin takes space until someone empties it.

**Revisit when** it grows too large by itself.

## 2026-12-30: No readable HTML copy of a page yet

**Decision.** `page.html` from the design is not written. JSON, InkML and the pictures are.

**Why.** Both formats can be read without the app, PDF export gives a copy for people, and writing a third file at every save costs time.

**Trade-off.** A folder of notes cannot be looked at in a browser.

**Revisit when** backups are made: a PDF or HTML beside them may be worth it.

## 2026-12-30: One project, not three

**Decision.** The app is one project with folders. `Notes` knows nothing of windows.

**Why.** Smaller, and nothing else uses the parts yet.

**Trade-off.** Nothing but care keeps `Notes` apart from the windows.

**Revisit when** the import becomes a program of its own.

## 2026-12-30: A prototype in HTML, before any app code

**Decision.** The screens are tried out as a small web page in `prototype/`, with made-up notes. It is not the start of the app and none of its code is kept.

**Why.** The owner asked for a design or prototype only, in the style and with the ideas of Pixel PDF. A web page can be clicked through without building anything, and is quick to change.

**Trade-off.** It cannot show how a real pen feels in GTK, or how well handwriting is read. The pictures, colours and icons are copies and do not follow Pixel PDF by themselves.

**Revisit when** the app has the same screens. Then the prototype can go.

## 2026-12-30: MIT licence, Linux only

**Decision.** Open source under MIT, packaged for Linux. No Windows version is planned.

**Why.** The owner asked for both. MIT also fits OfficeIMO.OneNote, which is MIT.

**Trade-off.** Others may close their version. People who still use Windows cannot use it.

**Revisit when** the owner changes their mind.

## 2026-12-30: Read OneNote's files directly

**Decision.** Import from exported `.one` and `.onepkg` files with the C# library OfficeIMO.OneNote, and our own reader for ink on top of its raw objects. Not through Microsoft's online interface.

**Why.** It works offline, without signing in, and keeps strokes and pen pressure. The library alone returned 14 of 252 strokes in a sample and no pressure; with our own reader all 252 came back.

**Trade-off.** Microsoft does not document ink, so rare kinds may be missed. Locked sections cannot be read. The owner has to export each notebook once.

**Revisit when** milestone 1 shows that a real notebook does not balance. Then OneNote on Windows is the fallback.

## 2026-12-30: A notebook is a plain folder

**Decision.** One folder for each page: JSON for its contents, InkML for strokes, and a readable HTML copy. No database that the notes depend on.

**Why.** The notes stay readable without the app, and any backup works.

**Trade-off.** Many small files, and search needs an index of its own, which can be rebuilt.

**Revisit when** large notebooks open slowly.

## 2026-12-30: The same stack and look as Pixel PDF

**Decision.** C# with Native AOT, GTK 4 and libadwaita, in the Dusk and Lo-fi themes with the pixel art.

**Why.** The owner asked for a native app in the same style. The code for themes and pixel art can be copied.

**Trade-off.** The page canvas and pen input with pressure are new work.

**Revisit when** the owner wants another look.
