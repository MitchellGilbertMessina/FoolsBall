// FoolsBall rod controller -> Unity.  Arduino UNO R4 Minima (also works on a classic Uno).
// One board per rod. Set ROD_NAME below (B1, B2, R1 or R2) before uploading to each board.
//
// Wiring (same as the full test)
//   Slot sensor A (handle end)     DO -> D2      Slot sensor B (slotted, AS5600 end) DO -> D3
//   A3144 Hall (flat face to you, legs down): left -> 5V, middle -> GND, right -> D4
//   AS5600: VCC -> 5V, GND -> GND, SDA -> SDA/A4, SCL -> SCL/A5, DIR -> GND
//   Arcade button (optional): one terminal -> D5, the other -> GND. Boards without one just send 0.
//
// Sends one line per update:
//     name,pos,hall,homed,angle,speed,spin,button,press_ms     e.g.  B1,112,0,1,1835,-240,1260,0,180
//   name   which board this is: B1, B2, R1 or R2
//   pos    slide position in mm (0 = handle fully in, 220 = fully out)
//   hall   1 while the Hall sensor is over a home magnet
//   homed  1 once both home magnets have been seen (or after 'z')
//   angle  rod rotation in TENTHS of a degree, keeps counting past 360 (3600 = one turn)
//   speed  slide speed in mm/s   (+ = pulling out)
//   spin   rotation speed in degrees/s
//   button 1 while the arcade button is held down (sent the moment it changes)
//   press_ms  while held: how long it has been held so far.
//             after release: how long that press lasted (stays until the next press)
// Updates go out only when something changes, at most 250 a second, plus a heartbeat 10 a second.
// Lines starting with '#' are messages (homing, drift fixes, AS5600 reconnects); Unity just logs them.
// If the AS5600 drops out (loose wire, Arduino reset mid-read) it is restarted automatically.
//
// Commands:  z = handle is fully in, call it 0    a = rod is upright, call this angle 0
//            f = flip slide direction    g = flip spin direction    ? = print the board name

#include <Wire.h>

const char ROD_NAME[] = "R2";            // B1, B2, R1 or R2: change for each board

// ---------- pins and geometry ----------
const uint8_t PIN_A = 2, PIN_B = 3, PIN_HALL = 4, PIN_BUTTON = 5;
const unsigned long DEBOUNCE_MS = 15;  // ignore switch bounce shorter than this
const float MAG_FRONT = 5.0, MAG_BACK = 215.0;   // home magnet centres, in slide mm
const float SPACING_TOL = 15.0;
const long PASS_MIN = 2, PASS_MAX = 20;

// ---------- slide counting (interrupts) ----------
volatile long count = 0;
volatile int8_t stepDir = 0;
volatile uint8_t lastState = 0;
const int8_t QDEC[16] = { 0, +1, -1, 0,  -1, 0, 0, +1,  +1, 0, 0, -1,  0, -1, +1, 0 };
void onEdge() {
  uint8_t s = (digitalRead(PIN_A) << 1) | digitalRead(PIN_B);
  int8_t d = QDEC[(lastState << 2) | s];
  if (d) { count += d; stepDir = d; }
  lastState = s;
}

// ---------- homing ----------
int8_t slideDir = 1;
float offset = 110;              // until homed, assume we started in the middle
bool homed = false, haveFirst = false;
float firstCentre = 0;
bool hallWas = false;
long onRaw = 0;
int8_t onDir = 0;

void magnetPassed(float centreRaw) {
  if (homed) {
    float here = centreRaw + offset;
    float target = fabs(here - MAG_FRONT) < fabs(here - MAG_BACK) ? MAG_FRONT : MAG_BACK;
    float fix = (target - centreRaw) - offset;
    offset += fix;
    Serial.print(F("# ")); Serial.print(ROD_NAME); Serial.print(F(" drift fixed at ")); Serial.print(target == MAG_FRONT ? F("front") : F("back"));
    Serial.print(F(" magnet: ")); Serial.print(fix, 1); Serial.println(F(" mm"));
    return;
  }
  if (!haveFirst) { firstCentre = centreRaw; haveFirst = true; Serial.print(F("# ")); Serial.print(ROD_NAME); Serial.println(F(" one magnet seen, slide to the other end")); return; }
  float gap = fabs(centreRaw - firstCentre);
  if (fabs(gap - (MAG_BACK - MAG_FRONT)) <= SPACING_TOL) {
    offset = MAG_FRONT - min(centreRaw, firstCentre);
    homed = true;
    Serial.print(F("# ")); Serial.print(ROD_NAME); Serial.print(F(" homed, magnets measured ")); Serial.print(gap, 1); Serial.println(F(" mm apart (should be 210)"));
  } else {
    firstCentre = centreRaw;
  }
}

