# Pixel Note

A planned native Linux note app that imports OneNote. `docs/design.md` is the design, `docs/decisions.md` the reasons. `prototype/` is a clickable sketch in HTML with made-up notes: open `index.html`, no build. There is no app code yet: do not start building before the owner approves it and answers the questions in section 12 of the design.

## The notes are precious and private

- Never put a note, an export, a page picture or a notebook's name in Git, in an issue, or on any outside service. `.gitignore` keeps `private/` and OneNote files out; check what you add all the same.
- Read originals only as copies, and never change them. Test with public sample files. Reading the owner's notes needs their permission, and then print only counts.
- Every object on a page is either carried over or listed as not carried over. Never drop something quietly.

## Working agreements

- Same rules as Pixel PDF (`../pixel-pdf/CLAUDE.md`): native only, C#, small, two themes (Dusk and Lo-fi), its code and comment guidelines.
- The code is meant to be open source under MIT. Do not change who can see the repo, and do not push to or merge into `main`, without the owner's approval.
- Commit atomically and only when asked. Name branches `<type>/<short-description>`.
- Record trade-offs in `docs/decisions.md`, newest first.
