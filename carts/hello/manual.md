# HELLO
## Instruction Booklet

Thank you for choosing **HELLO** for your MICO Mini Entertainment Computer.

Please read this booklet before you play, and keep it in a safe place.

![The little box, waiting for you](art/shot1.png)

---

## Getting started

1. Make sure the MICO console is switched **off**.
2. Insert the HELLO cartridge firmly into the slot, label facing you.
3. Press **POWER**. The MICO logo appears, then the rainbow.

> TIP: press any button during the logo to skip it.

To start again, press **RESET**. To change games, press **EJECT**.

---

## Controls

- **D-pad** moves the box up, down, left and right.
- The box can go off the screen. It always comes back!

![Moving across the bands](art/shot2.png)

There is no score and no ending. HELLO is a toy for your eyes and a lesson for your hands.

---

## How it works

MICO draws the picture one line at a time. Before each line it looks at a small table, the **raster table**, and uses that colour for the background.

HELLO fills that table with 160 colours, one per line. That is the whole rainbow: no tiles, no picture, only one number per line.

The box is **sprite 0**: an 8x8 picture that the hardware draws on top, wherever you put it.

---

## Make it yours

Open the **Dev** tab and load `hello`. Try these:

- Change `ADC #4` to `ADC #24` for cooler colours.
- Change `LSR` three times to two: thinner bands.
- Draw your own box: edit the eight `.db` lines at the end.

Press **Ctrl+Enter** to try your change at once.

*Happy hacking from the MICO Team!*
