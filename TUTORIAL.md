# MICO tutorial: writing your first game

This tutorial takes you from an empty file to a small game. Keep `HARDWARE.md` open next to it:
that file lists every register, instruction and limit. The finished result of this tutorial is
`carts/starter.asm`.

## 0. What you are working with

MICO is a fantasy console that is **weaker than the NES** on purpose:

- 8-bit CPU with 12288 cycles per frame at 30 FPS (about 1/5 of a NES)
- 1.5 KB RAM, **8 KB cartridge** (code and data together, no banking)
- 192×160 screen, up to 256 tiles of 8×8 pixels per bank, 4 colours per line (+ 3 extra
  background palettes chosen per tile)
- 32 sprites (8×8 or 16×16), at most 8 units per line (8×8 = 1, 16×16 = 2), 3 sound channels
- no multiply, no divide, no font, no interrupts

Its one trick: the **RASTER** table changes one palette slot on any line for free, so all 64
colours can be on screen at once. Most good-looking MICO games are built around that.

Games are written in MICO assembly. If you know 6502 assembly (NES, C64), it is almost the same.
If you don't, this tutorial covers what you need.

## 1. Running the console

1. Install Python 3 (it is only used as a tiny local web server).
2. Double-click `MICO.cmd`. It starts the server and opens the cartridge shelf. Click a cartridge
   to play it.
3. To write code, open `http://127.0.0.1:8088/index.html` instead and pick the **Dev** tab. Write code on the left and press
   **Ctrl+Enter** to assemble and run. Click the screen so it gets the keys.

Keys: arrows or WASD, **Z** = A, **X** = B, **P** = pause, **F** = fullscreen. Gamepads work too.

The **RESOURCES** panel shows how much of the cartridge, CPU, RAM and sprites you are using, live.

### The license line

**You don't need a license to make a game.** In the Dev tab, Assemble & run starts your cartridge
in DEV MODE (the boot logo says so) with or without a license. **To play it on the console**
(Home / Library), it needs a license from the publisher. Without one the boot logo stops in the
middle of the screen with NO LICENSE and the game never starts.

- A license is made for **one game**: send the publisher your finished `carts/<name>.asm`
  **together with `carts/<name>/cart.json`** (at least `title` and `developer`, ideally `year`
  and `genre`). The publisher records your game from that file and sends the `.asm` back with the
  license line in it: `license: .db $4D,$43,$FF,...` (51 bytes of your 8 KB).
- The signature covers your whole cartridge, so the license works only for that exact game. **Don't
  change the game afterwards:** a changed game shows the PIRATE screen on the console until the
  publisher signs it again. (In the Dev tab it still runs, in DEV MODE.)
- A license cannot be guessed, edited or moved: pasted into another cartridge it shows PIRATE.
- HELLO comes with its own game license, so it runs on the console as it is. If you change HELLO's
  code or data, or paste its line into your own cartridge, the console shows the PIRATE screen.

## 2. The shape of every program

```asm
start:                  ; the CPU starts here ($2000) after power-on
        ; ... set colours, tiles, sprites once ...
loop:   HLT             ; "I'm done with this frame": wait for the next one
        ; ... read buttons, move things, write sprite registers ...
        JMP loop
```

`HLT` is the heartbeat. Everything between two `HLT`s happens in one frame and must fit in 12288
cycles. If it doesn't, the game slows down (the CPU meter turns red).

## 3. Variables

There are no variables, only memory. Give addresses names:

```asm
PX      = $00           ; player X  (addresses $00-$FF are "zero page": faster and shorter)
PY      = $01
SCORE   = $02
```

RAM is `$0000-$05FF`. `$0100-$01FF` is the stack, so use `$00-$FF` and `$0200-$05FF`.
All RAM starts at 0.

## 4. Colours and the RASTER trick

The background has 4 colour slots, `PAL0`-`PAL3`. Each takes a colour number 0-63:

- 0 black, 1 dark grey, 2 light grey, 3 white
- otherwise `4 + hue*5 + brightness` (hue 0-11, brightness 0-4).
  Hues: red 4, orange 9, amber 14, yellow 19, lime 24, green 29, teal 34, cyan 39, sky 44, blue 49,
  violet 54, pink 59 (add 0-4 for brightness).

```asm
        LDA #49         ; dark blue
        STA PAL0
```

Now the trick. Byte `RASTER + y` changes one slot from line `y` downwards. The value is
`slot * 64 + colour`:

```asm
        LDA #44+1       ; slot 0 = sky blue from line 40 on
        STA RASTER+40
        LDA #$C0|22     ; slot 3 ($C0 = 3*64) = yellow from line 0 on
        STA RASTER+0
```

