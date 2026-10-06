# UI Redesign (Pass C)

This document records the Pass C redesign of the game's interface: what was wrong, the direction chosen, the design
artefacts (Figma and the HTML mockup fallback), what was built in Unity, the fidelity check against the mockups, and
what is still open. The research behind it is in [`UIResearch.md`](UIResearch.md) (23 games, design principles,
palette and type); this document applies it.

**Outcome in one line:** the game now has one screen-space dot, one label-tape tag and one subtitle line. Every value
lives on a device in the world: the Company's CRT terminals (with a printer), the helm's dash CRT, sonar scope and
annunciator lamps, and the gauges. Pause and settings are stamped iron plates. An Assist strip mirrors the critical
values for players who need it.

## 1. Critique of the old UI (red flags)

The Phase A report ([`PlaytestReport.md`](PlaytestReport.md), section UI) found the overlay working but generic.
Its red flags:

| Red flag | Where | Why it hurt |
|---|---|---|
| **One template for everything** (UI-001) | Every terminal, the pause menu | A translucent near-black box with a thin brass border, the default runtime font in one weight, teal outline buttons. Nothing in the world produced it, so the station's machines were props and the real interface floated in front of them. |
| **The HUD duplicated the dashboard** (UI-002) | Helm | A screen panel repeated depth, speed, fuel and hull beside physical gauges showing the same numbers, plus a permanent list of seven key hints. |
| **Unreadable at 720p** (UI-003) | Everywhere | `ScaleWithScreenSize` with match 0.5 shrank 13 px captions to about 9 px on the target laptops. |
| **Prompts** (UI-004, PT-014) | On foot | A generic keycap pill showing `E` even on a gamepad, shown for floors near interactables, 11 px at 720p. |
| **Money always on screen** (UI-005) | On foot | Funds sat bottom-left while walking; nothing needs them outside a sale. |
| **A waypoint widget** (UI-006) | Under way | `COURSE / THE SUNKEN CHAPEL ▲ 419 m` in a top-right box. |
| **No feedback on a purchase** (UI-007) | Terminals | The number changed and a toast appeared; no machine did anything. |
| **Controller and focus** (UI-008, PT-011) | Terminals | Untested pad navigation, a hidden focused button that could still be submitted after closing. |
| **Pause didn't pause** (PT-016) | Pause | No pause in solo play, no controls, audio or comfort settings. |

## 2. Art direction

- **The world is the interface.** A value is shown by the device that measures it (UIResearch principle 3). Screen
  space keeps only what the eye needs at the centre of view: the dot, the tag, a subtitle.
- **Two families, two meanings.** *Barlow Condensed* (OFL) marks what people made: tags, plates, lamp legends. *VT323*
  (OFL) marks what the Company's machines print: CRTs, receipts. No third family.
- **Palette with fixed meanings** (UIResearch §8.6): ABYSS `#0B0F10`, IRON `#1A1614`, BONE `#D9D2C1`, PHOSPHOR `#FFC07A`,
  CAUTION `#E0A030`, DANGER `#E5533D`, OK `#7FA88A`, DIM `#8A8272`, PAPER `#DCD5C3` / INK `#2A2724`. Teal is left to
  water and glass: the dash's sonar moved to the same amber phosphor as every Company tube (D-28).
- **Materials, not panels.** Stamped iron plates with rivets, label tape, a curved CRT tube with scanlines, thermal
  paper, filament lamps behind coloured glass. No gradients, blur, rounded cards or icon fonts.
- **Mechanical motion and sound.** CRTs boot with a line that opens into the picture and type on at 120 characters a
  second; lamps warm in 100 ms and cool in 300 ms; the printer feeds in 14 stepper ticks; a relay clunks on a sale.
- **Shape and rhythm, not colour alone.** Caution is an amber triangle blinking at 1 Hz, danger a red square at 3 Hz,
  OK a green circle.

## 3. Design artefacts

### Figma

File: <https://www.figma.com/design/62Z4VDMHmQg810yZGWx4Fn> (page **Diegetic UI v1**).

- **Kit board:** tokens (colour variables), type ramp, the tag, plate rows, settings controls, lamps, receipt.
- **S1 On foot, S2 Terminal, S3 Receipt:** complete frames over in-game backdrops.
- **S4 to S7:** frames with their backdrops placed; the content was not built in Figma. The account is on the Starter
  plan and its Figma MCP call allowance ran out mid-build. Upgrading would mean a purchase, which the brief rules out,
  so the remaining screens were finished with the brief's fallback (D-24).

### HTML mockups (the fallback, complete set)

`Docs/Playtest/UIMockups/`: `kit.html` and `s1_onfoot` … `s7_assist.html`, one shared `mockup.css` with the tokens and
the bundled OFL fonts. `render.sh` renders every page with headless Chrome at 1280×720, 1920×1080, 2560×1440 and
2560×1080 into `renders/` (29 images). The backdrops are in-game captures from Phase A (`Screenshots/ui_src/`).

