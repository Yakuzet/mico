# MICO hardware reference (v3, final)

Everything the console can do. The source of truth is `mico.js` (the machine) and `asm.js` (the assembler).

## Hardware summary

| Feature | MICO v3 |
|---|---|
| CPU | 8-bit, 6502-like. **12288 cycles** per frame, 30 FPS → **~369 kHz** |
| Address space | 16 KB (14 bits; `$4000` and up mirror back to the start) |
| RAM | **1.5 KB** (`$0000–$05FF`; including zero page and stack) |
| Cartridge | **8 KB** ROM (`$2000–$3FFF`), code and data together |
| Screen | **192×160**, tile-based background: 32×20 name table (256×160 pixels, 640 bytes) |
| Tiles | 64 tiles × 16 bytes (8×8, 2 bits/pixel), bank can live anywhere (`CHR`); separate bank for the HUD strip (`CHRHUD`); hardware X/Y flip |
| Palette | 64 colours. 4 background colours per line, changeable on every line via raster |
| Scrolling | Hardware SCX (0–255, wraps at 256 pixels) / SCY (wraps at 160), SPLIT (fixed strip at the top), left 8-pixel mask |
| Sprites | **8**, 8×8 or 16×16, 2 bits/pixel, 2 palettes (3 colours each), X/Y flip, no per-line limit |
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
| `$1000–$127F` | 640 B | **NT** (name table): 20 rows × 32 tiles |
| `$1280–$1FFF` | — | Empty |
| `$2000–$3FFF` | 8 KB | Cartridge ROM (**read-only**, writes have no effect). The program starts at `$2000` |

The only writable regions are RAM, the I/O and raster pages, and the name table. Writes to any other
address are silently ignored. Code can also run from RAM. Tile banks and sprite data can live at any
address, ROM or RAM.

### I/O registers (names predefined in the assembler)

| Name | Address | W/R | Description |
|---|---|---|---|
| `BTN` | `$0800` | R | Buttons: bit0 left, 1 right, 2 up, 3 down, 4 A, 5 B. Masks `B_LEFT B_RIGHT B_UP B_DOWN B_A B_B` |
| `FRAME` | `$0801` | R | Frame counter, incremented by 1 each frame |
| `RND` | `$0802` | R | Returns a new random byte on every read (16-bit xorshift) |
| `COLL` | `$0803` | R | Sprite collision: bit *i* = sprite *i* touched another sprite. Written by the hardware at the end of each frame |
| `PAL0`–`PAL3` | `$0804–$0807` | W | Background colour slots 0–3 (0–63 from the master palette) |
| `SCX` | `$0808` | W | Horizontal scroll 0–255. Wraps in the 256-pixel name table, leaving a 64-pixel invisible margin to the right of the screen |
| `SCY` | `$0809` | W | Vertical scroll (taken mod 160, wraps at 160 lines) |
| `SPLIT` | `$080A` | W | Lines **before** this line are not scrolled (HUD strip). 0 = everything scrolls |
| `CTRL` | `$080B` | W | bit0 `C_MASKL`: covers the left 8 pixels of the scrolling region with the slot 0 colour |
| `SPAL0` | `$080C–$080E` | W | Sprite palette 0: colours 1, 2, 3 |
| `SPAL1` | `$080F–$0811` | W | Sprite palette 1: colours 1, 2, 3 |
| `CHR` | `$0812` | W | Tile bank of the scrolling region: tile data at address `CHR * 64` (64-byte units; a bank is 64 × 16 bytes = 1 KB). Reset: `$18` |
| `CHRHUD` | `$0813` | W | Tile bank for the (non-scrolling) lines above SPLIT, same units. Can point to RAM. Reset: `$18` |
| `SPRnX/Y/A/L/H` | `$0820 + n*5` | W | Sprite n (0–7). Details below |
| `SNDnNOTE/VOL/WAVE/DEC` | `$0850 + n*4` | W | Sound channel n (0–2). Details below |

The remaining addresses (`$0814–$081F`, `$0848–$084F`, `$085C–$08FF`) are unused. Writing to `BTN`,
`FRAME` or `RND` does not affect reads.

### Frame flow

