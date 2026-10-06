# Animation gates (generated)

`SubGame.EditorTools.Validation.AnimationValidator`, 2026-10-06 17:54, model `Assets/Art/Characters/DiverHD/SK_DiverHD.fbx`, sampled at 120 Hz.
Gates: slide mean < 3 cm/s and p95 < 8 cm/s (at the clip keys); loop seam < 1.0 deg and a velocity kink < 30 deg/s beyond the clip's own neighbouring steps; jitter: joint-rotation power above 10 Hz < 2%; hips jerk < 400 m/s^3 RMS (900 for impact one-shots).

| Clip | Len (s) | Loop | Speed (m/s) | Slide mean / p95 (cm/s) | Stance L/R | Cadence (steps/s) | Loop seam (deg, deg/s) | Jitter (>10 Hz) | Hips jerk (m/s^3) | Result |
|---|---|---|---|---|---|---|---|---|---|---|
| Carry | 2.00 | y | - | - | - | - | 0.0, 1 | 0.0% | 18 | PASS |
| Climb | 0.67 | n | - | - | - | - | - | 0.0% | 299 | PASS |
| Death | 2.40 | n | - | - | - | - | - | 0.1% | 394 | PASS |
| Downed | 2.00 | y | - | - | - | - | 0.0, 0 | 0.0% | 0 | PASS |
| Fall | 2.50 | y | - | - | - | - | 0.0, 0 | 0.0% | 0 | PASS |
| Flinch | 0.33 | n | - | - | - | - | - | 0.6% | 11 | PASS |
| Grip | 0.50 | y | - | - | - | - | 0.0, 0 | 0.0% | 0 | PASS |
| Idle | 2.50 | y | - | - | - | - | 0.0, 0 | 0.0% | 0 | PASS |
| Idle_Gauge | 4.00 | n | - | - | - | - | - | 0.0% | 1 | PASS |
| Idle_Look | 4.50 | n | - | - | - | - | - | 0.0% | 1 | PASS |
| Interact | 2.00 | n | - | - | - | - | - | 0.0% | 1 | PASS |
| Interact_Heavy | 1.37 | n | - | - | - | - | - | 0.0% | 13 | PASS |
| Jump_Start | 0.45 | n | - | - | - | - | - | 0.1% | 348 | PASS |
| Knockback | 0.83 | n | - | - | - | - | - | 0.2% | 679 | PASS |
| Land | 0.60 | n | - | - | - | - | - | 0.0% | 544 | PASS |
| PickUp | 0.83 | n | - | - | - | - | - | 0.0% | 11 | PASS |
| Revive | 1.53 | n | - | - | - | - | - | 0.0% | 45 | PASS |
| Sit_Enter | 1.30 | n | - | - | - | - | - | 0.0% | 31 | PASS |
| Sit_Exit | 1.03 | n | - | - | - | - | - | 0.0% | 40 | PASS |
| Sit_Idle | 1.67 | y | - | - | - | - | 0.0, 0 | 0.0% | 0 | PASS |
| Swim_F | 1.90 | y | - | - | - | - | 0.0, 2 | 0.0% | 2 | PASS |
| Swim_Idle | 3.33 | y | - | - | - | - | 0.0, 2 | 0.0% | 0 | PASS |
| Trot_F | 0.75 | y | 2.00 | 0.3 / 1.0 | 45 % / 45 % | 2.67 | 0.0, 13 | 0.0% | 230 | PASS |
| Turn_L90 | 1.00 | n | - | - | - | - | - | 0.0% | 13 | PASS |
| Turn_R90 | 1.00 | n | - | - | - | - | - | 0.0% | 27 | PASS |
| Walk_B | 1.40 | y | 0.93 | 0.4 / 1.1 | 65 % / 64 % | 1.43 | 0.0, 7 | 0.0% | 15 | PASS |
| Walk_BL | 1.40 | y | 0.93 | 0.4 / 1.3 | 65 % / 64 % | 1.43 | 0.0, 7 | 0.0% | 18 | PASS |
| Walk_BR | 1.40 | y | 0.93 | 0.4 / 1.2 | 65 % / 64 % | 1.43 | 0.0, 0 | 0.0% | 15 | PASS |
| Walk_F | 1.20 | y | 1.08 | 0.4 / 1.3 | 63 % / 62 % | 1.67 | 0.0, 0 | 0.0% | 23 | PASS |
| Walk_FL | 1.20 | y | 1.08 | 0.5 / 1.3 | 63 % / 62 % | 1.67 | 0.0, 6 | 0.0% | 24 | PASS |
| Walk_FR | 1.20 | y | 1.08 | 0.4 / 1.3 | 63 % / 62 % | 1.67 | 0.0, 0 | 0.0% | 26 | PASS |
| Walk_L | 0.90 | y | 0.45 | 0.1 / 1.1 | 66 % / 66 % | 2.22 | 0.0, 2 | 0.1% | 12 | PASS |
| Walk_R | 0.90 | y | 0.45 | 0.1 / 0.2 | 66 % / 66 % | 2.22 | 0.0, 0 | 0.1% | 12 | PASS |

## In-game playback (controller speeds vs clip speeds)

| Movement | Game speed (m/s) | Clip | Clip speed (m/s) | Playback rate | Cadence in game (steps/s) | Natural cadence for that speed |
|---|---|---|---|---|---|---|
| Walk forward | 1.08 | Walk_F | 1.08 | 1.00x | 1.66 | 1.71 |
| Walk backward | 0.93 | Walk_B | 0.93 | 1.00x | 1.43 | 1.60 |
| Side step | 0.45 | Walk_L | 0.45 | 1.01x | 2.24 | 1.16 |
| Diagonal forward | 1.08 | Walk_FL | 1.08 | 1.00x | 1.66 | 1.71 |
| Diagonal back | 0.93 | Walk_BL | 0.93 | 1.00x | 1.43 | 1.60 |
| Sprint (trot) | 2.00 | Trot_F | 2.00 | 1.00x | 2.67 | 2.50 |

