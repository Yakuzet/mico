# MICO hardware reference (v4)

Everything the console can do. The source of truth is `mico.js` (the machine) and `asm.js` (the assembler).

**Changes from v3:** 32 sprites (was 8) with the NES's limit of 8 units per line, a `STAT` overflow
flag and `S_BEHIND`; a 32×24 name table (SCY wraps at 192) plus an attribute table (`NTATTR`) with
tile pages (256 tiles per bank) and 3 extra background palettes (`BPAL1–3`); the sound registers
moved to `$08C0`. Re-assemble v3 cartridges: with all-zero attributes they look the same, as long
as no line holds more than 8 units of sprites, no sprite sets attribute bit 1 (now `S_BEHIND`) and
`SCY` stays 0 (it now wraps at 192, so rows 20–23 come into view where v3 wrapped back to row 0).

## Hardware summary

| Feature | MICO v4 |
|---|---|
| CPU | 8-bit, 6502-like. **12288 cycles** per frame, 30 FPS → **~369 kHz** |
| Address space | 16 KB (14 bits; `$4000` and up mirror back to the start) |
| RAM | **1.5 KB** (`$0000–$05FF`; including zero page and stack) |
| Screen memory | **1.5 KB** (`$1000–$15FF`): 32×24 name table (768 B) + 32×24 attribute table (768 B) |
| Cartridge | **8 KB** ROM (`$2000–$3FFF`), code and data together |
| Screen | **192×160**, tile-based background: the name table covers 256×192 pixels |
| Tiles | 8×8, 2 bits/pixel, 16 bytes. Up to **256 tiles per bank** (4 pages of 64; the page is chosen per cell). The bank can live anywhere (`CHR`); separate bank for the HUD strip (`CHRHUD`); hardware X/Y flip per cell |
| Palette | 64 colours. Background: the **line palette** (4 colours, any slot changeable on every line via raster) + **3 extra background palettes** (3 colours each, colour 0 shared), chosen per 8×8 cell |
| Scrolling | Hardware SCX (0–255, wraps at 256 pixels) / SCY (wraps at 192), SPLIT (fixed strip at the top), left 8-pixel mask |
| Sprites | **32**, 8×8 or 16×16, 2 bits/pixel, 2 palettes (3 colours each), X/Y flip, behind-background priority. **8 units per line** (8×8 = 1 unit, 16×16 = 2 units), as on the NES (8 sprites × 8 pixels) |
| Sound | **3 channels**: square / triangle / noise / saw, hardware decay |
| Input | 4 directions + A + B |
| Multiply, divide, font, interrupts, BCD | **none** |

### Memory map

| Address | Size | Contents |
|---|---|---|
| `$0000–$00FF` | 256 B | Zero page: fast variables, `(zp),Y` pointers |
| `$0100–$01FF` | 256 B | Stack (SP is `$FF` at boot) |
| `$0200–$05FF` | 1 KB | Free RAM |
| `$0600–$07FF` | — | Empty: writes are ignored, reads return 0 |
| `$0800–$08FF` | 256 B | I/O registers |
| `$0900–$099F` | 160 B | **RASTER** table: per-line palette changes (`$09A0–$09FF` is writable but unused) |
| `$0A00–$0FFF` | — | Empty |
| `$1000–$12FF` | 768 B | **NT** (name table): 24 rows × 32 tiles |
| `$1300–$15FF` | 768 B | **NTATTR** (attribute table): one byte per name-table cell, same layout |
| `$1600–$1FFF` | — | Empty |
| `$2000–$3FFF` | 8 KB | Cartridge ROM (**read-only**, writes have no effect). The program starts at `$2000` |

The only writable regions are RAM, the I/O and raster pages, and the screen memory (name table and
attributes). Writes to any other address are silently ignored. Code can also run from RAM. Tile
banks and sprite data can live at any address, ROM or RAM.

### I/O registers (names predefined in the assembler)

