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
license: .db $4D,$43,$FF,$88,$CE,$C8,$DF,$84,$37,$F0,$C6,$26,$30,$73,$17,$C3,$B0,$1B,$40,$10,$AE,$9E,$7E,$08,$41,$3B,$DC,$78,$53,$0B,$66,$BD,$47,$EC,$2E,$A5,$AD,$59,$7B,$6D,$E2,$C3,$9C,$AE,$B2,$36,$FF,$4F,$1E,$B1,$0C   ; MICO cart-bound license (works only for this exact hello cartridge)
box:    .db $55,$55, $6A,$A9, $6F,$F9, $6F,$F9, $6F,$F9, $6F,$F9, $6A,$A9, $55,$55
