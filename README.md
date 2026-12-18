$\color{gray}{\textsf{Made with AI}}$

# MICO — mini fantasy console

## How to open it

MICO is a Windows desktop app (C# / WPF). It comes as source code and builds itself the first time
you start it.

1. **Download** `MICO.zip` from the [latest release](../../releases/latest) and unzip it
   (or clone this repository).
2. Install the **.NET 9 SDK** (from dotnet.microsoft.com/download) if you don't have it: it builds
   the app. Install **Node.js** (LTS, from nodejs.org) too: it runs the tools and the updates.
3. Double-click `MICO.cmd`. It builds the MICO app when needed (a few seconds the first time) and
   starts it. Click a cartridge to play it.
4. **To write code**, pick the **Dev** tab: write on the left, press **Ctrl+Enter** to assemble and
   run, click the screen to give it the keys.

The tools (`node tools/check.js`) also run on macOS and Linux; the app itself needs Windows.

Keys: arrows / WASD, **Z** = A, **X** = B, **P** pause, **F** fullscreen. Gamepads work too.

> [!IMPORTANT]
> **You can make your game without a license:** in the **Dev** tab, Assemble & run starts any
> cartridge in DEV MODE. **To play it on the console** (Home / Library) it needs a license from the
> publisher; without one the console stops at the boot logo with NO LICENSE. **Each game gets its
> own license:** run `node tools/pack.js carts/<name>.asm --source` and send the publisher (the
> owner of this repository) the `<name>-source.mico` it makes (the game, its `cart.json` with title,
> developer, year and genre, its box art and its source). You get back `<name>.mico`: the licensed
> game with its box art, without the source, ready to give to players. Leave **51 free bytes** in the
> cartridge for the license (`pack.js` checks it). The license is signed for that exact cartridge: it cannot be made up, a changed game needs
> a new one, and copied into another cartridge it shows the PIRATE screen. The HELLO example runs as
> it is: it carries its own license.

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
node tools/pack.js carts/mygame.asm
```

Packs the game and its box art into `carts/mygame.mico`, the one file to send someone (see "Sharing a
game: the .mico file").

Every `carts/*.asm` is in the Library and the Dev tab's examples, with its box art, the next time
MICO starts: there is nothing to build.

## The console screen: Home, Library, Dev

The MICO app has three tabs next to the MICO logo:

- **Home**: the MICO (one piece: screen on top, console below) with **POWER** and **RESET** on
  the left, the front cartridge slot in the middle and **EJECT** on the right. On the right side are
  your **Favorites** and the last five games you played (**Recent**), as 3D cartridges: click one and
  that cartridge flies over and slides into the slot. Click the cartridge in the slot (or EJECT) to
  take it out. Under the shelf, **Performance** shows FPS, CPU load, sprites and colours live;
  **Details** adds the full RESOURCES meters of the Dev tab. Both panels can be minimized, resized
  (drag the line between them, or the shelf's left edge) or hidden (`»`). Under the cartridges, **Screen**
  has the quick settings: **TV** / **Screen only** (the picture without the console around it, with
  Power / Reset / Eject buttons), **Size** (double-click: as big as fits), **CRT** and **Fullscreen**. When the MICO is off its screen is dark; it is on when the app opens.
- **Library**: every cartridge as a 3D game box. Hover a box for **Add to favorites** and **Play**
  (the box opens and the cartridge flies to the console or the shelf); click it to turn the box,
  read the back, see the screenshots, pick a genre and open the paper manual. Sort by title, genre,
  developer or size, filter by genre. **Open game** plays a game once; **Add game**
  keeps it in the Library. The trash button removes a game; built-in ones come
  back with **Show removed**.
- **Dev**: the code editor, the screen, the RESOURCES meters and the developer buttons
  (assemble and run, pause, examples, download cartridge (`.mico`), screenshot). Drag the lines between the
  editor, the screen, the log and the meters to resize them (double-click: default size).

**Settings** (top right) keep the background colours, the screen scale, the CRT effect (scanlines
and glow, off by default), the volume and the keys (saved in `%APPDATA%\MICO`).
`MICO.cmd --play <name>` starts with that cartridge in the slot; `--library` / `--dev` open a tab.

## Cartridge box art and manual

A cartridge can come with a box, a label and a manual. Put them in a folder named like the cart,
next to it:

```
carts/mygame.asm
carts/mygame/cart.json
carts/mygame/manual.md
carts/mygame/art/front.png  back.png  spine.png  label.png  side.png  shot1.png ...
```

`cart.json` (every field is optional):

```json
{
  "format": 1,
  "title": "My Game",
  "developer": "Your Name",
  "year": 2026,
  "genre": "Platformer",
  "players": "1",
  "tagline": "One short line for the box.",
  "description": "A few sentences for the back of the box and the Library.",
  "shell": "#f4f2ea",
  "accent": "#ef7d57",
  "art": { "front": "art/front.png", "back": "art/back.png", "spine": "art/spine.png", "label": "art/label.png", "side": "art/side.png" },
  "screenshots": ["art/shot1.png", "art/shot2.png"],
  "manual": "manual.md"
}
```

- `front` / `back`: the box, 2:3 (for example 300×450). `spine`: the box edge, 48×450.
  `label`: the picture on the cartridge, 4:3 (for example 160×120).
  `side`: the picture on both narrow sides of the cartridge, 30:236 (for example 40×314 or 30×236),
  drawn with its top at the label end; text on it reads bottom to top. The same picture, turned to read
  left to right, is on the end that shows in the console slot. Without it the sides are plain plastic and
  the slot end shows the title.
- `screenshots`: 192×160 pictures of the game. The Dev tab's **Screenshot** button saves one.
- `shell` / `accent`: the plastic colour of the cartridge and the colour of its label strip.
- `manual.md`: the instruction booklet, shown as old paper pages. Pages are split by lines that hold
  only `---`. It understands `#`, `##`, `###` headings, paragraphs, `-` and `1.` lists, `> ` notes,
  `**bold**`, `*italic*`, `` `code` `` and pictures `![caption](art/shot1.png)`. Text and pictures only.
- Images are PNG, JPEG, GIF or WebP inside the cart's folder; keep each under ~300 KB.

MICO reads the art when it starts. A cartridge without art still gets a box: MICO draws a cover, spine and label in its own palette and
takes screenshots by running the game for a few seconds. `carts/hello/` is a complete example.

## Sharing a game: the .mico file

A game is shared as one `.mico` file: the cartridge and its box art together. Inside it is a zip:

```
game.rom     the cartridge: the game itself, the only part the console runs (its size is the game's size)
cart.json    the box details, as carts/<name>/cart.json
art/...      the pictures, and the manual cart.json names
```

- **Make one:** in the Library, open a game's box and click **Save .mico**, or run
  `node tools/pack.js carts/<name>.asm` (it prints the game's size and the box art's size apart).
  Only cart.json, the pictures and the manual go in, not other files of the cart's folder.
- **Open one:** Library > **Open game** (play once) or **+ Add game** (keep it). The box, cartridge
  label and sides come from the file.
- **The `games` folder:** every game added to the Library is one `.mico` file in `games/`, next to
  `MICO.cmd`. **+ Add game** copies the file there; a `.mico` you put there yourself shows up in the
  Library right away, and deleting one takes it out. Removing an added game in the Library moves its
  file to the Recycle Bin. (Games added with an earlier version were kept in the settings: MICO moves them to
  `games/` once.)
- The box viewer shows **Game** (the cartridge's bytes) and **Box art** apart: pictures never make a
  game bigger, and the game's size is always visible on its own.
- **Getting a license:** `node tools/pack.js carts/<name>.asm --source` makes `<name>-source.mico`
  with the game's source inside. Send that one to the publisher only, never to players. The
  publisher signs it and sends back `<name>.mico`, licensed, with the box art and without the source.
  The license takes 51 bytes of the cartridge: `--source` refuses a game without that much room and
  says how many bytes to cut.
- The license is in the cartridge (game.rom), so it travels inside the `.mico`. Changing the box art
  needs no new license; changing the game does.
- A `.mico` without box art (the Dev tab's **Download cartridge**, older files) is the bare cartridge
  and still opens; it gets a box drawn by MICO.

## Using Claude

Open this folder in Claude Code (or the Claude desktop app's Code tab) and describe the game you
want. `CLAUDE.md` tells Claude the rules, which docs to read and how to test.

## Updates

MICO gets new engine versions now and then. You see them in three places:

- the app shows a bar at the top: **MICO vX available — What's new · Update**. With Node.js
  installed one press installs it; **Restart** then rebuilds and starts the new version;
- Claude tells you at the start of a session and installs it for you (then re-checks your carts);
- `node tools/update.js --check` in a terminal.

Every update says how big it is: **X.0.0 is a major update** (big changes, read its notes and its
breaking changes), **X.Y.0 a normal update** (new features), **X.Y.Z a patch** (fixes). The bar, the
What's new window and the release list in Settings show the level next to the version.

After an update (however it was installed) MICO opens a **What's new** window with the notes of
every version since the one you had. **Settings > Updates** shows your version, a *Check for
updates* button and the notes of every release, so you never need to open GitHub to read them.
After an update by hand, start MICO again with `MICO.cmd`: it rebuilds the app.

To update by hand: `node tools/update.js --yes`. It replaces only the engine files (`mico.js`,
`asm.js`, the app's source in `native/` and its `assets/`, docs, tools), checks every download against the SHA-256 in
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
| `mico.js` | The machine: CPU, memory, video, sound (the definition of the hardware; the tools run it) |
| `asm.js` | The assembler |
| `MICO.cmd` | Builds the MICO app when needed and starts it |
| `native/` | The MICO app (C# / WPF): Home, Library and Dev tabs, screen, sound, input. `Mico.Core` is the machine and assembler, exactly like `mico.js` / `asm.js` |
| `assets/` | What the app shows and plays: the MICO picture (`rig.json`, rendered in Blender) and the console sounds (`sfx/`, credits in `sfx/CREDITS.md`) |
| `carts/hello/` | HELLO's box art, label, screenshots and manual (`cart.json`): an example of the format |
| `tools/check.js` | Headless checker and screenshot tool |
| `tools/update.js` | Engine updater (`--check`, `--yes`, `--rollback`) |
| `mico-version.json`, `CHANGELOG.md` | Installed version with file hashes / what changed in each version |
