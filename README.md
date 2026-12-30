# Pixel Note

A native note app for Linux, in the style of [Pixel PDF](https://github.com/dreadwing5/pixel-pdf). Its first job is to bring over OneNote notebooks completely, with handwriting as real pen strokes, and to prove that nothing was lost.

**Status: design only. There is no code yet.**

- [docs/design.md](docs/design.md): how it will work, what was tested, the milestones, and the questions still open
- [docs/decisions.md](docs/decisions.md): what is proposed and why
- [CLAUDE.md](CLAUDE.md): rules for working on it

## In short

- C# on .NET 10 with Native AOT, GTK 4 and libadwaita, like Pixel PDF.
- It reads OneNote's own files on this PC. It never signs in to an account.
- A notebook is a plain folder. Every page also has a copy that opens in any browser.
- Each import ends with a report that counts every stroke, picture, table and file, before and after.

## Next step

Milestone 1: a command-line tool that reads one real section and prints only counts. If strokes or pen pressure do not balance, the plan changes before anything else is built. It waits for the answers to the questions at the end of the design.
