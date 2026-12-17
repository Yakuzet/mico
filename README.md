$\color{gray}{\textsf{Made with AI}}$

# MICO — mini fantasy console

## How to open it

1. **Download** `MICO.zip` from the [latest release](../../releases/latest) and unzip it
   (or clone this repository).
2. Install **Node.js** (LTS, from nodejs.org) if you don't have it: it runs a tiny local web server
   and the tools. (Python 3 also works for playing, but then updates only work from a terminal.)
3. **Windows:** double-click `MICO.cmd`. It starts the server and opens the cartridge shelf in your
   browser. Click a cartridge to play it.

   **macOS / Linux:** open a terminal in the folder and run

   ```sh
   node tools/serve.js
   ```

   then open <http://127.0.0.1:8088/MICO.html>.
4. **To write code**, open <http://127.0.0.1:8088/index.html>: write on the left, press
   **Ctrl+Enter** to assemble and run, click the screen to give it the keys.

Keys: arrows / WASD, **Z** = A, **X** = B, **P** pause, **F** fullscreen. Gamepads work too.

> [!IMPORTANT]
> **Your cartridge needs a license from the publisher.** Without one the console stops at the boot
> logo and the game never starts. Licenses are not in this repository: each one is a signed line made
> for one person, so ask the publisher (the owner of this repository) for yours and paste it anywhere
> in your cartridge. The console checks the signature; a license cannot be made up, and one that
> leaks can be switched off. **One license covers all your cartridges:** there is no limit on how
> many cartridges you make and license with it.

---

## What is MICO?

**MICO** (MIni COmputer) is a fantasy console in the spirit of PICO-8, but much tighter and with its
own 8-bit CPU: games are written in assembly. It is deliberately **weaker than the NES** in everything
but colour: per-line palettes let it show all 64 colours at once. The challenge: make the best game you can
inside these limits.

| | MICO v4 |
|---|---|
| CPU | 8-bit, 6502-like, 12288 cycles per frame at 30 FPS (~0.37 MHz) |
| RAM | 1.5 KB |
| Cartridge | 8 KB, code and data together, no banking |
| Screen | 192×160, tile-based (up to 256 tiles of 8×8 per bank, hardware tile mirroring), hardware scrolling, 1.5 KB screen memory |
| Colours | 64-colour palette, 4 per line, any slot changeable on every line (raster), + 3 extra background palettes chosen per 8×8 cell |
| Sprites | 32, 8×8 or 16×16, 8 units per line like the NES, 2 palettes, flip, behind-background, sprite 0 hit flag |
| Sound | 3 channels: square / triangle / noise / saw, hardware decay |
| Input | d-pad + A + B |

## Start here

| File | What it is |
|---|---|
| [`TUTORIAL.md`](TUTORIAL.md) | Step-by-step: how to write code for MICO, from an empty file to a small game |
| [`HARDWARE.md`](HARDWARE.md) | Full specification: screen, tiles, sprites, sound, memory map, CPU, assembler |
| [`CLAUDE.md`](CLAUDE.md) | Instructions for Claude, so it can help you build your game (open this folder in Claude Code) |
| [`carts/hello.asm`](carts/hello.asm) | Smallest program: rainbow background and a sprite you move |
| [`carts/starter.asm`](carts/starter.asm) | A small complete game (run, jump, coins, score, sound) to build on |

## Tools

These need **Node.js**.

```sh
node tools/check.js carts/mygame.asm --frames 120 --png shot.png
```

Assembles the cartridge, reports errors, size, CPU use and crashes, and saves a screenshot.

```sh
node tools/build.js
```

Adds every `carts/*.asm` to the cartridge shelf and the editor's examples menu.

## Using Claude

Open this folder in Claude Code (or the Claude desktop app's Code tab) and describe the game you
want. `CLAUDE.md` tells Claude the rules, which docs to read and how to test.

## Updates

MICO gets new engine versions now and then. You see them in three places:

- the editor shows a bar at the top: **MICO vX available — What's new · Update**. With `MICO.cmd`
  (Node.js) one press installs it and reloads the page;
- Claude tells you at the start of a session and installs it for you (then re-checks your carts);
- `node tools/update.js --check` in a terminal.

To update by hand: `node tools/update.js --yes`. It replaces only the engine files (`mico.js`,
`asm.js`, `index.html`, docs, tools), checks every download against the SHA-256 in
`mico-version.json`, backs up what it replaces in `.mico-backup/`, and never touches your carts.
If you changed `carts/hello.asm` or `carts/starter.asm`, the new version is written next to yours
as `.asm.new`. `node tools/update.js --rollback` undoes the last update. If you cloned this
repository with git, the updater uses git (a fast-forward pull), so `git pull` keeps working too.
`CHANGELOG.md` lists what changed in every version.

Updates replace `CLAUDE.md`, the other docs and `tools/` as well (the old files stay in
`.mico-backup/`). Keep your own notes in a file of your own, such as `NOTES.md`.

### Updating from MICO v3 (one time)

Kits from before MICO 4 have no updater yet. Do this once, in the MICO folder:

```sh
curl -fsSLo tools/update.js https://raw.githubusercontent.com/Yakuzet/mico/main/tools/update.js
node tools/update.js --yes
```

(On Windows type `curl.exe` instead of `curl` in PowerShell; in cmd `curl` works.) Or ask Claude:
"download tools/update.js from https://raw.githubusercontent.com/Yakuzet/mico/main/tools/update.js
and run node tools/update.js --yes". If you cloned the kit with git, `git pull` also works (if git complains about changed files, use
the two lines above instead). Or download the new `MICO.zip` and copy your `carts/` folder into it.
After `git pull` or a new zip, tell Claude once: "MICO was updated, follow the Engine updates section
in CLAUDE.md" (it re-checks your carts). After that, updates come by themselves.

## Files

| File | Contents |
|---|---|
| `mico.js` | The machine: CPU, memory, video, sound (the definition of the hardware) |
| `asm.js` | The assembler |
| `index.html` | Editor, screen, sound, input |
| `MICO.html`, `MICO.cmd` | Player shortcut / Windows launcher |
| `examples.js` | Embedded copy of `carts/` (generated by `node tools/build.js`) |
| `tools/check.js` | Headless checker and screenshot tool |
| `tools/update.js` | Engine updater (`--check`, `--yes`, `--rollback`) |
| `tools/serve.js` | Local server started by `MICO.cmd` (also installs updates from the editor) |
| `mico-version.json`, `CHANGELOG.md` | Installed version with file hashes / what changed in each version |
