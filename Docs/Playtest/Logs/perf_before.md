Device: NVIDIA GeForce RTX 4070 SUPER (Direct3D12, 11997 MB), CPU: Intel(R) Core(TM) i7-14700F
Resolution: 1920x1080, Unity 6000.5.9f1, development build

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.29 / 1.64 | 1.10 | 0.53 | 0.50 | 60 | 823 (819 / 0 / 3) | 0 | 143,206 | 181 |
| Low | Dock (sub + services) | 1.37 / 1.78 | 1.06 | 0.51 | 0.67 | 47 | 550 (546 / 0 / 3) | 0 | 109,318 | 189 |
| Low | Sub interior (mid deck) | 1.27 / 1.69 | 0.98 | 0.49 | 0.65 | 49 | 434 (430 / 0 / 3) | 0 | 87,996 | 177 |
| Low | Open water under station | 1.29 / 1.48 | 1.18 | 0.53 | 0.41 | 83 | 931 (926 / 0 / 4) | 0 | 166,315 | 180 |
| Medium | Hangar overview | 1.30 / 1.58 | 1.06 | 0.49 | 0.71 | 59 | 829 (824 / 0 / 4) | 0 | 149,905 | 181 |
| Medium | Dock (sub + services) | 1.33 / 1.69 | 1.01 | 0.48 | 0.78 | 45 | 551 (547 / 0 / 3) | 0 | 110,565 | 185 |
| Medium | Sub interior (mid deck) | 1.31 / 1.73 | 0.99 | 0.48 | 0.72 | 47 | 440 (436 / 0 / 3) | 0 | 95,479 | 182 |
| Medium | Open water under station | 1.40 / 1.71 | 1.29 | 0.54 | 0.43 | 80 | 931 (926 / 0 / 4) | 0 | 166,631 | 192 |
| High | Hangar overview | 1.73 / 2.23 | 1.26 | 0.65 | 1.20 | 80 | 1,626 (1,620 / 0 / 5) | 0 | 300,206 | 231 |
| High | Dock (sub + services) | 1.67 / 2.14 | 1.09 | 0.62 | 1.31 | 62 | 1,084 (1,079 / 0 / 5) | 0 | 218,209 | 224 |
| High | Sub interior (mid deck) | 1.71 / 2.13 | 1.09 | 0.62 | 1.41 | 61 | 852 (847 / 0 / 4) | 0 | 194,865 | 227 |
| High | Open water under station | 1.57 / 1.95 | 1.34 | 0.65 | 0.80 | 99 | 1,799 (1,793 / 0 / 5) | 0 | 328,143 | 212 |
