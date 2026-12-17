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
; LICENSE: every cartridge needs a license from the publisher, or the console stops at the logo.
; Each license is a signed 51-byte block made for one person. Paste the line you got on the next line.
; license: .db ...   <- paste your license line from the publisher here
box:    .db $55,$55, $6A,$A9, $6F,$F9, $6F,$F9, $6F,$F9, $6F,$F9, $6A,$A9, $55,$55
