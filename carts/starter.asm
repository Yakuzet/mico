; STARTER - a tiny complete MICO game to build on.
; A cat-shaped block runs and jumps on grass, collects coins and shows the score as coins in the
; top row. It uses every basic part of the console: tiles + name table, raster colours, two sprites,
; buttons, gravity, a software collision test (bounding boxes) and two sound channels.
;
; Controls: left/right = run, A = jump.

; ---------- zero-page variables (fast, 1.5 KB RAM in total) ----------
PX      = $00           ; player X
PY      = $01           ; player Y (top edge)
VY      = $02           ; vertical speed, signed: negative = up
GROUND  = $03           ; 1 = standing on the ground
CX      = $04           ; coin X
SCORE   = $05           ; coins collected (0-24)
ATTR    = $06           ; player sprite attributes (facing direction)

FLOOR   = 128           ; Y of the player when standing (grass starts at line 136)
COINY   = 104           ; coin height (reachable with a jump)

; ---------- setup, runs once ----------
start:
        LDA #49         ; PAL0: sky starts dark blue (hue blue=49); raster changes it per line below
        STA PAL0
        LDA #9          ; PAL1: dark orange (dirt specks)
        STA PAL1
        LDA #14         ; PAL2: dark amber (dirt)
        STA PAL2
        LDA #29+2       ; PAL3: green (grass)
        STA PAL3

        LDA #19+3       ; sprite palette 0 (player): yellow, orange, black
        STA SPAL0
        LDA #9+2
        STA SPAL0+1
        LDA #0
        STA SPAL0+2
        LDA #14+1       ; sprite palette 1 (coin): amber outline, yellow body, white shine
        STA SPAL1
        LDA #19+3
        STA SPAL1+1
        LDA #3
        STA SPAL1+2

        LDA #tiles/64   ; tile bank (must be 64-byte aligned, see .align below)
        STA CHR
        STA CHRHUD

        ; raster: %ssrrrrrr = slot ss gets colour rrrrrr from this line on. Costs 0 CPU per frame.
        LDA #$C0|(19+3) ; line 0: slot 3 = yellow, so the score coins in row 0 are yellow
        STA RASTER+0
        LDA #$C0|(29+2) ; line 8: slot 3 back to green for the grass
        STA RASTER+8
        LDA #49+1       ; slot 0 (sky) gradient: blue at the top ...
        STA RASTER+9
        LDA #44+1
        STA RASTER+40
        LDA #44+2
        STA RASTER+72
        LDA #44+3       ; ... light sky near the ground
        STA RASTER+104

        ; ground: name-table row 17 = grass top (tile 2), rows 18-19 = dirt (tile 1)
        LDX #31
.g:     LDA #2
        STA NT+17*32,X
        LDA #1
        STA NT+18*32,X
        STA NT+19*32,X
        DEX
        BPL .g

        ; sprites
        LDA #<cat
        STA SPR0L
        LDA #>cat
        STA SPR0H
        LDA #<coin
        STA SPR1L
        LDA #>coin
        STA SPR1H
        LDA #S_ON|S_PAL1
        STA SPR1A
        LDA #COINY
        STA SPR1Y

        LDA #40
        STA PX
        LDA #FLOOR
        STA PY
        LDA #S_ON
        STA ATTR
        LDA #140
        STA CX