Each frame, in order:

1. The CPU runs: until it reaches `HLT` or 12288 cycles are used up.
2. `FRAME` increments by 1.
3. Sound decay is processed.
4. The picture is drawn and `COLL` is updated.

All video registers (PAL, SCX/SCY, SPLIT, CTRL, CHR/CHRHUD, sprites) are read **once, at the end
of the frame**. Changing SCX mid-frame has no effect. The only thing that can change from line to
line is the RASTER table. SPLIT exists to separate the scrolling region from a fixed HUD.

### Video: name table and tiles

- **Name table (NT):** 32 columns × 20 rows at `$1000`, 32 bytes per row. The entry for tile
  (*column*, *row*) is at `$1000 + row*32 + column`. The table covers 256×160 pixels, while the
  screen shows 192×160.
- **Entry byte:** bits 0–5 tile number (0–63), bit6 horizontal flip, bit7 vertical flip. Flipping
  is done in hardware and costs the CPU nothing.
- **Tile data:** 8×8, 2 bits/pixel, 16 bytes. There are 2 bytes per row and the leftmost pixel is
  in the top 2 bits (`%aabbccdd` → a, b, c, d). Tile *n* is at `CHR*64 + n*16`.
- **Bank:** a bank holds 64 tiles = 1 KB.
  - `CHR` works in 64-byte units: the bank must start at a multiple of 64 (`.align 64`).
  - `CHR` can point to a bank in ROM (`LDA #tiles/64` / `STA CHR`) or to a bank generated in RAM.
  - A 64-byte step equals 4 tiles. Banks can overlap, offset by 4 tiles at a time.
- **Reset value:** after reset `CHR = CHRHUD = $18`, i.e. `$0600`. That is the empty region that
  always reads 0. A cartridge that never sets `CHR` sees a flat background (slot 0 colour,
  changeable via raster) no matter what is in the name table.
- **Pixel value:** 0–3, selects the colour slot of that line (no transparency in the background).
- **Scrolling:** on lines with `y >= SPLIT` the name-table row is `(y + SCY) mod 160` and the column
  is `(x + SCX) & 255`. The table wraps in both directions.
- **HUD strip:** lines with `y < SPLIT` are not scrolled (they show the first rows of the name table
  directly) and take their tiles from the `CHRHUD` bank. This way the HUD font does not steal any of
  the game's 64 tiles.
- **`C_MASKL`:** when enabled, pixels x = 0–7 on scrolling lines get the slot 0 colour. Since the
  name table is 64 pixels wider than the screen, it is usually not needed for horizontal scrolling.

For scale: drawing a tile means writing 1 byte. Clearing the whole name table (640 bytes) costs
~5100 cycles, i.e. half a frame. Writing the 18 bytes of an 18-tile column takes a few hundred
cycles. A scrolling game that decodes a new column of metatiles each step spends about 2000 cycles on it.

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

Each sprite takes 5 bytes (`$0820 + n*5`):

| Byte | Name | Meaning |
|---|---|---|
| +0 | `SPRnX` | X (0–255). **192 and up is hidden**, but the sprite wraps from 256 to 0: at X=252 its right 4 columns appear on the left of the screen |
| +1 | `SPRnY` | Y (0–255). **160 and up is hidden**, same wrap rule |
| +2 | `SPRnA` | Attributes (below) |
| +3 | `SPRnL` | Data address, low byte |
| +4 | `SPRnH` | Data address, high byte |

`A` bits: bit7 `S_ON` (enabled), bit6 `S_FLIPX`, bit5 `S_FLIPY`, bit4 `S_16` (16×16),
bit0 `S_PAL1` (SPAL1 palette; SPAL0 when clear). The other bits are unused.

- **Data:** 2 bits/pixel, same byte layout as tiles. An 8×8 sprite takes 2 bytes per row (16 bytes
  total), a 16×16 sprite 4 bytes per row (64 bytes total).
- **Colour:** 0 = transparent. 1–3 are colours 1–3 of the selected sprite palette.
- **Priority:** drawn from 7 down to 0, sprite 0 is on top. Sprites are always in front of the
  background. There is no per-line sprite limit.
