# MICO changelog

Newest first. `node tools/update.js --check` shows the entries newer than your version, and the
update bar in the editor shows them under "What's new".

## 5.0.4 - 2026-12-18

- **The `games` folder:** every game added to the Library is now one `.mico` file in `games/`,
  next to `MICO.cmd`. **+ Add game** copies the file there; a `.mico` put there by hand shows up in
  the Library at once, and deleting the file takes the game out. Removing an added game in the
  Library moves its file to the Recycle Bin. Games added with an earlier version are moved to
  `games/` once, by themselves.
- **Save .mico** and `tools/pack.js` pack only what `cart.json` names (the box art, screenshots, the
  manual and its pictures), not other files of the cart's folder such as notes or sprite sheets.

### Migration

Nothing to change in carts. Added games are in `games/` now (one `.mico` each); `games/` is in
`.gitignore`.

## 5.0.3 - 2026-12-18

- **Licensing with one file:** `node tools/pack.js carts/<name>.asm --source` makes
  `<name>-source.mico`, the game with its box art and its source. Send it to the publisher, who
  signs it and sends back `<name>.mico`: licensed, with the box art, without the source, ready for
  players. No more sending the `.asm` and `cart.json` separately and packing again.
- The license takes 51 bytes of the cartridge. `pack.js --source` checks that the game leaves that
  much room and says how many bytes to cut if not.
- `pack.js` reported assembly errors wrongly; fixed.

### Migration

Nothing to change in carts. When the user wants a license, run `node tools/pack.js
carts/<name>.asm --source` and tell them to send `carts/<name>-source.mico` to the publisher (never
to players: it holds the source). Keep at least 51 bytes of the cartridge free for the license.

## 5.0.1 - 2026-12-18

- **Console sounds play at once:** the buttons, the cartridge sliding in and the tube switching on
  are heard the moment they happen, not a second or two late.
- **Cartridge sides:** a cart can have a picture for its narrow sides (`"side"` under `art` in
  `cart.json`, 30:236, for example 40x314). It shows on both sides of the cartridge and, turned to
  read left to right, on the end you see in the console slot. HELLO has one; README.md,
  "Cartridge box art and manual", has the details. Carts without it look as before.
- **One file per game:** a `.mico` now carries the cartridge together with its box art, cartridge
  label, sides and manual. **Save .mico** in the box viewer (or `node tools/pack.js
  carts/<name>.asm`) makes one; **Open game** / **+ Add game** in the Library read it with its box.
  The game's size is the cartridge alone: the box viewer shows **Game** and **Box art** apart.
  Bare `.mico` cartridges from earlier versions still open. README.md, "Sharing a game: the .mico file".
- Library: the buttons are now **Open game** (play once) and **+ Add game** (keep it in the Library).
- `MICO.cmd --play game.mico` plays a file; `--add game.mico` adds it to the Library.

### Migration

Nothing to change in carts. To give a cart side art, add `"side": "art/side.png"` to its `art` in
`cart.json` (only when the user asks for art). The cart's license does not cover its art, so this
needs no new license. To send a game to someone, `node tools/pack.js carts/<name>.asm` makes the
one `.mico` file with its box art.

## 5.0.0 - 2026-12-18

- **MICO is now a Windows desktop app.** The browser page is gone: double-click `MICO.cmd` and MICO
  opens in its own window. The app comes as source (C# / WPF, in `native/`); `MICO.cmd` builds it
  the first time (a few seconds) and after every update, so you need the **.NET 9 SDK**
  (dotnet.microsoft.com/download) next to Node.js. Home, Library and Dev work as before.
- The console itself is unchanged: every cartridge assembles and runs exactly as in 4.2.3, and the
  app's core is checked against `mico.js` instruction by instruction.
- **Console sounds:** POWER, RESET and EJECT, the TV switching on and off, a cartridge sliding in
  and out, the game box and the manual's pages have real recorded sounds (CC0, credits in
  `assets/sfx/CREDITS.md`). They follow the volume; **Settings > Console sounds** turns them off.
- **Volume** slider on Home under Size: 0 shows *Muted*; click the label (or double-click the
  slider) to mute and unmute.
- **CRT:** a new picture tube simulation with a phosphor mask that comes out closer the bigger the
  picture (in fullscreen you can see the red, green and blue dots), and on a 120 Hz or faster
  monitor a rolling scan like a real tube.
- **Update levels:** every update says how big it is: X.0.0 is a **major update**, X.Y.0 a **normal
  update**, X.Y.Z a **patch**. The update bar, the What's new window, Settings > Updates and
  `tools/update.js` show it next to the version.