Write the table once at start: it keeps working every frame and costs no CPU. `$00` means "no
change", one change per line.

## 5. Drawing the background: tiles and the name table

The background is a grid of 8×8 tiles.

**Tile data.** 2 bits per pixel (value 0-3 = colour slot), 2 bytes per row, 16 bytes per tile. The
leftmost pixel is in the top bits: `%00011011` = pixels 0,1,2,3.

```asm
        .align 64                       ; a tile bank must start on a 64-byte boundary
tiles:  .ds 16                          ; tile 0: all slot 0
        .db $AA,$AA, $AA,$AA, $AA,$AA, $AA,$AA, $AA,$AA, $AA,$AA, $AA,$AA, $AA,$AA   ; tile 1: all slot 2
```

Tell the hardware where the bank is:

```asm
        LDA #tiles/64
        STA CHR
```

**Name table.** `NT` (`$1000`) holds 32×24 bytes, one per tile on screen: row `r`, column `c` is at
`NT + r*32 + c`. Only 24 columns and 20 rows are visible; the rest are for scrolling. Writing a tile is 1 byte:

```asm
        LDX #31
.g:     LDA #1          ; tile 1
        STA NT+19*32,X  ; bottom row
        DEX
        BPL .g
```

Add 64 to a tile number to flip it horizontally, 128 to flip it vertically. That costs no CPU.

**Attributes.** Every cell also has an attribute byte at `NTATTR + r*32 + c` (`$1300`). Leave it 0
and nothing changes. Bits 0-1 pick a tile page (page 1 = tiles 64-127 of the bank, and so on) and
bits 2-3 a background palette: 0 is the normal line palette, 1-3 use the colours in `BPAL1`,
`BPAL2`, `BPAL3` (3 bytes each, colour 0 is shared). Use them for a few differently coloured
objects on the same lines, such as a red block in a green field:

```asm
        LDA #2*4        ; palette 2, page 0
        STA NTATTR+12*32+5
        LDA #5
        STA BPAL2       ; colours 1-3 of palette 2: dark red, light red, white
        LDA #7
        STA BPAL2+1
        LDA #3
        STA BPAL2+2
```

**Scrolling.** Write `SCX` (0-255) and `SCY`. The name table wraps around, so a side-scroller draws
the next column just off screen and keeps increasing `SCX`. `SPLIT` keeps the top lines fixed for
a HUD.

## 6. Sprites

32 sprites, each 5 registers: `SPRnX`, `SPRnY`, `SPRnA` (attributes), `SPRnL`/`SPRnH` (address of the
pixel data, low/high byte).

```asm
        LDA #<cat       ; < = low byte, > = high byte of an address
        STA SPR0L
        LDA #>cat
        STA SPR0H
        LDA #S_ON       ; turn it on (S_16 = 16x16, S_FLIPX, S_FLIPY, S_PAL1 = second palette, S_BEHIND)
        STA SPR0A
        ...
cat:    .db $15,$54, $55,$55, $75,$5D, $55,$55, $5A,$A5, $55,$55, $15,$54, $20,$08
```

Sprite pixel 0 is transparent. 1-3 use the colours in `SPAL0` (3 bytes) or `SPAL1`:

```asm
        LDA #22
        STA SPAL0       ; colour 1
        LDA #11
        STA SPAL0+1     ; colour 2
        LDA #0
        STA SPAL0+2     ; colour 3
```

Video registers are read once at the end of the frame, so set `SPR0X`/`SPR0Y` once per frame after
you have moved things. X 192 or more or Y 160 or more hides a sprite.

**Line limit.** Like the NES, a line can hold 8 units of sprite: an 8×8 sprite uses 1, a 16×16
sprite 2. Lower slots win; rows that do not fit are not drawn and `STAT` bit0 (`ST_OVER`) is set.
A sprite counts even when it is hidden at X ≥ 192, so turn unused ones off (`S_ON` clear).
`S_BEHIND` puts a sprite behind the background: it only shows over background colour 0.

## 7. Buttons

`BTN` holds one bit per button. Test them with the masks `B_LEFT B_RIGHT B_UP B_DOWN B_A B_B`:

```asm
        LDA BTN
        AND #B_RIGHT
        BEQ .nr         ; not pressed: skip
        INC PX
.nr:
```

Labels starting with `.` are local: you can reuse `.nr` under every global label.

To react only to a new press, keep last frame's `BTN` in a variable and compare.

## 8. Movement and gravity with 8-bit numbers

There is no multiply and no fractions. Use small signed speeds. Negative numbers are two's
complement, so `ADC` works for both directions:

