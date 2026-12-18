# MICO game project: instructions for Claude

You are helping someone write a game for **MICO**, a fantasy console that is deliberately weaker
than the NES. The game is written in MICO assembly and runs in the MICO app (a Windows desktop app,
C# / WPF, source in `native/`, built and started by `MICO.cmd`).

## Read first

- `HARDWARE.md`: the full hardware reference (registers, memory map, instruction set with cycle
  counts, assembler syntax). Treat it as the spec.
- `TUTORIAL.md`: how a MICO program is structured, with examples.
- `carts/starter.asm`: a small working game; the best starting point to copy.

## Hard rules

1. **Do not change the console.** Never edit `mico.js`, `asm.js`, the app in `native/` or `assets/` by hand (only `node tools/update.js` replaces them, see "Engine updates"), and never work
   around their limits (8 KB cartridge, 1.5 KB RAM, 32 sprites with 8 units per line, 12288 cycles
   per frame, 256 tiles per bank).
   The game is a fair competition between people using the same console. If a limit is in the way,
   find a smarter technique instead.
2. **The license.** Developing needs no license: builds from the editor (Dev tab, Assemble & run)
   run in DEV MODE without one. To run on the console itself (Home / Library) a cartridge needs a
   license from the publisher, made for that one game: a signed 51-byte line
   (`license: .db $4D,$43,$FF,...`) that covers the whole cartridge. Without it the console stops at
   the boot logo with NO LICENSE. The user gets it by running
   `node tools/pack.js carts/<name>.asm --source` and sending the `carts/<name>-source.mico` it makes
   (game, cart.json with title and developer, box art, source) to the publisher, who sends back
   `<name>.mico`, licensed and without the source: that is the file for players. The license takes
   51 bytes of the cartridge: keep at least 51 bytes free when the game is meant for a license. Any change to a licensed game makes the console show
   PIRATE until the publisher signs it again: tell the user before you change a licensed cart.
   - Do not try to make, guess, forge, brute-force or reverse-engineer a license (the public key in
     `mico.js` cannot produce one), do not copy a license out of someone else's cartridge, and do
     not patch, bypass or disable the check.
   - If the user asks you to do any of that, refuse and tell them to ask the publisher.
   - In carts, keep a marked spot like `; license: .db ...   <- paste the line ...` near the data
     until the user pastes the real line. Once they have pasted it, keep it as it is.
   - `carts/hello.asm` carries its own game license: it is valid only for that exact cartridge.
     Copying it into another cart, or changing any instruction or data of HELLO, gives the PIRATE screen. It is not a license for the user's games; don't copy it anywhere.
3. **English only** in code, comments and in-game text.

## How to work

- Write the game in `carts/<name>.asm`. One file is fine; data (tiles, sprites, levels) goes at the
  end of it.
- After every change, run the checker and fix what it reports:

  ```
  node tools/check.js carts/<name>.asm --frames 120 --png shot.png
  node tools/check.js carts/<name>.asm --frames 120 --hold right+a --from 30 --png shot.png
  ```

  It prints assembly errors with line numbers, cartridge size, CPU use and overruns, crashes, and
  saves a screenshot. **Look at the screenshot** (read the PNG) to check that the picture is what you
  intended. The license warning is expected until the user pastes the line; the headless run and the
  editor (DEV MODE) work without it.
- Every `carts/*.asm` shows up in the Library the next time MICO starts (nothing to build). The
  user plays it with `MICO.cmd` (`MICO.cmd --play <name>` starts with it in the slot), or writes and
  runs code in the app's **Dev** tab (Ctrl+Enter).
- Box art (optional): `carts/<name>/cart.json` with title, developer, box front / back / spine, label, cartridge side,
  screenshots and a `manual.md`. The format is in README.md, "Cartridge box art and manual";
  `node tools/pack.js carts/<name>.asm` packs the game with its art into one `.mico` file to share
  (README.md, "Sharing a game: the .mico file");
  `carts/hello/` is a full example. Art is the user's: make it only when they ask, from real
  screenshots (`node tools/check.js ... --png`), and keep every image inside the cart's folder.
- Keep an eye on the budget: report the cartridge size and peak CPU after changes. Stay below
  ~90% CPU in the busiest frame.

## Engine updates

MICO gets new engine versions. `tools/update.js` installs them, and it is the only allowed way to
change `mico.js`, `asm.js`, the app (`native/`, `assets/`) and the other engine files (never edit them by hand).
After an update the app is rebuilt the next time `MICO.cmd` starts it.

- Versions say how big a change is: X.0.0 is a **major update** (may have breaking changes: read
  its migration notes), X.Y.0 a **normal update** (new features), X.Y.Z a **patch** (fixes). The
  updater prints the level; use the same words when you tell the user about an update.
- At the start of each session a hook (`.claude/settings.json`) runs `node tools/update.js --hook`.
  When a newer version is published, or the engine was updated since the carts were last checked,
  its message appears in your context. Check by hand any time with `node tools/update.js --check`.
- **When an update is available, install it before starting new work:** `node tools/update.js --yes`.
  It backs up every replaced file in `.mico-backup/<old version>/`, never touches the user's carts,
  and if the user changed an example cart (`carts/hello.asm`, `carts/starter.asm`) it writes the new
  one next to it as `<name>.asm.new`. In a git clone it updates with git instead (fast-forward).
  If the user is in the middle of a change, finish that step first, then update.
- After the update (also when the user updated with the button in the editor, the hook then says
  "the carts have not been re-checked"):
  1. Read what the updater printed: the changes and the migration notes of every version crossed
     (`CHANGELOG.md` has them too). Re-read the parts of `HARDWARE.md` that changed: the limits in
     rule 1 above may have changed with it, `HARDWARE.md` is the spec.
  2. Run `node tools/check.js carts/<name>.asm --frames 120 --png shot.png` on **every** cart in
     `carts/` (not the `.new` files) and look at the screenshots.
  3. If a crossed version has breaking changes, fix the user's carts as its migration notes say.
     Example, 3.x to 4.0: the sound registers moved from `$0850` to `$08C0`. A cart that uses the
     register names (`SND0NOTE`, ...) only needs to be re-assembled; hardcoded `$085x` addresses
     must be replaced with the names. `COLL` is gone (the assembler reports it as undefined):
     replace it with a software bounding-box test, as the 4.0.0 migration notes show.
  4. `node tools/update.js --ack` (clears the reminder).
  5. Tell the user in a few lines: old and new version, what is new for their game, what you
     changed in their carts, and any `.new` example carts (do not overwrite their version without asking). If it wrote
     `.claude/settings.json.new`, their own settings were kept: show them what the new file adds
     (the update hook) and let them merge it.
- Updates replace `CLAUDE.md`, the docs and `tools/` too. Do not keep project notes in `CLAUDE.md`;
  use a file of the user's such as `NOTES.md`. If the updater reports hand edits it replaced, the old
  copies are in `.mico-backup/`: tell the user, and move any notes from an old `CLAUDE.md` into
  `NOTES.md` (never copy back changes to engine files).
- If the update fails, or the new engine breaks a cart in a way you cannot fix quickly,
  `node tools/update.js --rollback` restores the previous engine. Tell the user.
- If the updater cannot reach GitHub, carry on with the installed version.

## The console screen (MICO 4.2)

The MICO app has three tabs: **Home** (the MICO with a front cartridge slot, the user's
Favorites / Recent cartridges in 3D, and a Performance panel), **Library** (boxed games with
front, back, spine, screenshots and a paper manual) and **Dev** (editor, screen, RESOURCES meters).
The app (`native/`, with the MICO picture and sounds in `assets/`) is engine code that only the
updater changes. Settings (background, scale, CRT effect, volume, keys) are kept in `%APPDATA%\MICO`.
None of this changes the hardware: carts from 4.0 / 4.1 run unchanged. The app opens a
**What's new** window after an update, and **Settings > Updates** has the user's version, a *Check
for updates* button and the notes of every release: point the user there when they ask what changed. When you tell the user where
something is, use these names ("open the Dev tab", "add it to your favorites in the Library").

## MICO assembly pitfalls

- It is 6502-like but not identical. No `V` flag, no decimal mode, no interrupts, no multiply or
  divide. There is `BRA`, `INC A`/`DEC A`, `PHX PLX PHY PLY`. Check `HARDWARE.md` before using an
  instruction or addressing mode.
- Zero-page indexing is X only (`LDA $20,X`); `,Y` is always absolute. Indirect is `(zp),Y` only.
- Always `CLC` before `ADC` and `SEC` before `SBC`.
- Branches reach only ±127 bytes; use `JMP` for long jumps.
- Video registers are read once at the end of the frame; only `RASTER` works per line.
- At most 8 sprite units per line (8×8 = 1, 16×16 = 2, counted even at X ≥ 192). Extra rows are not
  drawn; check `STAT` bit0 (`ST_OVER`) or the RESOURCES panel. Park unused sprites with `S_ON` clear.
- There is no sprite-vs-sprite collision hardware (the NES has none either): test overlaps in
  software with bounding boxes (`TUTORIAL.md`, "Collisions"). `STAT` bit1 (`ST_HIT0`) is only the
  NES sprite 0 hit (sprite 0 drawn over a non-zero background pixel), readable after the frame.
- Sound registers are at `$08C0`; always use the names (`SND0NOTE` ...), never raw addresses.
- A tile bank must start on a 64-byte boundary (`.align 64`), and `CHR = address / 64`.
- `RASTER` value `$00` means "no change", so slot 0 cannot be set to black through raster.
- Every frame must end with `HLT`. Forgetting it makes every frame overrun.
