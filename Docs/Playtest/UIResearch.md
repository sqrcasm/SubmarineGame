# UI Research: Diegetic UI for a Submarine Salvage Horror Game

## 1. Purpose and scope

This document benchmarks 23 shipped games to guide the replacement of our UI Toolkit overlay (`HudView`, `TerminalView`, `Toast`, `SubGame.uss`) with a diegetic UI that fits the "Brass & Abyss" style guide. It covers the HUD, prompts, danger and resource signals, shops, type, color, motion and audio, and ends with testable rules and verified free fonts. Terms follow Fagerholt and Lorentzon (diegetic, non-diegetic, spatial, meta). Claims that no visited source confirmed are marked **(unverified)**.

## 2. Games studied and why

| Game | Category | Why it matters for us |
|---|---|---|
| Dead Space (2008/2023) | Diegetic horror | Stats live on the suit and tools, and menus run in real time |
| Alien: Isolation | Diegetic horror | Lo-fi period tech, a tracker you must raise, saving that is risky |
| Resident Evil 2/4 remakes | Survival horror | No health bar, inventory pressure, a map that keeps the books |
| The Last of Us Part I/II | Survival | Sparse HUD, physical workbenches, deep accessibility |
| Metro Exodus | Diegetic survival | The watch, mask, map and backpack are the interface |
| Silent Hill 2 (2024) | Psychological horror | A UI-off mode, and radio static as a danger sense |
| BioShock | Art-directed horror | Shops are machines in the world |
| Subnautica / Below Zero | Underwater survival | Our medium, and fear of depth |
| Death Stranding | Restrained exploration | A physical danger sensor, and a lesson about small text |
| Red Dead Redemption 2 | Restrained open world | HUD tiers, a catalogue as the shop, two-timescale meters |
| God of War (2018)/Ragnarök | Restrained action | A message queue, font scaling, a warning about menu bloat |
| Control | Art-directed | One type system for both the world and the UI |
| Returnal | Art-directed | Hierarchy centered on the reticle, layered low-health cues |
| Hitman: World of Assassination | Art-directed | Restraint, and guidance that can be removed |
| Deus Ex: Mankind Divided | Art-directed | A HUD that fades when unused |
| Cyberpunk 2077 | Art-directed | Screens in the world, and glitch effects against legibility |
| Elden Ring | Restraint | A HUD that hides itself, and light as guidance |
| Iron Lung | Indie submarine horror | Our closest analog: only instruments and photos |
| Barotrauma | Indie co-op submarine | Ship systems run from crew stations |
| Signalis | Indie survival horror | Retro computer menus, and a tight inventory |
| Lethal Company | Indie co-op horror | A bleak quota, and a typed terminal |
| Dredge | Indie maritime horror | A panic signal, and damage shown on the boat |
| Papers, Please | Indie paperwork | The desk, stamps and ledger, a model for our receipts |

## 3. Per-game findings

