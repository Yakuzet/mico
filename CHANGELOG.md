# MICO changelog

Newest first. `node tools/update.js --check` shows the entries newer than your version, and the
update bar in the editor shows them under "What's new".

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
