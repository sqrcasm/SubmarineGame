# Animation gates (generated)

`SubGame.EditorTools.Validation.AnimationValidator`, 2026-10-05 23:42, model `Assets/Art/Characters/Diver/SK_Diver.fbx`, sampled at 120 Hz.
Gates: slide mean < 3 cm/s and p95 < 8 cm/s; loop seam < 1.0 deg and < 30 deg/s; jitter < 1.5 mm RMS; hips jerk < 400 m/s^3 RMS.

| Clip | Len (s) | Loop | Speed (m/s) | Slide mean / p95 (cm/s) | Stance L/R | Cadence (steps/s) | Loop seam (deg, deg/s) | Jitter (mm) | Hips jerk (m/s^3) | Result |
|---|---|---|---|---|---|---|---|---|---|---|
| Death | 2.40 | n | - | - | - | - | - | 0.13 | 8 | PASS |
| Downed | 3.00 | y | - | - | - | - | 0.0, 0 | 0.00 | 0 | PASS |
| Fall | 0.80 | y | - | - | - | - | 0.0, 1 | 0.07 | 2 | PASS |
| Flinch | 0.90 | n | - | - | - | - | - | 2.91 | 121 | FAIL: jitter 2.9 mm |
| Idle | 4.00 | y | - | - | - | - | 0.0, 0 | 0.00 | 0 | PASS |
| Interact | 1.00 | n | - | - | - | - | - | 0.47 | 8 | PASS |
| Jump_Start | 0.30 | n | - | - | - | - | - | 1.69 | 434 | FAIL: jitter 1.7 mm; hips jerk 434 m/s^3 |
| Land | 0.47 | n | - | - | - | - | - | 0.95 | 168 | PASS |
| PickUp | 1.40 | n | - | - | - | - | - | 0.44 | 45 | PASS |
| Run_F | 0.73 | y | 2.92 | 60.6 / 100.8 | 30 % / 29 % | 2.73 | 0.0, 200 | 2.46 | 174 | FAIL: foot slide 60.6/100.8 cm/s; loop velocity seam 200 deg/s; jitter 2.5 mm |
| Sit_Pilot | 4.00 | y | - | - | - | - | 0.0, 164 | 0.00 | 0 | FAIL: loop velocity seam 164 deg/s |
| Swim_Forward | 1.60 | y | - | - | - | - | 0.0, 86 | 0.29 | 17 | FAIL: loop velocity seam 86 deg/s |
| Swim_Idle | 3.00 | y | - | - | - | - | 0.0, 0 | 0.05 | 1 | PASS |
| Walk_B | 1.10 | y | 1.20 | 21.0 / 29.4 | 53 % / 53 % | 1.82 | 0.0, 73 | 0.79 | 53 | FAIL: foot slide 21.0/29.4 cm/s; loop velocity seam 73 deg/s |
| Walk_F | 1.10 | y | 1.20 | 27.3 / 38.9 | 53 % / 53 % | 1.82 | 0.0, 74 | 0.67 | 35 | FAIL: foot slide 27.3/38.9 cm/s; loop velocity seam 74 deg/s |
| Walk_L | 1.00 | y | 0.84 | 14.4 / 17.2 | 55 % / 53 % | 2.00 | 0.0, 33 | 0.41 | 29 | FAIL: foot slide 14.4/17.2 cm/s; loop velocity seam 33 deg/s |
| Walk_R | 1.00 | y | 0.84 | 14.3 / 16.1 | 55 % / 53 % | 2.00 | 0.0, 33 | 0.42 | 29 | FAIL: foot slide 14.3/16.1 cm/s; loop velocity seam 33 deg/s |

## In-game playback (controller speeds vs clip speeds)

| Movement | Game speed (m/s) | Clip | Clip speed (m/s) | Playback rate | Cadence in game (steps/s) | Natural cadence for that speed |
|---|---|---|---|---|---|---|
| Walk forward | 1.60 | Walk_F | 1.20 | 1.33x | 2.42 | 2.04 |
| Walk backward | 1.04 | Walk_B | 1.20 | 0.87x | 1.58 | 1.68 |
| Strafe | 1.28 | Walk_L | 0.84 | 1.52x | 3.05 | 1.84 |
| Sprint | 3.20 | Run_F | 2.92 | 1.10x | 2.99 | 2.63 |