// ---------- AS5600 ----------
const uint8_t AS5600 = 0x36;
bool asFound = false;
int lastRawAngle = -1;
long turnCounts = 0, turnZero = 0;     // 4096 counts per turn
int8_t spinDir = 1;


// ---------- I2C recovery ----------
// If the Arduino resets in the middle of a read, the AS5600 can be left holding SDA low,
// which blocks every later read until it loses power. Clocking SCL a few times lets it
// finish and let go. Then we (re)start Wire and look for the chip, a few tries.
void i2cUnstick() {
  pinMode(SDA, INPUT_PULLUP);
  pinMode(SCL, INPUT_PULLUP);
  delayMicroseconds(10);
  if (digitalRead(SDA) == LOW) {
    pinMode(SCL, OUTPUT);
    for (uint8_t i = 0; i < 16 && digitalRead(SDA) == LOW; i++) {
      digitalWrite(SCL, LOW);  delayMicroseconds(10);
      digitalWrite(SCL, HIGH); delayMicroseconds(10);
    }
    pinMode(SDA, OUTPUT);                       // send a STOP so the chip resets its state
    digitalWrite(SDA, LOW);  delayMicroseconds(10);
    digitalWrite(SCL, HIGH); delayMicroseconds(10);
    digitalWrite(SDA, HIGH); delayMicroseconds(10);
  }
  pinMode(SDA, INPUT);
  pinMode(SCL, INPUT);
}

bool wireStarted = false;
bool startAS5600() {
  if (wireStarted) Wire.end();
  i2cUnstick();
  Wire.begin();
  wireStarted = true;
  Wire.setClock(100000);                        // safe over the long ribbon
  for (uint8_t tries = 0; tries < 5; tries++) {
    delay(10);
    Wire.beginTransmission(AS5600);
    if (Wire.endTransmission() == 0) return true;
  }
  return false;
}

unsigned long lastAsRetry = 0;
uint8_t asFails = 0;

bool readAngle(int &raw) {
  Wire.beginTransmission(AS5600);
  Wire.write(0x0C);
  if (Wire.endTransmission(false) != 0) return false;
  if (Wire.requestFrom(AS5600, (uint8_t)2) != 2) return false;
  raw = ((Wire.read() & 0x0F) << 8) | Wire.read();
  return true;
}

// ---------- speeds ----------
float speedMmS = 0, spinDegS = 0;
long lastSpeedPos = 0, lastSpeedTurn = 0;
unsigned long lastSpeedUs = 0;
const float SMOOTH = 0.35;             // 0..1, higher = snappier, lower = smoother

// ---------- output ----------
long sPos = 0x7fffffff, sAngle = 0x7fffffff;
int sHall = -1, sHomed = -1, sSpeed = 0, sSpin = 0, sButton = -1;

// ---------- button ----------
bool button = false, buttonRead = false;
unsigned long buttonChangedMs = 0;
unsigned long pressStartMs = 0, pressMs = 0;   // running hold time, then the final length of the press
unsigned long sPressMs = 0;
unsigned long lastSendMs = 0;

long slideRaw(int8_t &dirOut) {
  noInterrupts();
  long c = count;
  int8_t d = stepDir;
  interrupts();
  dirOut = d * slideDir;
  return c * slideDir;
}

void setup() {
  Serial.begin(115200);
  pinMode(PIN_A, INPUT_PULLUP);
  pinMode(PIN_B, INPUT_PULLUP);
  pinMode(PIN_HALL, INPUT_PULLUP);
  pinMode(PIN_BUTTON, INPUT_PULLUP);    // pressed = LOW; an unwired pin stays HIGH = not pressed
  pinMode(LED_BUILTIN, OUTPUT);
  lastState = (digitalRead(PIN_A) << 1) | digitalRead(PIN_B);
  attachInterrupt(digitalPinToInterrupt(PIN_A), onEdge, CHANGE);
  attachInterrupt(digitalPinToInterrupt(PIN_B), onEdge, CHANGE);
  lastSpeedUs = micros();
  Serial.print(F("# board ")); Serial.println(ROD_NAME);
  asFound = startAS5600();
  if (!asFound) { Serial.print(F("# ")); Serial.print(ROD_NAME); Serial.println(F(" AS5600 not found yet, will keep trying")); }
}