```asm
        LDA VY          ; gravity: speed += 1 until 4
        BMI .up
        CMP #4
        BCS .max
.up:    INC VY
.max:   LDA PY          ; position += speed
        CLC             ; always CLC before ADC, SEC before SBC
        ADC VY
        STA PY
        CMP #128        ; landed?
        BCC .air
        LDA #128
        STA PY
        LDA #0
        STA VY
.air:
```

Jump = set `VY` to a negative number (`LDA #-7` / `STA VY`).

For smoother motion use "fixed point": keep a second byte as the fraction and add with carry.

## 9. Collisions

**Sprite vs sprite:** compare positions in software, like on the NES (there is no collision
hardware for sprites). Two boxes overlap when they overlap on X **and** on Y. For two 8x8 sprites
at (PX, PY) and (CX, CY) that means `PX - CX` and `PY - CY` are both in -7..7. Adding 7 turns
-7..7 into 0..14, so one unsigned compare checks both ends:

```asm
        LDA PX
        SEC
        SBC CX          ; A = PX - CX (wraps below 0, that is fine)
        CLC
        ADC #7          ; -7..7 -> 0..14
        CMP #15
        BCS .none       ; too far left or right
        LDA PY
        SEC
        SBC CY
        CLC
        ADC #7
        CMP #15
        BCS .none       ; too far above or below
        ; ... the boxes touch
.none:
```

For other sizes (box A at PX, box B at CX): add (width A - 1) instead of 7 and compare with
(width A + width B - 1) instead of 15; the same with the heights for Y. A "hitbox" a bit smaller
than the picture makes near misses feel fair. With many objects, test
the player against each one in a loop (`LDX` over a table of X and Y positions).

**Sprite 0 hit:** `STAT` bit1 (`ST_HIT0`) is 1 after a frame in which an opaque pixel of sprite 0
was drawn over a background pixel that is not colour 0 (as on the NES; it also counts when sprite 0
is behind the background). Only slot 0 has it, and it is read on the next frame:

```asm
        LDA STAT
        AND #ST_HIT0
        BEQ .nohit      ; sprite 0 did not touch the background
```

**Sprite vs background:** turn the sprite's position into a name-table position and read the tile:
column = `(x + SCX) / 8` (three `LSR`), row = `y / 8`. Then `NT + row*32 + column`. Multiply by 32 is
five `ASL`s, or keep a small table of row addresses.

## 10. Sound

3 channels, 4 registers each: `SNDnNOTE` (1-63, 25 = middle C), `SNDnVOL` (0-15), `SNDnWAVE`
(`W_SQUARE W_TRI W_NOISE W_SAW`), `SNDnDEC` (fade: volume drops 1 every N frames).

```asm
        LDA #37         ; a "jump" blip
        STA SND0NOTE
        LDA #W_SQUARE
        STA SND0WAVE
        LDA #1
        STA SND0DEC
        LDA #10
        STA SND0VOL     ; the sound plays from the end of this frame
```

With `DEC` set, one write is a whole sound effect and the CPU does nothing more. For music, keep a
table of notes and write one every few frames.

## 11. Random numbers

Every read of `RND` gives a new random byte. `AND #127` limits it to 0-127, then add an offset.

## 12. Checking your game without the browser

```powershell
node tools/check.js carts/mygame.asm --frames 120 --png shot.png --hold right+a
```

This assembles the cartridge, tells you its size and whether the license line is in, runs it
headless (holding the given buttons) and saves a screenshot. Use it to catch crashes, slowdown and
a full cartridge. It needs Node.js.

To put your game on the cartridge shelf, save it as `carts/<name>.asm` and run
`node tools/build.js`.

## 13. Making it fit: the art of 8 KB

You will run out of space and CPU. That is the game. Ideas that work well:

- **Reuse tiles with flips** (`+64`, `+128`): one corner tile makes four corners.
- **Metatiles:** describe levels with 16×16 or 32×32 blocks made of tiles, then compress the level
  as runs of blocks. A level becomes a few hundred bytes.
- **Raster for colour:** the same tiles look different in each area by changing colours per line
  (sky gradients, water, caves). It costs nothing.
- **Tables instead of code:** a 16-byte table is often smaller and faster than branches.
- **Zero page** for everything used often: shorter and faster instructions.
- **Do work only when it changes:** draw a new column only when the scroll crosses 8 pixels, update
  the HUD only when the score changes.
- **Spread work over frames:** if something is slow, do half this frame and half the next.

## 14. Where to go next

- `HARDWARE.md`: the full reference. Every instruction with its cycle count, every register.
- `carts/starter.asm`: everything in this tutorial in one small game. Copy it and change it.
- `CLAUDE.md`: how to build your game with Claude's help.