| Screen | What it specifies |
|---|---|
| Kit | Tokens, type, tag, plate rows, switches, sliders, lamps, receipt |
| S1 On foot | Reticle dot; the tag `[E] USE FUEL PUMP` beside the object, not on it |
| S2 Terminal | The camera eases onto the pump's CRT; 40×16 text mode; numbered options; status line; footer keys |
| S3 Receipt | The sale answers on the status line; a thermal slip feeds from the printer |
| S4 Helm | No screen panel; dash CRT launch check; CLAMPED / CLEAR / HULL lamps; course bug; key placard |
| S5 Pause | One iron plate: RESUME, SETTINGS, NEW EXPEDITION (confirm), QUIT |
| S6 Settings | Tabs COMFORT, CONTROLS, AUDIO, DISPLAY, ASSIST; slider grooves, ON/OFF switches |
| S7 Assist | A single strip mirroring hull, fuel, depth and the current alarm |

## 4. What was built in Unity

All UI is UI Toolkit; the world-space screens are UI Toolkit panels rendered into textures.

### On foot (`HudView`, `SubGame.uss`)

- **Reticle:** one 3 px BONE dot at 50 %, 100 % when something is in reach; hidden in terminal views.
- **Tag:** label tape beside the object's screen bounds (`RuntimePanelUtils.CameraTransformWorldToPanel`), verb plus
  object in capitals with articles dropped, and the binding on the current device from `DeviceGlyphs` (`E`, `X`,
  `SQUARE`…). It appears after 80 ms of dwell and fades in over 100 ms and out over 150 ms; one at a time.
- **Subtitle line:** one line, bottom centre, for messages that need words (captions setting).
- **Gone:** funds, carried scrap count, the keycap prompt, the course box and the sub panel.

### Company terminals (`CrtDisplay`, `CrtPage`, `TerminalPages`, `StationTerminal`, `ReceiptPrinter`, `CrtScreen.shader`)

- Every service point has a kiosk terminal with its own CRT (pump no. 2, salvage no. 5, supplies no. 7, workshop
  no. 9, the expedition board no. 11). The old screen-space terminal view (`TerminalView.cs`) is deleted.
- **Text mode:** 40 columns × 16 rows of VT323 drawn into a 1024×860 render texture, shown through `SubGame/CrtScreen`
  (barrel curvature, scanlines, glass vignette, optional flicker and colour fringing, HDR so the text blooms a little).
  Pages type on at 120 characters a second; a blinking cursor marks where the machine waits.
- **Camera lock:** using a terminal eases the camera onto the screen so the tube fills about 72 % of the view height.
- **Input:** number keys, W/S or arrows and E/Enter/Space; the pad's d-pad, A and B; the mouse picks rows on the glass
  (`Collider.Raycast` into the screen). Escape or B hangs up. Options the player can't take are dimmed and say why
  (`NO ROOM`, `MAXED`).
- **Feedback:** the status line answers (`PAID 0050.00   BALANCE 0550.00` in OK green, refusals in caution amber), a relay
  clunks, the pump runs, and the printer feeds a thermal slip (VT323 ink on paper, rendered once to a texture) that hangs
  from the slot until the next sale, then tears off and drops.

### Helm (`HelmDisplay`, `SonarScope`, annunciator lenses)

- **Dash CRT** (28 × 9, the same tube and shader):
  - *Launch check* in the cradle: fuel against the round trip (caution when short), the plotted course, the hold-to-release
    line with a progress bar while held, and the helm's controls in the current device's glyphs.
  - *Sonar scope* under way: heading-up, range rings, a bearing ring ticked every 10°, lubber line, north mark, the
    sweep with its afterglow, real returns from a three-ray fan (level, 14° and 32° down) against the world and anything
    alive, the plotted ruin as a diamond once in range, and the **course bug**, a solid triangle outside the ring at the
    ruin's bearing. Corners: `HDG`, scope range, `CRS` bearing and distance.
  - *Helm card* when the sonar is switched off (Q): fuel, hull, heading, course and the controls.
  - *Emergency page* with a dry tank at sea: the tow beacon hold.
  - *Helm warnings* (trying to drive while clamped, no course, low fuel for the trip) print on the bottom rows and sound
    the buzzer. They reach the subtitle line only with the Assist HUD on.
- **Annunciator lamps** beside the CRT, each a coloured lens with a Barlow legend and a shape (`build_annunciators.py`):
  CLAMPED (amber ▲: steady in the cradle, 1 Hz while releasing or lowering), CLEAR (green ●: steady when free, 1 Hz in the
  recovery window), HULL (red ■: steady under 50 %, 3 Hz under 25 %), FUEL (amber ▲: steady under 20 % or short for the
  trip, 1 Hz when dry). They warm and cool like filaments and self-test when someone takes the helm.
- The four gauges moved 4 cm outward to make room, and their luminous-paint glow now actually renders (the material had
  silently lost its emission keyword, see FixLog).

### Pause and settings (`PauseView`, `PlateMenu`, `GameSettings`)

