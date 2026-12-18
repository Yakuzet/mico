; HELLO - the smallest MICO v4 program
; Changes the background color every line (raster) and moves a sprite with the d-pad.
X_ = $00
Y_ = $01
start:
        LDX #0                  ; write a color gradient to slot 0 over 160 lines
.r:     TXA
        LSR
        LSR
        LSR
        CLC
        ADC #4                  ; palette: 4 + hue*5 + brightness (a rough rainbow)
        STA RASTER,X
        INX
        CPX #160
        BNE .r
        LDA #60
        STA X_
        STA Y_
        LDA #<box
        STA SPR0L
        LDA #>box
        STA SPR0H
        LDA #S_ON
        STA SPR0A
loop:   HLT
        LDA BTN
        LSR
        BCC .nl
        DEC X_
.nl:    LSR
        BCC .nr
        INC X_
.nr:    LSR
        BCC .nu
        DEC Y_
.nu:    LSR
        BCC .nd
        INC Y_
.nd:    LDA X_
        STA SPR0X
        LDA Y_
        STA SPR0Y
        JMP loop
; LICENSE: this example ships with a cart-bound license: it unlocks the console for this exact
; cartridge only. Change any byte of HELLO, or paste the line into another cartridge, and the console
; shows the PIRATE screen. For your own games you need your own license from the publisher.
license: .db $4D,$43,$FF,$83,$C9,$69,$21,$BF,$4E,$F9,$DC,$61,$B1,$26,$83,$E4,$DA,$FC,$36,$70,$9F,$80,$1D,$8B,$35,$62,$FC,$CF,$19,$87,$7A,$B8,$9C,$7A,$BA,$07,$87,$4B,$30,$4A,$C8,$04,$B6,$D1,$DF,$2D,$B5,$00,$EA,$24,$0B   ; MICO license for "Hello" by MICO Team (only this exact cartridge)
box:    .db $55,$55, $6A,$A9, $6F,$F9, $6F,$F9, $6F,$F9, $6F,$F9, $6A,$A9, $55,$55