void loop() {
  // --- slide + Hall homing ---
  int8_t dir;
  long raw = slideRaw(dir);
  bool hallOn = digitalRead(PIN_HALL) == LOW;
  digitalWrite(LED_BUILTIN, hallOn);
  if (hallOn && !hallWas) { onRaw = raw; onDir = dir; }
  if (!hallOn && hallWas) {
    long w = raw - onRaw;
    if (onDir != 0 && (w > 0) == (onDir > 0) && labs(w) >= PASS_MIN && labs(w) <= PASS_MAX)
      magnetPassed((onRaw + raw) / 2.0);
  }
  hallWas = hallOn;
  long pos = lround(raw + offset);

  // --- rotation ---
  int ra;
  bool gotAngle = asFound && readAngle(ra);
  if (asFound && !gotAngle && ++asFails >= 20) {                     // 20 failed reads in a row: restart it
    asFound = false;
    Serial.print(F("# ")); Serial.print(ROD_NAME); Serial.println(F(" AS5600 lost, restarting it"));
  }
  if (gotAngle) asFails = 0;
  if (!asFound && millis() - lastAsRetry > 500) {                    // retry twice a second
    lastAsRetry = millis();
    asFound = startAS5600();
    if (asFound) { lastRawAngle = -1; asFails = 0; Serial.print(F("# ")); Serial.print(ROD_NAME); Serial.println(F(" AS5600 connected")); }
  }
  if (gotAngle) {
    if (lastRawAngle >= 0) {
      int d = ra - lastRawAngle;
      if (d > 2048) d -= 4096;
      if (d < -2048) d += 4096;
      turnCounts += d;
    }
    lastRawAngle = ra;
  }
  long turn = (turnCounts - turnZero) * spinDir;
  long angle10 = lround(turn * 3600.0 / 4096.0);

  // --- speeds, every 5 ms ---
  unsigned long nowUs = micros();
  if (nowUs - lastSpeedUs >= 5000) {
    float dt = (nowUs - lastSpeedUs) / 1e6;
    float v = (raw - lastSpeedPos) / dt;                      // mm/s
    float w = (turn - lastSpeedTurn) * 360.0 / 4096.0 / dt;   // deg/s
    speedMmS += SMOOTH * (v - speedMmS);
    spinDegS += SMOOTH * (w - spinDegS);
    if (fabs(speedMmS) < 2) speedMmS = 0;
    if (fabs(spinDegS) < 5) spinDegS = 0;
    lastSpeedPos = raw; lastSpeedTurn = turn; lastSpeedUs = nowUs;
  }
  int speed = (int)lround(speedMmS), spin = (int)lround(spinDegS);

  // --- button, debounced ---
  unsigned long nowMs = millis();
  bool r = digitalRead(PIN_BUTTON) == LOW;
  if (r != buttonRead) { buttonRead = r; buttonChangedMs = nowMs; }
  if (buttonRead != button && nowMs - buttonChangedMs >= DEBOUNCE_MS) {
    button = buttonRead;
    if (button) pressStartMs = buttonChangedMs;                     // when the contact first closed
    else pressMs = buttonChangedMs - pressStartMs;                  // final length of this press
  }
  if (button) pressMs = nowMs - pressStartMs;
  bool buttonChanged = (int)button != sButton;

  // --- send only when it matters ---
  bool changed = pos != sPos || (int)hallOn != sHall || (int)homed != sHomed ||
                 labs(angle10 - sAngle) >= 5 ||                      // half a degree
                 abs(speed - sSpeed) >= 20 || abs(spin - sSpin) >= 30 ||
                 (speed == 0 && sSpeed != 0) || (spin == 0 && sSpin != 0);
  if (buttonChanged || (changed && nowMs - lastSendMs >= 4) || nowMs - lastSendMs >= 100) {
    Serial.print(ROD_NAME); Serial.print(',');
    Serial.print(pos);     Serial.print(',');
    Serial.print(hallOn);  Serial.print(',');
    Serial.print(homed);   Serial.print(',');
    Serial.print(angle10); Serial.print(',');
    Serial.print(speed);   Serial.print(',');
    Serial.print(spin);    Serial.print(',');
    Serial.print(button);  Serial.print(',');
    Serial.println(pressMs);
    sPos = pos; sHall = hallOn; sHomed = homed; sAngle = angle10; sSpeed = speed; sSpin = spin; sButton = button; sPressMs = pressMs;
    lastSendMs = nowMs;
  }

  // --- commands ---
  while (Serial.available()) {
    char k = Serial.read();
    if (k == 'z') { offset = -raw; homed = true; Serial.println(F("# zeroed by hand")); }
    if (k == 'a') { turnZero = turnCounts; lastSpeedTurn = 0; Serial.println(F("# angle zeroed")); }
    if (k == 'f') { slideDir = -slideDir; homed = false; haveFirst = false; offset = 110 + raw; lastSpeedPos = -raw;
                    Serial.println(F("# slide direction flipped, slide end to end to home again")); }
    if (k == 'g') { spinDir = -spinDir; turnZero = turnCounts; lastSpeedTurn = 0; Serial.println(F("# spin direction flipped")); }
    if (k == '?') { Serial.print(F("# board ")); Serial.println(ROD_NAME); }
  }
}