- **Real pause in solo play** (`Time.timeScale = 0`, audio paused); in co-op the world keeps running and the plate says so.
- **Settings tabs:** COMFORT (head bob, camera shake, FOV, CRT scanlines, curvature, flicker, chromatic aberration, text
  size), CONTROLS (look sensitivity, invert Y, pad look speed), AUDIO (master, effects, ambience, interface), DISPLAY
  (quality tier), ASSIST (Assist HUD, captions). Values persist in PlayerPrefs (`subgame.*`).
- Keyboard and pad drive every control (W/S move with repeat, A/D adjust, Q/E or LB/RB switch tabs, Enter/A activate,
  Escape/B back); the mouse hovers, clicks and drags.

### Shared

- `FontBuilder` makes dynamic SDF font assets (Unity 6's text generator rejects static ones); `UiFonts` loads them.
- `DeviceGlyphs` tracks the last device used and resolves binding glyphs, including axes (`W/S`, `A/D`, `RT/LT`, `LS`).
- The panel scales with screen height (match 1), so text keeps its size relative to the view at every aspect.

## 5. Fidelity check (C6)

Side-by-side sheets, **before (Phase A) | mockup | Unity**, at the four sizes: `Screenshots/ui_compare/`
(`s1_onfoot.jpg` … `s7_assist.jpg`, `terminal_workshop.jpg`), built by `UIMockups/render_compare.sh` from the bot's
`ui` captures.

| Screen | Match | Deliberate differences |
|---|---|---|
| S1 On foot | Tag style, position beside the object, reticle | — |
| S2 Terminal | Layout, header, options, status and footer rows match the mockup line for line | The mockup's `HAZARD SURCHARGE 4%` line: the economy has no surcharge. Out-of-range amounts read `NO ROOM`. |
| S3 Receipt | Status line, slip text | The slip hangs right of the screen (the printer is on the kiosk's right), not below it. |
| S4 Helm | Dash CRT launch check, lamps, no screen panel | The **gyro repeater** became the scope's bearing ring and course bug (one place to look, no room on the dash); the **key placard** became the CRT's controls rows (glyphs follow the device, a stamped plate can't); the lamps sit between the CRT and the inner gauges (above the outer gauges they were out of the default view). A fourth lamp, FUEL, joined. |
| S5 Pause | Plate, items, hint line | — |
| S6 Settings | Tabs, rows, switches, grooves | — |
| S7 Assist | Strip content and placement | `ALARM` label in front of the alarm text. |

**Legibility at 1280×720** (the UI-003 gate, principle 7: screen text ≥ 16 px at 720p):

| Text | Size at 1080p | At 720p | Gate |
|---|---|---|---|
| Tag label / key | 28 / 24 px | 18.7 / 16 px | pass |
| Subtitle | 28 px | 18.7 px | pass |
| Plate hints | 24 px (was 22) | 16 px | pass |
| Settings rows / values | 26 / 28 px | 17.3 / 18.7 px | pass |
| Plate items / tabs | 34 px | 22.7 px | pass |
| Assist strip | 26 px | 17.3 px | pass |
| Terminal CRT (camera locked) | 44 px rows | 29 px rows, glyphs 18 px tall | pass (≥ 28 px when locked) |
| Dash CRT (seated, world space) | 35 px rows | 23 px rows, glyphs 13–15 px tall | below the screen-text bar; it is an instrument in the world, its states repeat on the lamps and in the Assist strip |

## 6. Validation

The playtest bot drives the real input path (`PlaytestBot`, scenarios `ui`, `helm`, `station`):

- `ui`: key 1 at the pump buys fuel and a receipt hangs from the printer; S then Enter on the pause plate opens SETTINGS;
  Escape steps back and resumes; captures at the four sizes for every screen above, with and without the Assist HUD.
- `helm`: trying to drive while clamped prints the warning on the dash CRT; the launch check shows; CLAMPED is lit and
  CLEAR dark in the cradle; under way the scope shows heading and course, CLEAR lit and CLAMPED dark; with the sonar
  off the dash shows the helm card.
- `station`: every service point's terminal opens, focuses and closes with keyboard and mouse.

The `ui` run found a real bug: the plate menu moved its focus to whatever row sat under a resting mouse whenever the
layout changed, so Enter activated the wrong row (it armed NEW EXPEDITION). Hover now follows actual mouse movement.

## 7. Open items

- **Gamepad on hardware.** Glyphs, navigation and terminal input are implemented for pads and exercised with virtual
  devices only.
- **Figma S4–S7** exist as HTML only (Starter-plan MCP limit).
- **Diver depth gauge.** The old `DIVER DEPTH` readout is gone; the Assist strip shows depth while swimming. A wrist
  gauge raised with a hold key (UIResearch §7) waits for dive gameplay where depth matters (D-29).
- **First-dive label tape on the levers** (UIResearch §7) is not built; the dash CRT shows the controls instead.
- **Pump counter wheels** (UI-007's mechanical meter) are not modelled; the receipt, relay and pump sound carry the sale.