; ---------- main loop: one pass per frame ----------
loop:   HLT                     ; wait for the next frame (30 per second)

        ; --- coin pickup: do the two 8x8 boxes (player, coin) overlap? ---
        ; MICO, like the NES, has no sprite-vs-sprite collision hardware: compare positions.
        ; Two 8x8 boxes overlap when PX-CX and PY-COINY are both in -7..7.
        ; Adding 7 maps -7..7 to 0..14, so one unsigned compare (< 15) tests both ends.
        LDA PX
        SEC
        SBC CX                  ; A = PX - CX (wraps below 0, that is fine)
        CLC
        ADC #7
        CMP #15
        BCS .nocoin             ; too far left or right
        LDA PY
        SEC
        SBC #COINY              ; A = PY - COINY
        CLC
        ADC #7
        CMP #15
        BCS .nocoin             ; too far above or below
        LDA RND                 ; new coin X: 24..151
        AND #127
        CLC
        ADC #24
        STA CX
        LDA #49                 ; "ding" on channel 1: triangle, fades by itself
        STA SND1NOTE
        LDA #W_TRI
        STA SND1WAVE
        LDA #2
        STA SND1DEC
        LDA #12
        STA SND1VOL
        LDX SCORE               ; draw one more coin tile in the top row
        CPX #24
        BCS .nocoin
        LDA #3
        STA NT,X
        INC SCORE
.nocoin:

        ; --- run left / right (2 pixels per frame) ---
        LDA BTN
        AND #B_LEFT
        BEQ .nl
        LDA #S_ON|S_FLIPX       ; face left
        STA ATTR
        LDA PX
        CMP #10
        BCC .nl
        DEC PX
        DEC PX
.nl:    LDA BTN
        AND #B_RIGHT
        BEQ .nr
        LDA #S_ON               ; face right
        STA ATTR
        LDA PX
        CMP #176
        BCS .nr
        INC PX
        INC PX
.nr:

        ; --- jump: only when standing ---
        LDA BTN
        AND #B_A
        BEQ .nj
        LDA GROUND
        BEQ .nj
        LDA #-7                 ; upward speed
        STA VY
        LDA #37                 ; jump sound on channel 0
        STA SND0NOTE
        LDA #W_SQUARE
        STA SND0WAVE
        LDA #1
        STA SND0DEC
        LDA #10
        STA SND0VOL
.nj:

        ; --- gravity: VY += 1 until it reaches 4 ---
        LDA VY
        BMI .fall               ; still moving up: always accelerate down
        CMP #4
        BCS .fast
.fall:  INC VY
.fast:
        LDA PY                  ; PY += VY (two's complement add works for negative VY)
        CLC
        ADC VY
        STA PY
        CMP #FLOOR
        BCC .air
        LDA #FLOOR              ; landed
        STA PY
        LDA #0
        STA VY
        LDA #1
        STA GROUND
        BRA .moved
.air:   LDA #0
        STA GROUND
.moved:

        ; --- write sprite registers (read by the video hardware at the end of the frame) ---
        LDA PX
        STA SPR0X
        LDA PY
        STA SPR0Y
        LDA ATTR
        STA SPR0A
        LDA CX
        STA SPR1X
        JMP loop

; ---------- data ----------
; LICENSE: every cartridge needs a license from the publisher, or the console stops at the logo.
; Each license is a signed 51-byte block made for one person. Paste the line you got on the next line.
; license: .db ...   <- paste your license line from the publisher here

; sprites: 8x8, 2 bits per pixel, 2 bytes per row, leftmost pixel in the top bits
cat:    .db $15,$54, $55,$55, $75,$5D, $55,$55, $5A,$A5, $55,$55, $15,$54, $20,$08
coin:   .db $05,$50, $1A,$A4, $6E,$A9, $6E,$A9, $6A,$A9, $6A,$A9, $1A,$A4, $05,$50

; tile bank: CHR points here in 64-byte units, so it must start on a 64-byte boundary
        .align 64
tiles:  .ds 16                                                          ; 0: empty (slot 0 = sky)
        .db $AA,$AA, $A6,$AA, $AA,$AA, $AA,$9A, $AA,$AA, $6A,$AA, $AA,$AA, $AA,$A9   ; 1: dirt
        .db $FF,$FF, $FF,$FF, $FB,$BF, $AA,$AA, $A6,$AA, $AA,$AA, $AA,$9A, $AA,$AA   ; 2: grass top
        .db $00,$00, $0F,$F0, $3F,$FC, $3F,$FC, $3F,$FC, $3F,$FC, $0F,$F0, $00,$00   ; 3: score coin