| Name | Address | W/R | Description |
|---|---|---|---|
| `BTN` | `$0800` | R | Buttons: bit0 left, 1 right, 2 up, 3 down, 4 A, 5 B. Masks `B_LEFT B_RIGHT B_UP B_DOWN B_A B_B` |
| `FRAME` | `$0801` | R | Frame counter, incremented by 1 each frame |
| `RND` | `$0802` | R | Returns a new random byte on every read (16-bit xorshift) |
| `PAL0`–`PAL3` | `$0804–$0807` | W | Line palette: background colour slots 0–3 (0–63 from the master palette) |
| `SCX` | `$0808` | W | Horizontal scroll 0–255. Wraps in the 256-pixel name table, leaving a 64-pixel invisible margin to the right of the screen |
| `SCY` | `$0809` | W | Vertical scroll (taken mod 192, wraps at 192 lines = 24 rows; 32 invisible lines below the screen) |
| `SPLIT` | `$080A` | W | Lines **before** this line are not scrolled (HUD strip). 0 = everything scrolls |
| `CTRL` | `$080B` | W | bit0 `C_MASKL`: covers the left 8 pixels of the scrolling region with the slot 0 colour |
| `SPAL0` | `$080C–$080E` | W | Sprite palette 0: colours 1, 2, 3 |
| `SPAL1` | `$080F–$0811` | W | Sprite palette 1: colours 1, 2, 3 |
| `CHR` | `$0812` | W | Tile bank of the scrolling region: tile 0 at address `CHR * 64` (64-byte units). Reset: `$18` |
| `CHRHUD` | `$0813` | W | Tile bank for the (non-scrolling) lines above SPLIT, same units. Can point to RAM. Reset: `$18` |
| `BPAL1` | `$0814–$0816` | W | Extra background palette 1: colours 1, 2, 3 (colour 0 = the line's slot 0) |
| `BPAL2` | `$0817–$0819` | W | Extra background palette 2: colours 1, 2, 3 |
| `BPAL3` | `$081A–$081C` | W | Extra background palette 3: colours 1, 2, 3 |
| `STAT` | `$081D` | R | Video status, written at the end of each frame. bit0 `ST_OVER`: sprite overflow, some line had more sprite rows than its 8 units and dropped some. bit1 `ST_HIT0`: sprite 0 hit, an opaque pixel of sprite slot 0 was drawn over a non-zero background pixel |
| `SPRnX/Y/A/L/H` | `$0820 + n*5` | W | Sprite n (0–31), `$0820–$08BF`. Details below |
| `SNDnNOTE/VOL/WAVE/DEC` | `$08C0 + n*4` | W | Sound channel n (0–2), `$08C0–$08CB`. Details below |

The remaining addresses (`$0803`, `$081E–$081F`, `$08CC–$08FF`) are unused: plain bytes that read
back what was written. Writing to `BTN`, `FRAME` or `RND` does not affect reads; writing to `STAT`
lasts only until the end of the frame.

### Frame flow

Each frame, in order:

1. The CPU runs: until it reaches `HLT` or 12288 cycles are used up.
2. `FRAME` increments by 1.
3. Sound decay is processed.
4. The picture is drawn, then `STAT` is updated.

All video registers (PAL, BPAL, SCX/SCY, SPLIT, CTRL, CHR/CHRHUD, sprites) and the screen memory
are read **once, at the end of the frame**. Changing SCX mid-frame has no effect. The only thing
that can change from line to line is the RASTER table. SPLIT exists to separate the scrolling
region from a fixed HUD.

### Video: name table, attributes and tiles

- **Name table (NT):** 32 columns × 24 rows at `$1000`, 32 bytes per row. The entry for tile
  (*column*, *row*) is at `$1000 + row*32 + column`. The table covers 256×192 pixels while the
  screen shows 192×160: 8 invisible columns on the right and 4 invisible rows at the bottom, for
  drawing ahead of the scroll in both directions.
- **Entry byte:** bits 0–5 tile index (0–63 within the page), bit6 horizontal flip, bit7 vertical
  flip. Flipping is done in hardware and costs the CPU nothing.
- **Attribute table (NTATTR):** one byte per cell at `$1300 + row*32 + column`, i.e. the entry's
  address + `$300`.

  ```
  %rrrrppgg   gg = tile page (0-3)   pp = background palette (0-3)   rrrr = reserved
  ```

  - **Tile page:** the cell shows tile number `page*64 + (entry & 63)`, so one bank holds up to
    256 tiles (as many as a NES pattern table).
  - **Palette:** 0 = the line palette (`PAL0–3` + raster, as before); 1–3 = `BPAL1`–`BPAL3`.
  - **Reserved bits** are stored and read back as written but the video ignores them. Keep them 0.
  - **All-zero attributes = the v3 picture.** A cartridge that never writes the attribute table
    looks exactly as it did on v3 (with `SCY` = 0; vertical scrolling now wraps at 192, not 160).
- **Tile data:** 8×8, 2 bits/pixel, 16 bytes. There are 2 bytes per row and the leftmost pixel is
  in the top 2 bits (`%aabbccdd` → a, b, c, d). Tile *n* (0–255) is at `CHR*64 + n*16`; addresses
  wrap at 14 bits.
- **Bank:** a page holds 64 tiles = 1 KB, a full bank (4 pages) 4 KB.
  - `CHR` works in 64-byte units: the bank must start at a multiple of 64 (`.align 64`).
  - `CHR` can point to a bank in ROM (`LDA #tiles/64` / `STA CHR`) or to a bank generated in RAM.
  - A 64-byte step equals 4 tiles. Banks can overlap, offset by 4 tiles at a time.
  - A cartridge only has 8 KB for code *and* data, so in practice most games use page 0 and a
    part of page 1. Pages that are not used cost nothing.
- **Reset value:** after reset `CHR = CHRHUD = $18`, i.e. `$0600`. That is the empty region that
  always reads 0. A cartridge that never sets `CHR` sees a flat background (slot 0 colour,
  changeable via raster) no matter what is in the name table.
- **Pixel value:** 0–3. 0 is always the line's slot 0 colour; 1–3 come from the cell's palette.
  There is no transparency in the background.
- **Scrolling:** on lines with `y >= SPLIT` the name-table line is `(y + SCY mod 192) mod 192`
  and the column is `(x + SCX) & 255`. The table wraps in both directions.
- **HUD strip:** lines with `y < SPLIT` are not scrolled (they show the first rows of the name table
  directly) and take their tiles from the `CHRHUD` bank. The attribute bytes of those cells apply
  in the same way: the page selects tiles inside the `CHRHUD` bank and the palette works as below.
  This way the HUD font does not steal any of the game's tiles.
- **`C_MASKL`:** when enabled, pixels x = 0–7 on scrolling lines get the line's slot 0 colour,
  whatever the cell's palette, and count as background colour 0 for `S_BEHIND` sprites (like the
  NES's left-column background clipping). Since the name table is 64 pixels wider than the screen,
  it is usually not needed for horizontal scrolling.

For scale: drawing a tile means writing 1 byte (2 with an attribute). Clearing the 20 visible rows
of the name table (640 bytes) costs ~5100 cycles, i.e. half a frame. Writing the 18 bytes of an
18-tile column takes a few hundred cycles.

### Video: background palettes

Each background pixel has a value 0–3 and each cell a palette 0–3 (attribute bits 2–3):

| Cell palette | Value 0 | Values 1–3 |
|---|---|---|
| 0 | line slot 0 | line slots 1–3: `PAL1–PAL3`, changed per line by RASTER |
| 1 | line slot 0 | `BPAL1`, `BPAL1+1`, `BPAL1+2` |
| 2 | line slot 0 | `BPAL2` … |
| 3 | line slot 0 | `BPAL3` … |

- Colour 0 is shared by every palette (like the NES's universal background colour) and follows the
  raster changes of slot 0.
- RASTER changes slots of the **line palette** only. `BPAL1–3` stay the same for the whole frame.
- So a line can show up to 1 + 3 + 9 = 13 background colours, and every 8×8 cell picks which group
  of 3 it uses.

### Video: RASTER (per-line palette)

Byte `$0900 + y` (y = 0–159) is applied just before line *y* is drawn:

```
%ssrrrrrr   ss = slot (0–3),  rrrrrr = colour from the master palette (0–63)
$00         = no change on this line
```

- A change **persists** on the following lines (until a new entry).
- Every frame restarts from the `PAL0–3` registers. The raster table does not modify the PAL
  registers and the table is not cleared at the end of the frame: write it once and it works
  forever, at **zero CPU cost**.
- Only one slot can change per line. 160 lines allow 160 changes, so all 64 colours can be on
  screen at once.
- Since `$00` means "no change", slot 0 cannot be given colour 0 (black) via raster.
- The `C_MASKL` mask uses that line's slot 0 colour (which may have been changed by raster).

### Video: sprites

32 sprites. Each takes 5 bytes (`$0820 + n*5`, n = 0–31):

| Byte | Name | Meaning |
|---|---|---|
| +0 | `SPRnX` | X (0–255). **192 and up is hidden**, but the sprite wraps from 256 to 0: at X=252 its right 4 columns appear on the left of the screen |
| +1 | `SPRnY` | Y (0–255). **160 and up is hidden**, same wrap rule |
| +2 | `SPRnA` | Attributes (below) |
| +3 | `SPRnL` | Data address, low byte |
| +4 | `SPRnH` | Data address, high byte |

`A` bits: bit7 `S_ON` (enabled), bit6 `S_FLIPX`, bit5 `S_FLIPY`, bit4 `S_16` (16×16),
bit1 `S_BEHIND` (behind the background), bit0 `S_PAL1` (SPAL1 palette; SPAL0 when clear). Bits 2–3
are unused.

- **Data:** 2 bits/pixel, same byte layout as tiles. An 8×8 sprite takes 2 bytes per row (16 bytes
  total), a 16×16 sprite 4 bytes per row (64 bytes total).
- **Colour:** 0 = transparent. 1–3 are colours 1–3 of the selected sprite palette.
- **Line limit (as on the NES):** each line has **8 units** of sprite: an 8×8 sprite row uses 1
  unit, a 16×16 sprite row 2 units (the NES draws 8 sprites × 8 pixels = 64 pixels per line; 8
  units are the same 64 pixels).
  - Sprites are taken in slot order, 0 first. A sprite row that no longer fits on that line is
    **not drawn** (a later 8×8 can still use one leftover unit). The other rows of the same sprite,
    on lines where it fits, are drawn normally, so an overloaded line shows up as missing strips.
  - The limit counts every enabled sprite whose rows cross the line, **even at X ≥ 192** (hidden
    on the right), exactly like the NES. Turn sprites off (`S_ON` clear) or move them below the
    screen (Y ≥ 160) to free their units.
  - When any line drops a sprite row, `STAT` bit0 (`ST_OVER`) is 1 after that frame. The common
    fix is the NES one: rotate which slots get the low numbers every frame, so the dropped sprite
    flickers instead of vanishing.
- **Priority:** slot 0 is on top, then 1, … 31. For each pixel the **highest-priority opaque
  sprite** decides: if it has `S_BEHIND` and the background pixel there is not colour 0, the
  background is shown; otherwise the sprite. A lower-priority sprite never shows through a
  higher-priority one, even when that one is hidden behind the background (the same rule as the
  NES; it can be used to mask sprites, e.g. an item rising out of a block).
- **Sprite 0 hit (`STAT` bit1, `ST_HIT0`):** the NES rule. The bit is 1 after a frame in which an
  *opaque* pixel of sprite slot 0 was drawn over a background pixel that is not colour 0. It counts
  even when sprite 0 has `S_BEHIND` (hidden behind that background pixel); it does not count over
  colour 0, in the left strip masked by `C_MASKL` (masked pixels are colour 0), or for any other
  slot. There is **no sprite-vs-sprite collision** hardware (the NES has none either): compare the
  positions in software (see `TUTORIAL.md`, "Collisions"). MICO draws the whole frame at once, so the bit can only
  be read **after** the frame, on the next one; there is no mid-frame timing. On the NES sprite 0
  hit is mostly used to time a mid-frame split; MICO has `SPLIT` and `RASTER` for that and gives
  only the flag.

### Sound

The registers for channel *n* start at `$08C0 + n*4` (n = 0, 1, 2):

| Register | Meaning |
|---|---|
| `SNDnNOTE` | 0 = silent. 1–63: from C2 (65.41 Hz) to D7 in semitone steps. 13 = C3, 25 = C4, 37 = C5 |
| `SNDnVOL` | Volume 0–15 (low 4 bits) |
| `SNDnWAVE` | 0 square `W_SQUARE`, 1 triangle `W_TRI`, 2 noise `W_NOISE`, 3 saw `W_SAW` |
| `SNDnDEC` | 0 = no decay. If non-zero, `VOL` drops by 1 every `DEC` frames and stops at 0 |

Thanks to hardware decay, a few one-off writes are enough for a sound effect; no CPU is spent every
frame.

### Palette (64 colours)

- 0 black, 1 dark grey, 2 light grey, 3 white.
- Colours 4 and up follow the formula `4 + hue*5 + brightness`. Brightness ranges from 0 (dark) to
  4 (light).

The hues:

| Hue | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Name | red | orange | amber | yellow | lime | green | teal | cyan | sky | blue | violet | pink |
| First colour | 4 | 9 | 14 | 19 | 24 | 29 | 34 | 39 | 44 | 49 | 54 | 59 |

### Timing

The CPU has **12288 cycles** each frame. `HLT` means "I'm done with this frame": the remaining
cycles are thrown away and the program continues right after the `HLT` on the next frame.

If the program does not reach `HLT` within 12288 cycles, a **frame overrun** occurs
(`machine.overrun`). The screen shows the current name table and registers, and the CPU continues
where it left off on the next frame. The overflowing cycles of the last instruction are deducted
from that frame. The result is **slowdown**, as on old consoles. The CPU bar in the editor shows how
many cycles each frame used.

---

## CPU

Registers: `A`, `X`, `Y` (8 bits), `SP` (8 bits, stack `$0100–$01FF`), `PC` (14 bits).
Flags: `Z` (zero), `N` (negative, bit7), `C` (carry). **No overflow (V), decimal (D) or
interrupts.**

### Addressing modes and cycles

Opcodes have the form `group << 3 | mode`.

| Mode | Syntax | Length | Cycles |
|---|---|---|---|
| 0 A / implied | `ASL`, `ASL A`, `INC A`, `NOP` | 1 | 2 |
| 1 immediate | `LDA #10` | 2 | 2 |
| 2 zero page | `LDA $20` | 2 | 3 |
| 3 zero page,X | `LDA $20,X` (wraps within the zero page) | 2 | 4 |
| 4 absolute | `LDA $0300` | 3 | 4 |
| 5 absolute,X | `LDA table,X` | 3 | 5 |
| 6 absolute,Y | `LDA table,Y` | 3 | 5 |
| 7 indirect,Y | `LDA (ptr),Y` | 2 | 6 |

- Read-modify-write instructions on memory (`INC DEC ASL LSR ROL ROR`) take **+2 cycles**. For
  example `INC $20` = 5, `ROR table,X` = 7, `LSR (p),Y` = 8.
- `,Y` indexing is always absolute mode (there is no zero page,Y). Zero-page indexing is X only.
- All store instructions, including `STX`/`STY`, accept every mode from 2 to 7.

### Instruction set

| Group (opcode) | Instruction | Modes | Flags | Note |
|---|---|---|---|---|
| 0 (`$00–$07`) | `NOP HLT RTS CLC SEC PHA PLA BRK` | implied | PLA: Z N; CLC/SEC: C | NOP/HLT/CLC/SEC 2, PHA 3, PLA 4, RTS 6 |
| 1 (`$08–$0F`) | `TAX TXA TAY TYA INX DEX INY DEY` | implied | Z N | 2 |
| 2 (`$10–$16`) | `BRA BEQ BNE BCS BCC BMI BPL` | relative (−128…+127) | — | 2, 3 if taken |
| 3–5 (`$18 $20 $28`) | `LDA LDX LDY` | 1–7 | Z N | |
| 6–8 (`$30 $38 $40`) | `STA STX STY` | 2–7 | — | |
| 9 (`$48`) | `ADC` | 1–7 | Z N C | A + M + C |
| 10 (`$50`) | `SBC` | 1–7 | Z N C | A − M − (1−C); `SEC` first |
| 11–13 (`$58 $60 $68`) | `AND ORA EOR` | 1–7 | Z N | |
| 14–16 (`$70 $78 $80`) | `CMP CPX CPY` | 1–7 | Z N C | C = (register ≥ M) |
| 17–22 (`$88 … $B0`) | `INC DEC ASL LSR ROL ROR` | 0, 2–7 | Z N (+C on shifts) | `INC A`/`DEC A` exist |
| 23 (`$BA $BC`) | `JMP (zp)`, `JMP absolute` | 2 / 4 | — | 5 / 3 |
| 24 (`$C4`) | `JSR absolute` | 4 | — | 6 |
| 25 (`$C8–$CD`) | `PHX PLX PHY PLY TSX TXS` | implied | PLX/PLY/TSX: Z N | PH* 3, PL* 4, TSX/TXS 2 |
| 26 (`$D1–$D7`) | `BIT` | 1–7 | Z = (A & M) = 0, N = M bit7 | |

- `HLT` ends the frame (2 cycles).
- `BRK` halts the machine with an error message.
- Any opcode not listed (such as `$17`, `$18`, `$30`, `$31`, `$D8–$FF`) halts the machine with an
  "Invalid opcode @ $address" error.
- `JMP (zp)` reads its pointer from the zero page.

---

## Assembler

```asm
; comment
speed   = 3             ; constant
player  = $00           ; zero-page variable (below 256 → automatic zp mode)

start:  LDA #speed      ; global label
.loop:  DEC player      ; labels starting with '.' are local (bound to the last global label)
        BNE .loop
        LDA #<data      ; < low byte,  > high byte
        LDX #>data
        LDA #S_ON|S_16  ; built-in symbols can be used in expressions
        STA SPR0A
        HLT
data:   .db 1, 2, $FF, %1010, 'A', "text"
        .dw start
        .ds 16          ; 16 zero bytes (.ds n, padding)
        .align 8
        .org $3000      ; skip forward (fills the gap with zeros)
```

- **Numbers:** `123`, `$FF` (hexadecimal), `%1010` (binary), `'c'` (character).
- **Expressions:** `+ - * / & | ^ << >> ~ ( )`, unary `-`, `<` (low byte), `>` (high byte).
- **Directives:** `.db`/`.byte`, `.dw`/`.word`, `.ds`/`.fill n[, value]`, `.org`, `.align`,
  `.equ name value`.
- **Mode selection:** addresses whose value is known on the first pass and below 256 are assembled
  in zero-page mode automatically. Forward references use absolute mode.
- **Errors:**
  - If the cartridge exceeds 8192 bytes, assembly fails with "Cartridge full! 8192 byte limit
    exceeded".
  - Branches out of range (> ±127), undefined or duplicate symbols, non-existent addressing modes
    (like `STA #1`) and redefining a built-in name are also errors.
- **Built-in names:** case-insensitive (`sta spr0x` is valid).

### Built-in symbols

| Symbol | Value |
|---|---|
| `BTN FRAME RND` | `$0800 $0801 $0802` |
| `PAL0 PAL1 PAL2 PAL3` | `$0804–$0807` |
| `SCX SCY SPLIT CTRL` | `$0808 $0809 $080A $080B` |
| `SPAL0 SPAL1` | `$080C $080F` (3 bytes each; use like `SPAL0+1`) |
| `CHR CHRHUD` | `$0812 $0813` |
| `BPAL1 BPAL2 BPAL3` | `$0814 $0817 $081A` (3 bytes each) |
| `STAT` | `$081D` |
| `RASTER NT NTATTR ROM` | `$0900 $1000 $1300 $2000` |
| `SPR0X SPR0Y SPR0A SPR0L SPR0H` … `SPR31X … SPR31H` | `$0820 + n*5 + 0…4` |
| `SND0NOTE SND0VOL SND0WAVE SND0DEC` … `SND2…` | `$08C0 + n*4 + 0…3` |
| `B_LEFT B_RIGHT B_UP B_DOWN B_A B_B` | `1 2 4 8 16 32` |
| `S_ON S_FLIPX S_FLIPY S_16 S_BEHIND S_PAL1` | `$80 $40 $20 $10 $02 $01` |
| `C_MASKL` | `$01` |
| `ST_OVER ST_HIT0` | `$01 $02` (`STAT` bit0, bit1) |
| `W_SQUARE W_TRI W_NOISE W_SAW` | `0 1 2 3` |

Examples: `carts/hello.asm` (a rainbow background via raster and an 8×8 sprite moved with the
arrow keys) and `carts/starter.asm` (a small complete game: tiles, raster, sprites, jump, coins, sound).

---

## Comparison: Atari 2600 / NES / C64 / Game Boy / MICO

| | Atari 2600 (1977) | NES (1983) | Commodore 64 (1982) | Game Boy (1989) | **MICO v4** |
|---|---|---|---|---|---|
| CPU speed | 6507, 1.19 MHz | 2A03, 1.79 MHz | 6510, ~1 MHz | LR35902, 4.19 MHz (~1 MHz instructions) | **~0.37 MHz** (12288 cycles/frame, 30 FPS) |
| RAM | 128 B | 2 KB (+2 KB VRAM) | 64 KB | 8 KB (+8 KB VRAM) | **1.5 KB** (+1.5 KB screen memory, 160 B raster) |
| Cartridge | 2–4 KB (more with banking) | 24–40 KB typical, up to 1 MB with mappers | 8–16 KB (mostly disk/tape) | 32 KB – 8 MB | **8 KB, no banking** |
| Resolution | 160×192 | **256×240** | 320×200 | 160×144 | **192×160** |
| Background tiles | — (playfield bits) | 256 per pattern table | 256 characters | 256–384 | 256 per bank (4 pages of 64) |
| Colours on screen | ~4 per line out of 128 | **25** out of 54 (13 background) | **16** (fixed) | **4** shades of grey | Background: 4 per line + 9 from 3 extra palettes, out of 64; **all 64** via raster |
| Sprites | 2 players + 3 single lines | **64**, 8×8 or 8×16 (8 per line) | 8 (24×21) | 40 (10 per line) | **32**, 8×8 or 16×16 (8 units = 64 px per line) |

### MICO v4 against the NES, feature by feature

The design rule: **MICO is never stronger than the NES, except in colour.** One deliberate exception
is a design choice: background tile mirroring.

| Feature | NES | MICO v4 | Verdict |
|---|---|---|---|
| CPU | ~29780 cycles per frame at 60 FPS (1.79 MHz) | 12288 cycles per frame at 30 FPS (~0.37 MHz) | weaker (~1/5) |
| Work RAM | 2 KB | 1.5 KB | weaker |
| Video memory | 2 KB VRAM (two 32×30 name tables with attributes) + 256 B OAM + palette RAM | 1.5 KB screen memory (one 32×24 name table + attributes); sprite registers in the I/O page | weaker |
| Cartridge | 24–40 KB typical, up to 1 MB with mappers, plus 8 KB CHR for graphics | 8 KB for code **and** graphics, no banking | weaker |
| Resolution | 256×240 | 192×160 (about half the pixels) | weaker |
| Scroll area | 512×240 or 256×480 (two screens) | 256×192 | weaker |
| Background tiles | 256 per pattern table (4 KB) | 256 per bank (4 KB), which has to fit in 8 KB of ROM or 1.5 KB of RAM | equal at most, fewer in practice |
| Background palettes | 4 × 3 colours + universal colour, chosen per 16×16 area | line palette (raster) + 3 × 3 colours, shared colour 0, chosen per 8×8 cell | colour (allowed by the rule) |
| Background tile flip | none | H / V / both per cell | **exception**, a deliberate design choice |
| Sprites | 64 | 32 | weaker |
| Sprites per line | 8 sprites × 8 px = 64 px | 8 units = 64 px (16×16 counts 2) | equal |
| Sprite pixel budget | 64 × 8×16 = 8192 px (8×16 mode) | 32 × 16×16 = 8192 px | equal |
| Sprite size | 8×8 or 8×16, one setting for all sprites | 8×8 or 16×16 per sprite (16×16 counts as 2 units per line) | same pixel budget (rows above) |
| Sprite graphics | 256 tiles in a pattern table (512 in 8×16 mode), more with CHR banking or CHR-RAM | each sprite points to any address (ROM or RAM), so sprite graphics share the 8 KB cartridge / 1.5 KB RAM with everything else | equal at most (like CHR-RAM), fewer in practice |
| Sprite palettes | 4 × 3 colours | 2 × 3 colours | weaker |
| Sprite priority | per-sprite "behind background" bit, OAM order | `S_BEHIND`, slot order, same rule | equal |
| Collision | sprite 0 hit (sprite 0 against the background, also used to time splits) | sprite 0 hit flag `ST_HIT0` (same rule), readable only after the frame (no mid-frame timing); no sprite-vs-sprite hardware on either | equal (weaker: no timing) |
| Mid-frame effects | any register at any line with timed code / mapper IRQs (several splits) | one SPLIT line; only RASTER (colour) changes per line | weaker (colour allowed) |
| Sound | 5 channels (2 pulse, triangle, noise, DPCM samples) | 3 channels | weaker |

**MICO is deliberately weaker than the NES:**

- **CPU:** ~1/5 of the NES. The NES gets ~29780 cycles per frame while MICO gets 12288, and at
  30 FPS.
- **RAM:** the NES has 2 KB of work RAM and 2 KB of video RAM; MICO has 1.5 KB + 1.5 KB.
- **Cartridge:** 8 KB without bank switching for code and graphics together, versus the NES's
  typical 40 KB (and far more with mappers).
- **Sprites:** 64 on the NES, 32 on MICO. The per-line limit is the same 64 pixels; a 16×16 sprite
  counts as two 8-pixel sprites.
- **Resolution and scroll area:** MICO shows 192×160 while the NES shows 256×240, about half as
  many pixels. The NES scrolls over two screens, MICO over a 256×192 table.
- **Sound:** 3 channels against 5.

**MICO's strengths (colour, and the chosen exception):**

- **Colour via raster:** the NES shows at most 25 colours on screen and changing the palette
  mid-frame needs timing tricks. On MICO the RASTER table is hardware: one colour slot changes on
  every line at zero CPU cost, and all 64 colours can be on screen at once.
- **Background palettes per 8×8 cell:** the NES chooses a background palette per 16×16 area (8×8
  only with the MMC5 mapper); MICO per cell. This is colour, so the rule allows it.
- **Background tile mirroring (the exception):** the NES cannot flip background tiles; MICO flips
  any cell horizontally and/or vertically for free. It is kept on purpose as MICO's own
  feature: a symmetric object needs half or a quarter of the tiles.
- **Flexible tile banks:** `CHR` and `CHRHUD` can point anywhere in the 16 KB address space in
  64-byte steps, including RAM. NES carts get the same with CHR-RAM or mapper bank switching.

---