- `MICO.cmd --play <name>` starts with a cartridge in the slot; `--library` / `--dev` open a tab.
- Settings, favorites and added `.mico` files are kept in `%APPDATA%\MICO`. Those of the browser
  version are not carried over: set them again once.

### Breaking

- The browser version is removed: `index.html`, `ui.js`, `tools/serve.js` and the other page files
  are gone, and MICO needs the .NET 9 SDK to build the app. **Coming from 4.2.3, download the new
  kit** (`MICO.zip` from the latest release) instead of updating in place: the 4.2.3 updater can't
  install the app. Copy your `carts/` folder into the new kit.

### Migration

Nothing changes in the hardware or the assembler: carts need no changes. Open MICO with `MICO.cmd`
(not a browser). If `MICO.cmd` says that `dotnet` is missing, tell the user to install the .NET 9
SDK. If the user still has a 4.2.3 kit, tell them to download the 5.0.0 kit and copy their
`carts/` folder (with each cart's folder of box art) into it; an update in place stops with an
error. The engine files now include `native/` and `assets/`: never edit them by hand.

## 4.2.3 - 2026-12-18

- **Dev mode:** make games without a license. Assemble & run in the Dev tab starts any cartridge,
  licensed or not, and the boot logo shows DEV MODE. The console itself (Home / Library, carts
  loaded from a file) still asks for a license, so only finished, licensed games play there.
- **One license per game:** every license is now made for one exact game: it is signed together
  with the cartridge, so it cannot be copied into another game or kept after the game changes. To
  play your game on the console, send the finished `carts/<name>.asm` and its
  `carts/<name>/cart.json` (title, developer, year, genre) to the publisher; you get the file back
  with the license line in it. A changed game shows PIRATE on the console until it is signed again.
- `tools/check.js` explains the license in plain words: licensed, PIRATE, or none (runs in DEV MODE).
- **Release notes in MICO:** after an update a **What's new** window shows the notes of every
  version since the one you had. **Settings > Updates** shows your version, a *Check for updates*
  button and the notes of every release. The update bar's "What's new" shows them formatted.
- Home: a **Screen** section under the cartridges with quick settings: **TV** / **Screen only**
  (the picture without the MICO around it), picture **Size**, **CRT** and **Fullscreen**; a bigger
  picture in auto scale. The MICO is switched on when the page opens, and its
  screen stays dark while it is off. Shelf cartridges turn to follow the mouse. The Cartridges and
  Performance panels can be resized, minimized or hidden; Performance > **Details** shows the full
  RESOURCES meters.
- Library: real 3D boxes that open on the spine (the cartridge rises out and flies to the console
  or the shelf); genres (pick one in the box viewer), sorting by title, genre, developer or size,
  a genre filter; **Open .mico file** (play once) and **Add .mico file** (keep it in the Library);
  remove games (built-in ones come back with **Show removed**).
- Manual: pages turn in 3D without mirrored text, and a page whose text is too long gets a slightly
  smaller type instead of running into the page number.
- The TV is drawn without its old shadow and fills its space on Home.
- Dev: the editor, screen, log and RESOURCES panes are resizable.

### Breaking

- The per-person licenses of MICO 4.0 - 4.2 are no longer accepted: a cartridge that carries one
  stops at NO LICENSE on the console. It still runs in the Dev tab (DEV MODE).

### Migration

Nothing changes in the hardware: every cart assembles and runs as before. If a cart carries an old
per-person license line (`license: .db $4D,$43,$NN,...` with `$NN` not `$FF`), tools/check.js now
says "none". Tell the user: the game runs in the Dev tab, and to play it on the console they send
the finished cart and its `carts/<name>/cart.json` to the publisher for a game license. Keep the
old line until the new one arrives (same size, 51 bytes), then replace it. Never change a cart
after it got its game license without telling the user: it would show PIRATE until signed again.

## 4.2.2 - 2026-12-18

- Cart-bound licenses: licensee id `$FF` is reserved for a license signed for one exact
  cartridge (its ROM hash is part of the signature). HELLO now ships with one, so it runs in the
  kit without a personal license.
- PIRATE screen: a cart-bound license copied into another cartridge (or a changed HELLO), and a
  revoked license, now make the picture tear and flicker with a red PIRATE and a noise buzz; the
  cartridge never starts.
- NO LICENSE: a cartridge without a license now shows NO LICENSE under the frozen logo.
- `tools/check.js` reports cart-bound and pirate licenses.
- New console screen with three tabs. **Home**: the all-in-one MICO (screen and console in one
  piece) with POWER / RESET, a front cartridge slot and EJECT; your Favorites and Recent games as 3D
  cartridges that fly into the slot when clicked; a Performance panel (FPS, CPU, sprites, colours).
  **Library**: boxed games with front, back, spine, screenshots and a paper-style manual.
  **Dev**: the editor, screen and RESOURCES meters as before.
- Cartridge box art: `carts/<name>/cart.json` (title, developer, box front / back / spine, label,
  screenshots, `manual.md`), packed by `tools/build.js`. HELLO ships with a full set. Carts without
  art get a generated box and screenshots.
- Settings: background colours, screen scale, CRT effect (off by default), volume and keys, kept in
  the browser.

## 4.0.1 - 2026-12-17

- Licenses are now per person and signed. Each license is a 51-byte block made by the publisher for
  one licensee: a tag, the licensee number and a digital signature (Schnorr over Ed25519). The
  console only holds the publisher's public key, so it can check a license but no one can make one.
- One license covers every cartridge of its licensee: there is no limit on the number of cartridges.
- A leaked license can be revoked: the next engine version refuses it.
- `tools/check.js` shows the licensee number of a cartridge.

### Breaking

- The old 6-byte license line is no longer accepted: cartridges that only have it stop at the boot
  logo.

### Migration

Ask the publisher for your own license and replace the old `license:` line in every cartridge
with the new one (51 bytes instead of 6, so the cartridge grows by 45 bytes). Then run
tools/check.js on each cart: it must say "license: yes (licensee #N)".

## 4.0.0 - 2026-12-17

- 32 sprites. Each line still shows at most 8 sprite units (an 8x8 sprite is 1, a 16x16 is 2),
  like the NES; `STAT` reports when a line dropped some (`ST_OVER`).
- Name table 32x24 tiles + attribute table `NTATTR` ($1300), 1.5 KB of screen memory together.
  The attribute byte of each cell picks the tile page (256 tiles per bank) and the palette (the
  line palette or `BPAL1`-`BPAL3`). Tile mirroring was already there.
- Sprites can go behind the background (`S_BEHIND`).
- Sprite 0 hit, as on the NES: `STAT` bit1 (`ST_HIT0`) is set after a frame in which an opaque
  pixel of sprite 0 was drawn over a non-zero background pixel.
- The hardware panel in the editor shows how many sprites, colours and mirrored tiles are in use.
- Engine updates: `node tools/update.js`, the update bar at the top of the editor and a Claude Code
  hook that reports new versions.
- `MICO.cmd` starts `tools/serve.js` (Node.js) instead of Python; without Node.js it still uses Python.

### Breaking

- The sprite table grew from 8 to 32 entries, so the sound registers moved from `$0850` to `$08C0`.
- `COLL` ($0803, hardware sprite-vs-sprite collision) is removed: the NES has no such thing. It is
  replaced by `STAT` bit1 `ST_HIT0` (NES sprite 0 hit). `$0803` is now an unused byte, and a cart
  that still uses `COLL` gets an "Undefined symbol" error from the assembler.
- `SCY` now wraps at 192 lines (24 rows): rows 20-23 of the name table become visible when
  scrolling vertically.
- Sprite attribute bit1 is now `S_BEHIND` (behind the background): carts that set it by accident
  will see those sprites hidden by non-zero background pixels.

### Migration

Carts that use the register names (`SND0NOTE`, `SND0VOL`, `SND0WAVE`, `SND0DEC`, `SPR0X`, ...)
only need to be re-assembled: run tools/check.js on them. Search each cart for hardcoded sound
addresses `$0850`-`$085B` and replace them with the names (channel c: NOTE = $08C0 + 4*c, VOL +1,
WAVE +2, DEC +3). Code that clears or loops over the sprite table by address (`$0820` + 5 * 8
bytes) still works for sprites 0-7; sprites 8-31 start off. Then check the screenshot and listen
to the sound in the editor.

Replace `COLL` with a software bounding-box test between the objects (see TUTORIAL.md,
"Collisions"). For two 8x8 sprites at (PX, PY) and (CX, CY):

```asm
        LDA PX
        SEC
        SBC CX          ; A = PX - CX
        CLC
        ADC #7          ; overlap on X when PX - CX is -7..7, i.e. 0..14 now
        CMP #15
        BCS .miss
        LDA PY
        SEC
        SBC CY
        CLC
        ADC #7
        CMP #15
        BCS .miss
        ; ... the sprites touch
.miss:
```

Make sure sprite attribute bit1 is clear unless you want `S_BEHIND`, and keep name-table rows
20-23 empty (or meaningful) if the cart scrolls vertically.

## 3.0.0

- First published kit.
