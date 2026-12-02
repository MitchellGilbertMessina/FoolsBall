# FoolsBall hardware: serial protocol

The Arduino sends the state of the rods to the game over USB serial.
The game reads it in `SerialManager` (transport and handshake) and
`SerialRodSource` (meaning of each value). The meaning of each value is set
in a `RodHardwareProfile` asset, which is set on `SerialManager` in the
`Systems` prefab.

**Rule:** the firmware, this file and the profile asset describe the same
protocol. When one changes, change all three in the same commit.

Put the Arduino sketch in `Hardware/firmware/`.

## Connection

| Setting | Value |
|---|---|
| Baud rate | 115200 (`SerialManager.baudRate`) |
| Line end | newline (`\n`) |
| Number format | `.` as the decimal point (invariant culture) |
| DTR / RTS | on. On most boards this resets the Arduino when the port opens. |

## Data lines

Each line is comma-separated numbers, for example:

```
182.5,540.0,12.0,-300.0,0,0,0,0,0,0
```

- A line must have **at least** the number of values that the profile reads
  (the highest index + 1), and at most 64.
- Extra values are allowed and ignored.
- A value that does not parse keeps its last good value.

### Jam build (two rods)

These are the defaults in `RodHardwareProfile`.

| Index | Rod | Meaning | Units |
|---|---|---|---|
| 0 | 0 (Red back) | rotation | degrees, any zero. The game sets the zero on connect. |
| 1 | 0 (Red back) | slide | raw encoder units. Calibration 94.6 → 990. |
| 2 | 1 (Blue back) | rotation | degrees |
| 3 | 1 (Blue back) | slide | raw encoder units. Calibration −671 → −17. |
| 4 | 0 | button (serve) | `1` = pressed |
| 5 | 1 | button (serve) | `1` = pressed |
| 6 | 0 | limit switch A | `1` = pressed. Sets slide min (or max if inverted). |
| 7 | 0 | limit switch B | `1` = pressed. Sets slide max (or min if inverted). |
| 8 | 1 | limit switch A | `1` = pressed |
| 9 | 1 | limit switch B | `1` = pressed |

The profile reads indices 0–9, so each line must have at least 10 values.
Before this change, the game accepted lines with 5–12 values. If the firmware
sends values 10 and 11, record what they mean here.

### Single goalie controller (one rod, no button)

One line per update: `pos,hall,homed,angle,speed,spin`, for example
`-112,1,0,-18088,0,535`.

| Index | Field | What it really does (measured 2026-12-03) | Used by the game |
| --- | --- | --- | --- |
| 0 | pos | slide count in mm, **relative**: it starts wherever the controller powered up (one log ran from about -116 to +68) | slide, through a travel window |
| 1 | hall | 1 at **either** end of the travel (a magnet at each end) | End Sensor: which end is decided by `pos` |
| 2 | homed | stays 0: the firmware cannot tell the two ends apart | not used (Homed Index -1) |
| 3 | angle | rotation in tenths of a degree, counting past 360 | rotation, Rotation Scale -0.1 (the sign turns it the right way for this rod) |
| 4 | speed | slide speed in mm/s | no |
| 5 | spin | rotation speed in degrees/s | no |

Profile mapping (rod 1, `PlayerBlue Goalie`): Rotation Index 3, Rotation Scale
-0.1, Slide Index 0, End Sensor Index 1, Travel 184 (mm between the two
sensor points), Homed Index -1, Button and Limit indices -1. The game keeps a
184 mm window: centred on the first reading, moved along when `pos` passes an
edge, snapped to an end each time `hall` rises (low `pos` in the window = the
low end). The controller has no button: its team serves and starts with the
keyboard (Q red, P blue), and the mouse drives the other rods.

A hardware fix would let the firmware home by itself: magnets of opposite
polarity at the two ends with an analog (linear) Hall sensor, or a second
sensor. Then `homed` becomes useful and the profile can use Homed Index 2.

## Commands

A line that is exactly one of these words is a command, not data.

| Line | Effect |
|---|---|
| `GAME_RESET` | Starts a new match: removes all balls and sets the score to 0 : 0. |
| `ARDUINO_RESET` | Logged only. The firmware sends it when it boots. |

## Handshake

The game tries each serial port in turn:

1. Open the port and discard the first line (it is often partial).
2. Read the next line. Accept the port if that line is a data line with
   enough values.
3. Otherwise close the port, and try again after 1 second.

If a port sends numbers but too few values, the Console shows a warning with
the count. This usually means the firmware and the profile do not match.

## Change the wiring (for example, to add the striker rods)

1. Change the firmware and put the new sketch in `Hardware/firmware/`.
2. In the profile asset, add a mapping for each new rod. Its `rodId` must match
   the rod's `FoosballController.rodId` in the scene (strikers: 3 and 4).
   Set unwired inputs to `-1`.
3. Update the index table in this file.
4. Check the Console. The profile warns when two inputs use the same index or
   two mappings use the same `rodId`.
