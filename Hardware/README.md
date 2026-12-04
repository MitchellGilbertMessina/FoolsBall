# FoolsBall hardware

Four Arduinos (UNO R4 Minima), one per rod, each on its own USB cable. Any USB
socket works: each board sends its name.

| Name | Rod |
| --- | --- |
| `B1` | Blue goalie |
| `B2` | Blue players |
| `R1` | Red goalie |
| `R2` | Red players |

The sketch is `firmware/FoolsBall_Rod/FoolsBall_Rod.ino`. Set `ROD_NAME` at the
top before you upload it to each board. The wiring is in the sketch.

## At the festival

1. Turn off sleep on the computer. Use a powered USB hub.
2. Close the Arduino Serial Monitor. It blocks the game from the port.
3. Start the game, and slide each rod to both ends once.

- A red plug symbol at a rod means that its board is disconnected. Plug
  it in again. The game does the rest.
- **H** shows every board and its values.
- **F2** recalibrates. Put every rod in the middle first.
- A rod that moves the wrong way: tick its Invert box in
  `Assets/Hardware/RodBoards`.
- Both players hold their buttons for 3 seconds, inside 5 seconds, to restart
  the match.
- For a spare board, upload the sketch with the right name.

## Data lines

115200 baud, 9 values, at least 10 lines a second:

```
name,pos,hall,homed,angle,speed,spin,button,press_ms
B1,112,0,0,1835,-240,1260,0,180
```

The game uses `name`, `pos`, `hall`, `homed`, `angle` and `button`. The sketch
explains each value.

The game ignores every other line. `SerialManager` connects the boards, and
`RodBoard` calibrates them. When the sketch changes, change this file too.
