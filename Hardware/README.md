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

- A red plug symbol at a rod means that its board is disconnected or its angle
  sensor does not answer. Plug the board in again. The game does the rest.
- **H** shows every board and its values.
- **F2** recalibrates. Put every rod in the middle first.
- A rod that moves the wrong way: tick its Invert box in
  `Assets/Hardware/RodBoards`.
- Both players hold their buttons for 3 seconds, inside 5 seconds, to restart
  the match.
- For a spare board, upload the sketch with the right name.

## Data lines

115200 baud, 7 values, at least 10 lines a second:

```
name,pos,hall,sensor,angle,button,millis
B1,-112,1,1,1808,0,48213
```

| Value | Meaning |
| --- | --- |
| pos | slide position in mm, counted from where the board started |
| hall | 1 at either end of the slide |
| sensor | 1 while the angle sensor answers |
| angle | rod angle in tenths of a degree, 0-3599 |
| button | 1 while pressed |
| millis | time since the board started, so the game sees a restart |

The game ignores every other line. `SerialManager` connects the boards, and
`RodBoard` calibrates them. When the sketch changes, change this file too.
