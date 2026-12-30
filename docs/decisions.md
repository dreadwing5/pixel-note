# Decisions

What was chosen, why, what it costs, and when to look at it again. Newest first. These are **proposed** and wait for the owner's approval; `design.md` has the evidence.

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