- **COLL:** if the *opaque* pixels of two sprites overlap, both their bits become 1. Transparent
  areas do not count as collisions. The value is written at the end of the frame and the program
  reads it on the next frame.

### Sound

The registers for channel *n* start at `$0850 + n*4` (n = 0, 1, 2):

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
| `BTN FRAME RND COLL` | `$0800 $0801 $0802 $0803` |
| `PAL0 PAL1 PAL2 PAL3` | `$0804–$0807` |
| `SCX SCY SPLIT CTRL` | `$0808 $0809 $080A $080B` |
| `SPAL0 SPAL1` | `$080C $080F` (3 bytes each; use like `SPAL0+1`) |
| `CHR CHRHUD` | `$0812 $0813` |
| `RASTER NT ROM` | `$0900 $1000 $2000` |
| `SPR0X SPR0Y SPR0A SPR0L SPR0H` … `SPR7X … SPR7H` | `$0820 + n*5 + 0…4` |
| `SND0NOTE SND0VOL SND0WAVE SND0DEC` … `SND2…` | `$0850 + n*4 + 0…3` |
| `B_LEFT B_RIGHT B_UP B_DOWN B_A B_B` | `1 2 4 8 16 32` |
| `S_ON S_FLIPX S_FLIPY S_16 S_PAL1` | `$80 $40 $20 $10 $01` |
| `C_MASKL` | `$01` |
| `W_SQUARE W_TRI W_NOISE W_SAW` | `0 1 2 3` |

Examples: `carts/hello.asm` (a rainbow background via raster and an 8×8 sprite moved with the
arrow keys) and `carts/starter.asm` (a small complete game: tiles, raster, sprites, jump, coins, sound).

---

## Comparison: Atari 2600 / NES / C64 / Game Boy / MICO

| | Atari 2600 (1977) | NES (1983) | Commodore 64 (1982) | Game Boy (1989) | **MICO v3** |
|---|---|---|---|---|---|
| CPU speed | 6507, 1.19 MHz | 2A03, 1.79 MHz | 6510, ~1 MHz | LR35902, 4.19 MHz (~1 MHz instructions) | **~0.37 MHz** (12288 cycles/frame, 30 FPS) |
| RAM | 128 B | 2 KB (+2 KB VRAM) | 64 KB | 8 KB (+8 KB VRAM) | **1.5 KB** (+640 B name table, 160 B raster) |
| Cartridge | 2–4 KB (more with banking) | 24–40 KB typical, up to 1 MB with mappers | 8–16 KB (mostly disk/tape) | 32 KB – 8 MB | **8 KB, no banking** |
| Resolution | 160×192 | **256×240** | 320×200 | 160×144 | **192×160** |
| Colours on screen | ~4 per line out of 128 | **25** out of 54 | **16** (fixed) | **4** shades of grey | 4 per line out of 64, **all 64** via raster |
| Sprites | 2 players + 3 single lines | **64** (8 per line) | 8 (24×21) | 40 (10 per line) | **8** (8×8 / 16×16, no per-line limit) |

**MICO is deliberately weaker than the NES:**

- **CPU:** ~1/5 of the NES. The NES gets ~29780 cycles per frame while MICO gets 12288, and at
  30 FPS.
- **RAM:** the NES has 2 KB of work RAM, MICO has 1.5 KB.
- **Cartridge:** 8 KB without bank switching versus the NES's typical 40 KB (and far more with
  mappers).
- **Sprites:** 64 on the NES, 8 on MICO.
- **Resolution:** MICO shows 192×160 while the NES shows 256×240. MICO's picture holds about half
  as many pixels as the NES's. Its tile bank has 64 tiles versus the NES's 256.

**MICO's strengths:**

- **Colour via raster:** the NES shows at most 25 colours on screen and changing the palette
  mid-frame needs timing tricks. On MICO the RASTER table is hardware: one colour slot changes on
  every line at zero CPU cost, and all 64 colours can be on screen at once.
- **Flexible tile banks:** `CHR` and `CHRHUD` can point anywhere in the 16 KB address space in
  64-byte steps.
  Tiles generated in RAM at runtime (for example a HUD font) can be used without extra hardware.

---