### Dead Space (2008) and Dead Space (2023)
- **Diegesis is near-total.** Health glows along the suit's spine, stasis sits on the back and ammo shows on the weapon.
- The inventory, map, logs and store are holograms, and opening them never pauses the game.
- Wayfinding is on demand: a button projects a guide line along the floor.
- Lead UI designer Dino Ignacio's mantra, borrowed from Dieter Rams, was simplify and hide: everything stays one input away.
- His GDC 2013 goal was to "remove a wall of safety between the player and the game", so saves and the bench became objects in the world.
- The 2023 remake flattened the 3D map to 2D for clarity. We copy the placement, not the cyan holograms.
- Sources: [Game Developer (GDC talk)](https://www.gamedeveloper.com/design/video-designing-i-dead-space-i-s-immersive-user-interface), [Kill Screen](https://www.killscreen.com/how-dead-space-3-pulled-dieter-rams-and-instagram/), [Gizmodo](https://gizmodo.com/dead-space-2023-remake-motive-ea-1850044901), [MP1st](https://mp1st.com/news/dead-space-remake-map-to-be-in-2d-instead-of-3d-to-improve-clarity-says-motive)

### Alien: Isolation
- **Diegesis is high, under one rule:** nothing that couldn't have existed on the 1979 film set (art lead Jude Bond).
- Screen content was recorded to VHS, replayed on CRTs and recaptured, so the degradation is real, not a filter.
- The motion tracker fills your hands, and depth of field blurs either the tracker or the room.
- On PS4 the light bar pulsed with each ping and pulsed faster as the Alien closed in.
- Saving means a keycard at a wall station and several seconds of exposure. The team said auto-saves kill tension.
- Sources: [HUDS+GUIS](https://hudsandguis.com/home/2014/06/04/alien-isolation), [PlayStation Blog](https://blog.playstation.com/2014/03/26/first-look-behind-the-terror-of-alien-isolation/), [Xbox Wire](https://news.xbox.com/en-us/?p=11775), [Eurogamer preview (Military.com)](https://www.military.com/off-duty/games/2014/10/03/alien-isolation-preview-eurogamer-2014.html)

### Resident Evil 2 and 4 (remakes)
- **Diegesis is high, by omission.** There is no health bar in play: RE2 shows condition as an ECG trace in the inventory.
- RE2 has eight slots plus hip pouches, so capacity is the pressure.
- The map fills itself in, showing rooms red while items remain and blue once cleared.
- Saving uses typewriters. Hardcore mode brings back ink ribbons, so saves become a resource.
- RE4's attaché case is a rotate-and-pack grid that plays as a small puzzle.
- RE4's yellow paint on interactables was criticized. The proposed fix was marks native to the setting, like the merchant's purple torches.
- Sources: [Wikipedia](https://en.wikipedia.org/wiki/Resident_Evil_2_(2019_video_game)), [Game Informer](https://www.gameinformer.com/index.php/e3-2018/2018/06/13/list-2-details-that-could-make-resident-evil-2-the-perfect-remake), [Gfinity](https://www.gfinityesports.com/guides/resident-evil-4-remake-inventory-system), [Dread Central](https://www.dreadcentral.com/editorials/492159/why-does-resident-evil-4-remake-have-yellow-paint/)

### The Last of Us Part I and II
- **Diegesis is low, but the HUD is sparse.** Alexandria Neonakis, Naughty Dog's first dedicated UI designer, worked by wireframe, test and iterate: get the feel right before dressing it.
- Upgrades moved from menus onto physical workbenches, and weapon swaps became direct inputs.
- Part II offers HUD scale, darker backing plates, color choices, a high-contrast render mode and a magnifier.
- Traversal and combat have audio and vibration cues, and Part I conveys dialogue through DualSense haptics.
- The pattern underneath: every visual cue gets a second channel (Matthew Gallant).
- Sources: [Kotaku](https://kotaku.com/how-we-made-the-last-of-uss-interface-work-so-well-1571841317), [Naughty Dog](https://naughtydog.com/blog/THE_LAST_OF_US_PART_II_ACCESSIBILITY_FEATURES_DETAILED), [gangles.ca](https://gangles.ca/2022/09/06/accessibility-tlou1/)

### Metro Exodus
- **Diegesis is near-total:** gear carries the information.
- The wristwatch shows how much filter time remains.
- The mask glass gets grimy and cracks. You wipe it and patch it with duct tape.
- The flashlight flickers when its battery runs low.
- The map is a physical map in a binder held in Artyom's hands, and crafting happens at the opened backpack.
- Metro 2033 is the textbook case of a fully diegetic UI. Each check is an animated gesture, which makes it a tension beat.
- Sources: [Wikipedia](https://en.wikipedia.org/wiki/Metro_Exodus), [Game Developer (UI taxonomy)](https://www.gamedeveloper.com/design/user-interface-design-in-video-games)

### Silent Hill 2 (2024)
- **Diegesis is high,** and the UI can be switched off entirely.
- Without UI, guidance comes from visuals, sound and James glancing at important spots.
- Wounds show in his animation and facial expression.
- Navigation uses the in-game map, not on-screen markers.
- The radio hisses near enemies but gives no direction, and it sometimes stays silent on purpose.
- An optional 90s filter adds grain, color correction and screen adjustments.
- Sources: [Gameranx](https://gameranx.com/updates/id/507475/article/silent-hill-2-team-confirms-players-can-toggle-ui-showcases-new-90s-filter/), [80.lv](https://80.lv/articles/silent-hill-2-remake-s-devs-made-its-visuals-more-old-school/), [MP1st review](https://mp1st.com/news/silent-hill-2-remake-review-into-the-fog)

### BioShock
- **Diegesis is mixed:** the HUD is non-diegetic, but every service is a machine in the world.
- Vending machines sell ammo, health and EVE, and hacking them lowers prices.
- Plasmid swaps and weapon upgrades happen at physical stations.
- Hacking is a timed pipe-routing puzzle, and failure costs health or trips an alarm.
- The research camera turns observation into damage bonuses.
- Art Deco runs throughout, and faded opulence against decay tells the story. The machines are voiced (unverified).
- Sources: [Wikipedia](https://en.wikipedia.org/wiki/BioShock), [SuperJump](https://www.superjumpmagazine.com/what-does-it-mean-when-a-game-uses-art-deco/)

### Subnautica and Below Zero
- **Diegesis is low to mixed:** screen-space meters plus an in-fiction PDA.
- Charlie Cleveland's GDC 2019 pillars were exploration and the unknown. He kept tooltips cryptic and used radio signals instead of quest markers.
- The game targets specific fears: deep water, giant shapes, wrecks, drop-offs, darkness and running out of oxygen (Charlie Huston).
- The HUD has ring meters, a compass strip and vehicle readouts, and a PDA voice warns about oxygen and crush depth (unverified).
- Below Zero added a voiced lead and a body-heat meter. Critics split on the talking.
- Sources: [GDC Vault](https://gdcvault.com/play/1025745/The-Design-of-Subnautica), [Game Developer](https://gamedeveloper.com/design/video-inside-the-design-of-i-subnautica-i-), [PlayStation Blog](https://blog.playstation.com/2018/11/20/terror-in-the-deep-sea-of-subnautica/), [Wikipedia (Below Zero)](https://en.wikipedia.org/wiki/Subnautica:_Below_Zero)

### Death Stranding
- **Diegesis is mixed:** one diegetic sensor plus dense menus (Interface In Game catalogs 60+ screens).
- The Odradek on Sam's shoulder turns toward nearby BTs and goes frantic as they close in. A scan briefly outlines them.
- The terrain scan marks treacherous ground in red, on demand.
- Cargo condition and weight are the core resources.
- Type is SST for text and a VCR-like monospace for numbers, on a soft blue scheme with minimal animation.
- The launch text was too small, and a patch added text-size options.
- Sources: [Shacknews](https://www.shacknews.com/article/114845/how-to-use-the-odradek-in-death-stranding), [Engadget](https://www.engadget.com/2019-12-06-death-stranding-update-text-size-vehicles-odradek.html), [Fonts In Use](https://fontsinuse.com/uses/67648/death-stranding-video-game), [Wikipedia](https://en.wikipedia.org/wiki/Death_Stranding)

### Red Dead Redemption 2
- **The player sets the diegesis level:** the d-pad switches the HUD between off, minimal and default, and the cinematic camera hides it.
- Each stat orb has an inner core (a slow reserve) and an outer ring (a fast pool), so one icon shows two timescales.
- Cores drain over about 90 minutes and refill with food and rest.
- Radar colors separate story (yellow) from ambient events (white).
- Shops are an illustrated period catalogue.
- Sources: [MP1st](https://mp1st.com/news/red-dead-redemption-2-hud-customizable-interesting-factoids), [RDR2.org](https://www.rdr2.org/guides/red-dead-redemption-2-cores-guide/)

### God of War (2018) and Ragnarök
- **Diegesis is low, and the screen is mostly empty.** Ragnarök has two HUD clusters, and every other message goes through one queue so nothing stacks (Zach Bohn).
- Slots and vendor categories stay hidden until something fills them.
- Berserker is used for headers and Gill Sans for body text. Text scales up to XX-Large, in smaller steps at the large end.
- There are 80+ tutorials, held to one or two steps during play, and 70+ accessibility features.
- The 2018 gear menus were criticized as stat clutter that clashed with the cinematic tone.
- Sources: [80.lv](https://80.lv/articles/a-deep-dive-into-god-of-war-ragnar-k-s-user-interface), [GDC Vault](https://www.gdcvault.com/play/1029143/-God-of-War-Ragnarok), [Tampere PlayLab](https://blogs.tuni.fi/playlab/features/menu-madness-in-god-of-war/)

### Control
- **Diegesis is mixed:** the HUD speaks the building's graphic language.
- Basic Commercial (Akzidenz) is used for files and HUD text, Interstate for wayfinding and objectives, and Avant Garde for area titles.
- Bold area cards fade within seconds. Banal official type makes the strange feel creepier.
- Architecture and landmark anchors guide the player instead of markers (Mikael Kasurinen).
- Brutalism was chosen partly because its clean lines stay readable in chaos (Brooke Maggs).
- Sources: [Fonts In Use](https://fontsinuse.com/uses/48689/control-video-game), [Kotaku](https://kotaku.com/the-fonts-in-control-make-its-world-feel-way-creepier-1837714580), [Game Developer](https://gamedeveloper.com/design/exploring-the-world-driven-game-design-of-i-control-i-)

### Returnal
- **Diegesis is mixed, ranked by gaze** (Johannes Koski): critical information at the reticle, guidance diegetic, extras at the periphery.
- The teal comes from monochrome CRT monitors. The style is functional, with minimal effects and no gradients.
- Low health stacks cues: cracked visor glass, glitch, vignette, flashing icons, warning lights in the world, haptics and audio.
- A charge-up sound comes with a haptic pulse, and risky items pulse like a heartbeat.
- Players can change text size, color and backing opacity, and choose from three color-blind palettes.
- Sources: [PlayStation Blog](https://blog.playstation.com/?p=348960), [Interface In Game](https://interfaceingame.com/games/returnal/)

### Hitman: World of Assassination
- **Diegesis is low; restraint is the style.** It uses Neue Haas Grotesk, Noto Sans for numerals, and sparse layouts.
- Guidance was added late, after testers found Paris overwhelming, and it left the sandbox unchanged.
- HUD content and prompt size are adjustable.
- After player requests, camera cones moved behind Instinct mode: information on demand.
- The lesson is guidance as layers players can remove.
- Sources: [Fonts In Use](https://fontsinuse.com/uses/64463/hitman-world-of-assassination-video-game), [GDC Vault](https://gdcvault.com/play/1023849/Level-Design-in-HITMAN-Guiding), [Family Gaming Database](https://www.familygamingdatabase.com/accessibility/Hitman), [Hitman Forum](https://www.hitmanforum.com/t/npc-icons-full-minimal-or-off/6045)

### Deus Ex: Mankind Divided
- **Diegesis is mixed:** overlays are framed as Jensen's augmented vision (unverified for this game).
- Eidos promised more UI customization than Human Revolution, for both gameplay and aesthetics.
- Health and ammo can fade when unused, and there is a HUD scale slider (unverified).
- Interface In Game catalogs 28 screen types, including smart vision, hacking and augmentation trees, which shows how heavy the modal UI is.
- Take the fade-when-unused behavior. Reject the dense augmentation menus.
- Sources: [DSOGaming](https://www.dsogaming.com/news/deus-ex-mankind-divided-new-details-unveiled-new-game-mode-confirmed/), [Interface In Game](https://interfaceingame.com/games/deus-ex-mankind-divided/)

### Cyberpunk 2077
- **Diegesis is mixed and strongest in the world:** Night City runs thousands of independent UI instances (ads, screens, terminals).
- The HUD is off-red, low-fi, mostly monochrome and text-heavy, with thick square type and glitch animation. Upgrade screens are beige.
- Update 2.1 added larger text and HUD, plus toggles that remove chromatic aberration, decorative HUD elements and lens distortion.
- The lesson: screens in the world are the best part, and glitch effects never touch critical text.
- Ship the style toggles from day one.
- Sources: [GDC Vault](https://gdcvault.com/play/1034160/User-Interface-in-Cyberpunk-2077), [HUDS+GUIS](https://www.hudsandguis.com/home/2019/cyberpunk-2077), [CD Projekt Red](https://www.cyberpunk.net/en/news/49591/update-2-1-accessibility-features)

### Elden Ring
- **Diegesis is low, but the HUD is minimal:** bars and equipped items in the corners.
- In Auto mode the HUD hides everything except the compass, and a button reveals it.
- There is no quest log and no markers. Light from sites of grace points the way, and the map can't be opened in combat.
- Critics call the icons and status effects opaque until you read their descriptions.
- Restraint suits world information, but critical states must explain themselves.
- Sources: [Bandai Namco](https://en.bandainamcoent.eu/elden-ring/news/elden-ring-starter-guide-tips-know-playing-the-game), [Kotaku](https://kotaku.com/elden-ring-ui-ux-user-experience-interface-fromsoftware-1848637410)

### Iron Lung
- **Diegesis is total:** the hatch is welded, the viewport is plated over and the comms are dead.
- A minimal readout shows heading and position, and the player sets coordinates with arrow buttons.
- The only view outside is a grainy photo, taken by walking to a camera station at the back of the cabin.
- Proximity lights blink, and creaks, malfunctions and limited oxygen carry the dread.
- David Szymanski built it in Unity. It is our closest analog: instruments, sound and doubt.
- Sources: [Wikipedia](https://en.wikipedia.org/wiki/Iron_Lung_(video_game)), [itch.io](https://ironlungdev.itch.io/ironlung), [Dread Central](https://www.dreadcentral.com/reviews/486480/ultra-indie-spotlight-sunday-iron-lung/)

### Barotrauma
- **Diegesis is high, through stations:** navigation and sonar, reactor, engines, pumps and wiring. Crews have to talk.
- The 2020 update overhauled the UI, and the cursor now changes with what it targets.
- A thesis commissioned by FakeFish (Anh Le, 2019) tested usability before any styling was applied.
- The status monitor colors flooding and hull breaches, and active sonar reveals more but draws attention (unverified).
- The lesson: split readouts across stations so co-op crews have to call them out.
- Sources: [Steam](https://store.steampowered.com/app/602960/Barotrauma/), [Theseus](https://www.theseus.fi/handle/10024/167288), [GamingOnLinux](https://www.gamingonlinux.com/2020/03/co-op-submarine-sim-barotrauma-has-a-massive-quality-of-life-update-out-now/page=1)

### Signalis
- **Diegesis is mixed:** the menus are styled as retro sci-fi computers, in the vein of the film *Alien*.
- Six inventory slots keep players uncomfortable, though testers overstuffed them anyway (Yuri Stern).
- Items can be examined and rotated, and the first-person panels have dials and controls.
- rose-engine blends classic survival horror with dark sci-fi anime and retro pixel art.
- Health shows only in the inventory, and saving happens at fixed stations (unverified).
- Sources: [Vice](https://www.vice.com/en/article/signalis-game-rose-engine-interview), [Destructoid](https://www.destructoid.com/signalis-preview-tribeca-summer-2021/), [Gamecity Hamburg](https://gamecity-hamburg.de/news/three-questions-to-rose-engine-makers-of-the-breakout-sci-fi-horror-hit-signalis)

### Lethal Company
- **Diegesis is mixed.** If the crew misses the Company's profit quota, they are ejected into space.
- The ship terminal is a command line (`moons`, `store`, `bestiary`, `scan`, `view monitor`). Purchases are typed in and confirmed.
- The terminal also opens doors, disables traps and shows crew positions, so a player on the ship can guide the others.
- All UI uses 3270font (after the IBM 3270 terminal), which is pixelated during play.
- Players have four item slots, and two-handed scrap blocks ladders.
- Sources: [Wikipedia](https://en.wikipedia.org/wiki/Lethal_Company), [Fonts In Use](https://fontsinuse.com/uses/68901/lethal-company-video-game), [GameRevolution](https://www.gamerevolution.com/guides/958910-lethal-company-computer-commands-list-terminal)

### Dredge
- **Diegesis is mixed:** one non-diegetic icon, and the boat shows its own wounds.
- Panic is an eye icon that opens wider, turns red and twitches as darkness builds at night. Light and rest lower it.
- High panic distorts the image and spawns mirages of islands and ships.
- The hull has 3 to 6 hit points depending on tier. Damage shows on the boat as fire, smoke, holes and dents.
- The cargo grid and day/night cycle date from the first prototype. The vehicle is the health bar.
- Sources: [Game Developer](https://www.gamedeveloper.com/design/creating-the-creepy-salty-world-of-dredge), [Dredge wiki: Panic](https://dredge.wiki.gg/wiki/Panic), [Dredge wiki: Boat](https://dredge.wiki.gg/wiki/Boat)

### Papers, Please
- **Diegesis is total:** the screen is a desk. A clacking shutter opens each day, and the stamps land hard.
- Muted colors and low resolution express the bleakness. Stamp and key sounds stand in for music (Lucas Pope).
- The end-of-day ledger is a few lines and dots, left vague so players project onto it.
- Documents are clear. Difficulty comes from their volume and the limited desk space.
- Pope's rule is to make the player do a thing rather than tell them about it.
- Sources: [Game Developer](https://www.gamedeveloper.com/design/designing-the-bleak-genius-of-i-papers-please-i-), [Game Developer (IGF)](https://gamedeveloper.com/design/road-to-the-igf-lucas-pope-s-i-papers-please-i-), [Mechanics of Magic](https://mechanicsofmagic.com/2021/06/05/design-details-in-papers-please/), [Reason](https://reason.com/2013/09/26/papers-please-politics-in-games-and-the/)

## 4. Comparison table

Values marked † come from memory or are approximate (unverified). Every other cell summarizes the bullets in section 3.

| Game | Diegesis | Always-on HUD (default) † | Prompt style † | Danger | Resources | Type character | Shop / terminal | Motion / audio / haptics |
|---|---|---|---|---|---|---|---|---|
| Dead Space | Near-total | 0 | Glyph at object | Spine bar drains | Ammo on gun, stasis on back | Clean sci-fi sans † | Store, bench in world | Real-time holo menus |
| Alien: Isolation | High | ~2 | Small glyph | Tracker ping, light bar | Scavenged crafting † | 1979 lo-fi screens | Keycard save stations | VHS/CRT grain, ping |
| RE2 / RE4 | High | 0 | Glyph at item | ECG in menu, limp † | Slots, packing grid | Plain sans † | Typewriters, merchant | Case packing |
| TLOU I / II | Low, contextual | 0–1 | Glyph at object | Audio and haptic cues | Contextual † | Quiet sans † | Workbenches | Dialogue haptics |
| Metro Exodus | Near-total | 0 | Minimal | Mask cracks | Watch timer, torch flicker | Hand-drawn map | Backpack bench | Wipe/tape animations |
| Silent Hill 2 | High (can be total) | 0 | Near-item cue | Radio static, wounded animation | In menu | Period print † | None | Static, 90s filter |
| BioShock | Mixed | ~4 | Center text | Bars, sound | Bars, money | Art Deco | Hackable vending | Machine voices † |
| Subnautica | Low–mixed | ~5 | Center text | PDA voice † | Ring meters † | Clean tech sans † | Fabricator menu † | Voice alerts † |
| Death Stranding | Mixed | 1–2 | Glyph | Odradek spins, scan | Cargo %, weight | SST plus VCR mono | Delivery terminals | Minimal animation |
| RDR2 | Player-tiered | ~6 | List at bottom-right | Ring/core drain | Cores plus rings | Period serif † | Illustrated catalogue | Cinematic mode |
| God of War | Low | 2 clusters | Glyph | Bars | Hidden until owned | Berserker plus Gill Sans | Vendor menus | Queued messages |
| Control | Mixed | ~3 | Glyph | Screen effects † | Bars | Swiss grotesk, Interstate | Control-point menus | Area title cards |
| Returnal | Mixed | ~6 | Glyph | Visor cracks, lamps, haptics | Integrity bar † | Tech sans | Fabricators † | Heartbeat haptics |
| Hitman WoA | Low | ~4 | Verb at object | Suspicion † | Item slot | Neue Haas Grotesk | None | Sparse |
| Deus Ex: MD | Mixed (aug vision) | ~5 | Highlight plus verb † | Aug alerts † | Fade when unused † | Tech sans † | Vendor menus † | Glitch † |
| Cyberpunk 2077 | Mixed | ~7 | List by reticle | Red, glitch | Bars | Thick, square | World screens | Glitch (toggleable) |
| Elden Ring | Low | ~6 (Auto: 1) | Bottom text box | Boss bar | Bars, flasks | Serif † | Merchant menus | Restrained |
| Iron Lung | Total | 0 | None (cursor on panel) | Lights, creaks | Oxygen † | Utilitarian † | None | Sound-led |
| Barotrauma | High (stations) | ~3 | Cursor change | Monitors, alarms † | Per-system monitors | Pixel sans † | Outpost stores † | Crew radio |
| Signalis | Mixed | 0 † | Glyph | Audio † | 6 slots | Retro sci-fi | Save stations † | CRT glitch † |
| Lethal Company | Mixed | ~3 | Center text † | Scanner, sounds | Quota, 4 slots | IBM 3270 mono | Typed command store | Pixelated UI |
| Dredge | Mixed | ~2 | Glyph at spot † | Panic eye, mirages | Hull damage shown on boat | Storybook serif † | Dock shops | Eye twitch |
| Papers, Please | Total (desk) | n/a | Direct manipulation | Citations, ledger † | Money ledger | Low-res bureaucratic | The desk itself | Stamp, shutter |

## 5. Common patterns shared by the best ones

1. **Information has a place.** It sits on a body part, a tool or a station: Dead Space's spine, Metro's watch, Iron Lung's panel, Barotrauma's terminals.
2. **Reading costs something.** The tracker blurs the room, menus don't pause, and the map takes your hands. Checking becomes a tension beat.
3. **Lean by default.** Examples: Elden Ring's Auto mode, RDR2's tiers, God of War's hidden slots, Deus Ex's fade-when-unused.
4. **Danger arrives on several channels.** Returnal stacks glass, light, haptics and sound. Alien adds the light bar, Silent Hill 2 the radio, Dredge its mirages.
5. **Sensors are imperfect on purpose:** a radio with no direction, grainy photos, a scan that lasts only a moment.
6. **The world and the UI share one identity:** Control's type, Alien's 1979 rule, BioShock's Deco, Lethal Company's terminal font.
7. **Commerce is a ritual with objects:** vending machines, catalogues, torches, stamps, typed orders.
8. **Accessibility runs in parallel.** TLOU, God of War, Returnal and Cyberpunk 2.1 add scale, contrast, second channels and style toggles without diluting the default experience.

## 6. Mistakes and clichés they avoid (and we must too)

- **Decoration on critical text.** Cyberpunk had to add toggles for chromatic aberration, lens distortion and decorative HUD elements.
- **Tiny type.** Death Stranding had to patch in text-size options.
- **Universal highlight paint.** RE4's yellow paint drew criticism. Use marks native to the setting.
- **RPG stat menus in a tense game.** God of War (2018) is the example.
- **Cryptic critical icons.** Elden Ring is the example. Cryptic works for lore (Subnautica), never for hull, air or fuel.
- **Spectacle maps.** Dead Space's 3D map had to become 2D.
- **Pauses that release tension.** The Alien team rejected auto-saves.
- **Color as the only signal.** XAG 102 warns against it, and red against green is the classic failure.
- **Permanent money counters.** Our `CREW FUNDS` corner is one.
- **The AI-template look.** That means rounded glass cards, gradients, neon cyan holo lines, hexagons, emoji icons, Inter or Roboto everywhere, marketing copy, and glitch effects with no in-world cause. Dead Space's and Cyberpunk's cyan works in their fictions, but in ours it reads as a template.

## 7. Applying this to a submarine salvage horror game

| Current overlay | Diegetic replacement | Borrowed from |
|---|---|---|
| Sub panel (`DEPTH`, `SPEED`, `FUEL`, `HULL`) | Helm dash: a 0–300 m depth gauge (red past 250 m), an engine telegraph with a bell and a speed log, a fuel gauge with a sight glass and a reserve lamp, and a hull-stress gauge. A lean-in key brings the instruments closer. | Iron Lung, Dead Space |
| Helm key hints | A stamped brass placard at the helm, plus label tape on the levers during the first dive | Control signage |
| `COURSE` arrow | A gyrocompass repeater with a course bug set at the chart table. An active ping returns the ruin's bearing. | Dead Space, Elden Ring |
| `DIVER DEPTH` | Wrist depth and air gauges, raised with a hold key. The faceplate fogs and cracks. | Metro Exodus |
| `HANDS 0/2` | Items held in the first-person hands. Full hands block ladders and hatch wheels. | Lethal Company |
| `CREW FUNDS` | Funds show only on terminals, receipts and a mechanical counter in the station office | Papers, Please |
| Toasts | Feedback comes from the device that acted (printer, lamp, relay clunk). Crew messages arrive on a teleprinter strip. | Papers, Please, Alien |
| `E` prompt | A label-tape tag at the object reading VERB plus the key, shown only when in reach | Dead Space, Hitman |
| Modal terminals | CRT terminals with physical keys. The camera locks to the screen, and VT323 types on at 80 columns. Every transaction prints a thermal receipt the player can keep or pin up aboard. | Alien, Lethal Company |
| Fuel pump, salvage exchange | Counter wheels on the pump. A clerk's shutter, a weighing-scale dial and a payout slip delivered by pneumatic tube. | Papers, Please |
| Supply locker, workshop | A wire-mesh vending wall with stamped price plates. Installed upgrades appear on the sub's model. | BioShock, Dredge |
| Expedition board | A pinboard of route cards with depth ratings. The player accepts a route by stamping its card. | Papers, Please |
| Hull damage | Annunciator lamps (CAUTION and DANGER), a bell whose rhythm tracks severity, cracks in the dome, leaks at seams, red emergency strips, shivering needles | Returnal, Dredge |
| Monster proximity | A hydrophone hiss that rises as monsters close in, with no direction and some deliberate silences. An active ping paints a sonar scope whose image fades slowly. | Silent Hill 2, Death Stranding |
| Pause menu | A plain meta layer. The world keeps running in co-op. | Dead Space |

## 8. Design principles for this game

1. **One dot, nothing else.** The only always-on screen-space element is a reticle dot: 3 px at 1080p and 2 px at 720p, in BONE at 50% alpha. It rises to 100% when an interactable is in reach and hides in terminal and inspect views. *Test:* a PlayMode probe counts visible HUD elements in the walk, helm and dive states and finds at most 1.
2. **At most two transient items, and never warnings.** At most two transient screen-space items show at once: the interaction tag and a subtitle line. Warnings live on lamps, gauges and sound. *Test:* run the same probe during a scripted hull alarm, and review the `-democapture` frames.
3. **Every value has a home.** Depth, speed, fuel, hull, heading, contacts, the diver's depth and air, cargo and funds each map to one physical readout at one station (section 7). In co-op, players call the readings out to each other. *Test:* with the Assist HUD off, each value can be found within 5 s at its station.
4. **On demand, then gone.** Information appears only after a player action and clears within 1.5 s once it stops being relevant. Tags work like this:
   - Reach is at most 2.0 m.
   - They appear after 80 ms of dwell.
   - They fade in over 100 ms and out over 150 ms.
   - Only one shows at a time.

   *Test:* unit-test these timings.
5. **Three channels, never color alone.** Each CAUTION or DANGER state drives at least three of these: a lamp, a sound, a mechanical behavior, an environmental effect. The lamps also differ in shape (an amber triangle and a red square) and in rhythm. Red means imminent harm and nothing else. *Test:* check the warning matrix, then run a Color Oracle pass over helm captures.
6. **A palette with fixed meanings.** Contrast must be at least 4.5:1 for standard text, 3:1 for large text (36 px and up) and 7:1 in high-contrast mode (XAG 102). The ratios below are computed with WCAG luminance.

   | Token | Hex | Meaning and use | Contrast |
   |---|---|---|---|
   | ABYSS | `#0B0F10` | Blue-black ground: the CRT off-state and panel insets | — |
   | IRON | `#1A1614` | Painted metal panels | — |
   | BONE | `#D9D2C1` | Dirty off-white: labels, stencils, the reticle | 12.8:1 on ABYSS |
   | PHOSPHOR | `#FFC07A` | Machine text on CRTs (the style guide's instrument amber) | 12.0:1 |
   | CAUTION | `#E0A030` | Hazard amber lamps and caution text | 8.5:1 |
   | DANGER | `#E5533D` | Danger lamps and danger text on dark backgrounds (lamp emission `#FF3A26`) | 5.2:1 |
   | OK | `#7FA88A` | Oxidized green: active, OK, open | 7.2:1 |
   | DIM | `#8A8272` | Inactive text | 5.1:1 |
   | PAPER / INK | `#DCD5C3` / `#2A2724` | Thermal receipts and forms | 10.2:1 |
   | RUST / VERDIGRIS | `#8E2A1C` / `#3E5554` | Danger and OK printed on paper or painted on plates | 5.7:1 / 5.5:1 on PAPER |

   Emissive amber, red and green fail on paper (1.5 to 2.7:1), so paper uses only INK, RUST and VERDIGRIS. Teal (`#45D6C8`) is reserved for water, glass and the sonar scope, and is never used for lines or text. *Test:* a script checks every token.
7. **Two type families at fixed sizes.** Barlow Condensed marks what people made (placards, tags, labels). VT323 marks what Company machines print or display (CRTs, receipts, teleprinter). Screen-space text is at least 24 px body height at 1080p, so 16 px at 1280×720. CRT text is at least 28 px when the camera locks to a terminal. ALL CAPS is only for labels of three words or fewer. Lines use sentence case, 64 characters at most, 1.4–1.5 leading, and scale to 200% (XAG 101). *Test:* measure body height on 720p and 1080p captures.
8. **No template visuals.** Corners round by 2 px at most, and only as real bevels. No gradients, blur glass, flat drop shadows, cyan line art, hexagons, emoji, icon fonts, Inter, Roboto or default fonts. Icons are stamped pictograms on a 16 px grid with a 2 px stroke. *Test:* lint the USS for `border-radius` and gradients, then run an art checklist.
9. **Mechanical motion.** Needles follow a damped spring (ζ 0.5–0.7). They settle in 0.3–0.8 s with at most 10% overshoot, jitter ±0.5% under engine load and bounce at the peg. Lamps warm in 80–150 ms and cool in 200–400 ms. CRTs boot in 0.6–1.0 s (line, bloom, text) and type on at 60–120 chars/s. Warnings appear instantly, and nothing pops or slides. *Test:* review curves in captures.
10. **Every sound has a physical source.** Each UI event plays its device's sound: relay, solenoid, printer stepper, bell or key click. Sounds are 3D and at least 6 dB under threat cues. Caution alarms pulse at about 1 Hz, danger alarms at about 3 Hz. *Test:* check per-family targets in `loudness.json`.
11. **The Company voice.** Labels are nouns of 12 characters or fewer (`BALLAST`). Tags are a verb plus an object (`PULL LEVER`). Terminals and receipts use deadpan jargon (`HAZARD SURCHARGE 12.00`, `CREW LOSS NOT REFUNDABLE`). No marketing copy, no hype, and no `!` outside hazard placards. Numbers carry units at fixed width (`0263 M`). *Test:* lint the string table.
12. **Accessibility runs in parallel.** An Assist group offers a minimal screen mirror of hull, fuel, depth and air, plus screen prompts and 100–200% text. It also has toggles for scanlines, curvature, flicker, chromatic aberration and shake, and captions for alarms and the hydrophone. Defaults stay diegetic. *Test:* every toggle works and 200% text doesn't clip.

## 9. Font candidates

All licenses were verified on 2026-10-05 against each family's `METADATA.pb` in the official [google/fonts](https://github.com/google/fonts) repository. The project currently ships no font files under `Assets/`.

| Font | Use | License | Designer | Font page |
|---|---|---|---|---|
| **Barlow Condensed** | Labels, placards, gauge legends, tags. 9 weights plus italics, inspired by California license plates and highway signs. | SIL OFL 1.1 | Jeremy Tribby | https://fonts.google.com/specimen/Barlow+Condensed |
| **VT323** | CRT terminals, receipts, teleprinter. Drawn from the DEC VT320 terminal's glyphs. It has one weight, so use inverse video for headers. | SIL OFL 1.1 | Peter Hull | https://fonts.google.com/specimen/VT323 |
| **IBM Plex Mono** | Fallback for dense paperwork. Weights 100–700, plus Cyrillic. | SIL OFL 1.1 | Mike Abbink, Bold Monday | https://fonts.google.com/specimen/IBM+Plex+Mono |
| **Big Shoulders Stencil** | Painted hull numbers and stencils, in textures only. Variable weight and optical size. | SIL OFL 1.1 | Patric King | https://fonts.google.com/specimen/Big+Shoulders+Stencil |
| **Special Elite** | Typed memos and crew logs on paper props | Apache 2.0 | Astigmatic | https://fonts.google.com/specimen/Special+Elite |
| **Courier Prime** | A cleaner typewriter face for forms | SIL OFL 1.1 | Alan Dague-Greene | https://fonts.google.com/specimen/Courier+Prime |

Also verified as SIL OFL: Share Tech Mono (too modern), Saira Stencil One (too sci-fi), Stardos Stencil (fine for crates), Oswald (overused), Cutive Mono, and Doto (dot-matrix, for dot-peen serial plates).

**Recommended primary pairing:** Barlow Condensed SemiBold/Medium for human-made labels, plus VT323 for machine output. No surface uses more than two families. Import Barlow as an SDF font asset for UI Toolkit. Render VT323 into the CRT render texture at an integer pixel scale, with phosphor bloom and scanlines that the player can toggle.

## 10. Sources

Some sites could not be read. gameuidatabase.com sits behind a bot check. The Barotrauma and Fandom wikis, PC Gamer and GameSpot refused access. Interface In Game listed screens but did not load images. Claims that depended on those sites are marked (unverified).

**Taxonomy and accessibility**
- https://www.gamedeveloper.com/design/user-interface-design-in-video-games
- https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/101
- https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/102
- https://gameaccessibilityguidelines.com/use-an-easily-readable-default-font-size/

**Games**
- https://gdcvault.com/play/1017723/Crafting-Destruction-The-Evolution-of
- https://www.gamedeveloper.com/design/video-designing-i-dead-space-i-s-immersive-user-interface
- https://www.killscreen.com/how-dead-space-3-pulled-dieter-rams-and-instagram/
- https://gizmodo.com/dead-space-2023-remake-motive-ea-1850044901
- https://mp1st.com/news/dead-space-remake-map-to-be-in-2d-instead-of-3d-to-improve-clarity-says-motive
- https://questforux.beehiiv.com/p/game-ux-case-study-dead-space-remake-422b
- https://en.wikipedia.org/wiki/Isaac_Clarke
- https://www.hudsandguis.com/home/2012/08/22/dead-space-2-diegetic-interface-design
- https://hudsandguis.com/home/2014/06/04/alien-isolation
- https://blog.playstation.com/2014/03/26/first-look-behind-the-terror-of-alien-isolation/
- https://news.xbox.com/en-us/?p=11775
- https://www.military.com/off-duty/games/2014/10/03/alien-isolation-preview-eurogamer-2014.html
- https://en.wikipedia.org/wiki/Resident_Evil_2_(2019_video_game)
- https://www.gameinformer.com/index.php/e3-2018/2018/06/13/list-2-details-that-could-make-resident-evil-2-the-perfect-remake
- https://www.gfinityesports.com/guides/resident-evil-4-remake-inventory-system
- https://www.dreadcentral.com/editorials/492159/why-does-resident-evil-4-remake-have-yellow-paint/
- https://kotaku.com/how-we-made-the-last-of-uss-interface-work-so-well-1571841317
- https://naughtydog.com/blog/THE_LAST_OF_US_PART_II_ACCESSIBILITY_FEATURES_DETAILED
- https://gangles.ca/2022/09/06/accessibility-tlou1/
- https://en.wikipedia.org/wiki/Metro_Exodus
- https://gameranx.com/updates/id/507475/article/silent-hill-2-team-confirms-players-can-toggle-ui-showcases-new-90s-filter/
- https://80.lv/articles/silent-hill-2-remake-s-devs-made-its-visuals-more-old-school/
- https://mp1st.com/news/silent-hill-2-remake-review-into-the-fog
- https://en.wikipedia.org/wiki/BioShock
- https://www.superjumpmagazine.com/what-does-it-mean-when-a-game-uses-art-deco/
- https://gdcvault.com/play/1025745/The-Design-of-Subnautica
- https://gamedeveloper.com/design/video-inside-the-design-of-i-subnautica-i-
- https://blog.playstation.com/2018/11/20/terror-in-the-deep-sea-of-subnautica/
- https://en.wikipedia.org/wiki/Subnautica
- https://en.wikipedia.org/wiki/Subnautica:_Below_Zero
- https://www.shacknews.com/article/114845/how-to-use-the-odradek-in-death-stranding
- https://www.engadget.com/2019-12-06-death-stranding-update-text-size-vehicles-odradek.html
- https://fontsinuse.com/uses/67648/death-stranding-video-game
- https://en.wikipedia.org/wiki/Death_Stranding
- https://interfaceingame.com/games/death-stranding/
- https://mp1st.com/news/red-dead-redemption-2-hud-customizable-interesting-factoids
- https://www.rdr2.org/guides/red-dead-redemption-2-cores-guide/
- https://80.lv/articles/a-deep-dive-into-god-of-war-ragnar-k-s-user-interface
- https://www.gdcvault.com/play/1029143/-God-of-War-Ragnarok
- https://blogs.tuni.fi/playlab/features/menu-madness-in-god-of-war/
- https://fontsinuse.com/uses/48689/control-video-game
- https://kotaku.com/the-fonts-in-control-make-its-world-feel-way-creepier-1837714580
- https://gamedeveloper.com/design/exploring-the-world-driven-game-design-of-i-control-i-
- https://interfaceingame.com/games/control/
- https://blog.playstation.com/?p=348960
- https://interfaceingame.com/games/returnal/
- https://fontsinuse.com/uses/64463/hitman-world-of-assassination-video-game
- https://gdcvault.com/play/1023849/Level-Design-in-HITMAN-Guiding
- https://www.familygamingdatabase.com/accessibility/Hitman
- https://www.hitmanforum.com/t/npc-icons-full-minimal-or-off/6045
- https://www.dsogaming.com/news/deus-ex-mankind-divided-new-details-unveiled-new-game-mode-confirmed/
- https://interfaceingame.com/games/deus-ex-mankind-divided/
- https://gdcvault.com/play/1034160/User-Interface-in-Cyberpunk-2077
- https://www.hudsandguis.com/home/2019/cyberpunk-2077
- https://www.cyberpunk.net/en/news/49591/update-2-1-accessibility-features
- https://en.bandainamcoent.eu/elden-ring/news/elden-ring-starter-guide-tips-know-playing-the-game
- https://kotaku.com/elden-ring-ui-ux-user-experience-interface-fromsoftware-1848637410
- https://en.wikipedia.org/wiki/Iron_Lung_(video_game)
- https://ironlungdev.itch.io/ironlung
- https://www.dreadcentral.com/reviews/486480/ultra-indie-spotlight-sunday-iron-lung/
- https://store.steampowered.com/app/602960/Barotrauma/
- https://www.theseus.fi/handle/10024/167288
- https://www.gamingonlinux.com/2020/03/co-op-submarine-sim-barotrauma-has-a-massive-quality-of-life-update-out-now/page=1
- https://www.vice.com/en/article/signalis-game-rose-engine-interview
- https://www.destructoid.com/signalis-preview-tribeca-summer-2021/
- https://gamecity-hamburg.de/news/three-questions-to-rose-engine-makers-of-the-breakout-sci-fi-horror-hit-signalis
- https://en.wikipedia.org/wiki/Lethal_Company
- https://fontsinuse.com/uses/68901/lethal-company-video-game
- https://www.gamerevolution.com/guides/958910-lethal-company-computer-commands-list-terminal
- https://www.gamedeveloper.com/design/creating-the-creepy-salty-world-of-dredge
- https://dredge.wiki.gg/wiki/Panic
- https://dredge.wiki.gg/wiki/Boat
- https://www.gamedeveloper.com/design/designing-the-bleak-genius-of-i-papers-please-i-
- https://gamedeveloper.com/design/road-to-the-igf-lucas-pope-s-i-papers-please-i-
- https://mechanicsofmagic.com/2021/06/05/design-details-in-papers-please/
- https://reason.com/2013/09/26/papers-please-politics-in-games-and-the/

**Fonts** (specimen pages, and the license metadata in the official repository)
- https://fonts.google.com/specimen/Barlow+Condensed, https://raw.githubusercontent.com/google/fonts/main/ofl/barlowcondensed/METADATA.pb
- https://fonts.google.com/specimen/VT323, https://raw.githubusercontent.com/google/fonts/main/ofl/vt323/METADATA.pb
- https://fonts.google.com/specimen/IBM+Plex+Mono, https://raw.githubusercontent.com/google/fonts/main/ofl/ibmplexmono/METADATA.pb
- https://fonts.google.com/specimen/Big+Shoulders+Stencil, https://raw.githubusercontent.com/google/fonts/main/ofl/bigshouldersstencil/METADATA.pb
- https://fonts.google.com/specimen/Special+Elite, https://raw.githubusercontent.com/google/fonts/main/apache/specialelite/METADATA.pb
- https://fonts.google.com/specimen/Courier+Prime, https://raw.githubusercontent.com/google/fonts/main/ofl/courierprime/METADATA.pb
- https://fonts.google.com/specimen/Share+Tech+Mono, https://raw.githubusercontent.com/google/fonts/main/ofl/sharetechmono/METADATA.pb
- https://raw.githubusercontent.com/google/fonts/main/ofl/sairastencilone/METADATA.pb
- https://raw.githubusercontent.com/google/fonts/main/ofl/stardosstencil/METADATA.pb
- https://raw.githubusercontent.com/google/fonts/main/ofl/oswald/METADATA.pb
- https://raw.githubusercontent.com/google/fonts/main/ofl/cutivemono/METADATA.pb
- https://raw.githubusercontent.com/google/fonts/main/ofl/doto/METADATA.pb
