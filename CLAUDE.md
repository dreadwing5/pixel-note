# Pixel Note

A native Linux note app: handwriting, typing, tables and pictures on paper. `docs/development.md` says how it is built and tested, `docs/decisions.md` why. Import from OneNote, handwriting search, backups and AI come later: `docs/design.md` is the study for them, and its section 12 has questions the owner has to answer before the import is started. `prototype/` is the first sketch in HTML; none of its code is used.

## The notes are precious and private

- Never put a note, an export, a page picture or a notebook's name in Git, in an issue, or on any outside service. `.gitignore` keeps `private/` and OneNote files out; check what you add all the same.
- Read originals only as copies, and never change them. Test with made-up notes or public sample files, in a home folder of their own, never in `~/Notes`. Reading the owner's notes needs their permission, and then print only counts.
- Every object on a page is either carried over or listed as not carried over. Never drop something quietly.

## Keep in mind for later

- **Ink keeps X, Y, pressure and time** in full, because recognising handwriting needs them.
- **`Search` gives hits with a place on the page**, so words read from ink can be added beside typed ones.
- **Raise `Leaf.Newest` when `page.json` changes** in a way an older version cannot read. A newer page is shown but not changed.
- **Never save over a page that could not be read.**

## Working agreements

- Same rules as Pixel PDF (`../pixel-pdf/CLAUDE.md`): native only, C#, small, two themes (Dusk and Lo-fi), its code and comment guidelines.
- The code is meant to be open source under MIT. Do not change who can see the repo, and do not push to or merge into `main`, without the owner's approval.
- Commit atomically and only when asked. Name branches `<type>/<short-description>`.
- Record trade-offs in `docs/decisions.md`, newest first.
