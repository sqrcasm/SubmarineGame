#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using System.Linq;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame.Playtest
{
    /// <summary>
    /// Milestone 2 (GameplayLoop §12): the whole solo dive to the Sunken Chapel on real input. Plot the chapel, launch,
    /// sail out along its route lights on the helm keys, come alongside the quay inside the collar's window and drop the
    /// anchor, leave the helm, lock out (inner door shut, flood, outer hatch), walk the quay and the path in lead boots,
    /// pick up a piece in the nave, go down to the crypt, find the eagle needs both hands, drop the piece for it, carry
    /// it back slowed by its weight, lock in (hatch shut, drain, inner door), stow it, lift the anchor, sail home, dock
    /// and sell the hold. Station errands (the board, the exchange, boarding) use the same teleport-and-press helpers as
    /// the other scenarios; everything from the launch to the dock is keys and mouse. With subgame.m2tag set it takes the
    /// milestone's hero shots into Docs/Milestones/M2_Screenshots/{tag}.
    /// </summary>
    public partial class PlaytestBot
    {
        private string m2Tag;
        private int assists;
        private bool sailed;
        private Transform chapelRoot;

        /// <summary>A point in the chapel's frame (ChapelBuilder: x right facing the altar, y up from the floors, z from the
        /// west door toward the altar), in the world.</summary>
        private Vector3 C(float x, float z, float y = 0f) => chapelRoot.TransformPoint(new Vector3(x, y, z));

        private IEnumerator ChapelScenario()
        {
            DiverController d = DiverController.Local;
            GameSession session = GameSession.Instance;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameConfig config = session.Config;
            DiverInteractor it = d.GetComponent<DiverInteractor>();
            SubAirlock airlock = sub.GetComponentInChildren<SubAirlock>(true);
            AirlockValve valve = sub.GetComponentInChildren<AirlockValve>(true);
            CargoHold hold = sub.GetComponentInChildren<CargoHold>(true);
            GameObject site = GameObject.Find("OpenWater/SunkenChapel");
            chapelRoot = site != null ? site.transform : null;
            MapDefinition chapel = config.Maps.FirstOrDefault(m => m != null && m.Id == "map_chapel");
            StationTerminal board = Terminal(TerminalKind.ExpeditionBoard);
            StationTerminal exchange = Terminal(TerminalKind.Salvage);
            if (!Check(airlock != null && valve != null && hold != null && chapelRoot != null && chapel != null && board != null && exchange != null,
                    "the boat's airlock and hold, the chapel, the board and the exchange are there")) yield break;
            sub.Impacted += OnImpact;
            int impacts0 = impacts;
            assists = 0;
            SetGameView(1920, 1080);

            // ---- plot the chapel at the expedition board (keys 1-3 are the destinations on a new contract)
            yield return OpenTerminal(board);
            if (session.SelectedMap != chapel)
            {
                int index = 0;
                while (index < config.Maps.Count && config.Maps[index] != chapel) index++;
                yield return Tap(Key.Digit1 + index);
                yield return Wait(0.6f);
            }

            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            RuinMarker marker = RuinMarker.ForSelectedMap();
            if (!Check(session.SelectedMap == chapel && marker != null && marker.HasCollar, "the chapel is plotted and its marker is a mooring collar")) yield break;

            // ---- fill the tank at the pump (key 4), as the pre-dive checklist asks: a new crew starts half full
            StationTerminal pump = Terminal(TerminalKind.FuelPump);
            if (pump != null)
            {
                yield return OpenTerminal(pump);
                yield return Tap(Key.Digit4);
                yield return Wait(1.5f);
                yield return Tap(Key.Escape);
                yield return Wait(0.4f);
            }

            float fuelAtLaunch = session.State.subFuel;
            Check(fuelAtLaunch >= sub.FuelCapacity - 1f, $"tank filled at the pump ({fuelAtLaunch:0} of {sub.FuelCapacity:0} L, ${session.Money} left)");
            Light guide = marker.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.name == "GuideLamp");

            // ---- launch on the helm: aboard, sit, hold C
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("chapel sit");
            if (!Check(d.IsSeated, "seated at the helm")) yield break;
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            yield return HoldFor(0.9f, Key.C);
            if (sub.IsDocked && !sub.IsReleasePending)
            {
                Log("first hold was a warning; holding again");
                yield return Wait(0.3f);
                yield return HoldFor(0.9f, Key.C);
            }

            yield return WaitLaunched(sub);
            if (!Check(!sub.IsDocked && !sub.IsLaunching, "launched for the chapel")) yield break;

            // The launch rolled the chapel's spawn table.
            ScrapPickup[] loot = ChapelLoot();
            ScrapPickup eagle = loot.FirstOrDefault(p => p.Item != null && p.Item.TwoHanded);
            Log($"the chapel's salvage: {loot.Length} pieces worth {loot.Sum(p => p.Value)}: " +
                string.Join(", ", loot.Select(p => $"{(p.Item != null ? p.Item.Id : "?")} {p.Value} @{Fmt(chapelRoot.InverseTransformPoint(p.transform.position))}")));
            Check(loot.Length >= chapel.LootCount.x && loot.Length <= chapel.LootCount.y, $"the launch rolled the chapel's table: {loot.Length} pieces ({chapel.LootCount.x}-{chapel.LootCount.y})");
            Check(eagle != null, "the lectern's eagle (two-handed) is among them");

            // ---- out along the chapel's route lights, on W/S, A/D and Space/Ctrl, clear of the seabed
            RouteLights line = FindObjectsByType<RouteLights>(FindObjectsInactive.Include).FirstOrDefault(l => l.Map == chapel);
            if (!Check(line != null && line.LampCount > 2, "the chapel has its line of route lights")) yield break;
            float started = Time.time;
            Vector3 laneEnd = new Vector3(0f, -12f, 40f);
            Vector3 lastLamp = line.LampPosition(line.LampCount - 1) + Vector3.up * 10f;
            yield return SailTo(laneEnd, 10f, 4f, through: true);
            yield return SailAlongLamps(line, laneEnd, true);
            Vector3 moored = marker.MooredPosition;
            Quaternion mooredRot = marker.MooredRotation;
            // The run-in: from the last lamp straight up beside the quay, slowing to a walking pace, the way the collar's
            // lamp asks; she stops 6.5 m off the quay (clear of its corner on the way in) and the winch does the rest.
            Vector3 alongside = moored + mooredRot * new Vector3(6.5f, 0f, 0f);
            yield return SailLine(lastLamp, Vector3.Lerp(lastLamp, alongside, 0.45f), 3f, 99f, 4f);
            yield return SailLine(lastLamp, alongside, 2.2f, 0.8f, 4f);
            yield return Wait(1.0f);
            HelmDisplay dash = sub.GetComponent<HelmDisplay>();
            float fuelOut = fuelAtLaunch - session.State.subFuel;
            Log($"alongside after {Time.time - started:0} s, {fuelOut:0.0} L burned: {SubState()} window={sub.InCollarWindow}\n" + (dash != null ? dash.PageText : "(no dash)"));
            Check(sub.InCollarWindow, "slow and alongside the quay: in the collar's window");
            Check(dash != null && dash.PageText.Contains("ANCHOR"), "the dash offers the anchor");
            Check(guide != null && guide.enabled && guide.color.g > guide.color.r, "the collar's guide lamp burns green in the window");
            // The approach's end, from the quay by the collar's mast: the boat alongside in the window, its lamps on the
            // water, the guide lamp green over the berth (pass 2: from further out she was lost in the dark).
            if (!string.IsNullOrEmpty(m2Tag) && guide != null)
                yield return M2Free("01_approach", guide.transform.position + Vector3.down * 3.2f + mooredRot * new Vector3(-2.2f, 0f, -4f), sub.transform.position + Vector3.up * 0.5f);

            // ---- moor: hold C, the collar draws her in
            yield return HoldFor(0.9f, Key.C);
            float t = 0f;
            while (t < 16f && !sub.IsMoored)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Rigidbody rb = sub.GetComponent<Rigidbody>();
            if (!Check(sub.IsMoored, $"holding C drops the anchor and the collar draws the boat in ({t:0.0} s)")) yield break;
            Check(Vector3.Distance(sub.transform.position, moored) < 0.05f && Quaternion.Angle(sub.transform.rotation, mooredRot) < 0.5f,
                "moored on the collar's pose, the hatch at the landing stage");
            Check(rb.isKinematic, "moored, the boat is held still");
            int heard = toasts.Count;
            yield return HoldFor(0.7f, Key.W);
            yield return Wait(0.4f);
            Check(toasts.Skip(heard).Any(m => m.StartsWith("Moored")) && Vector3.Distance(sub.transform.position, moored) < 0.05f,
                "driving while moored warns to lift the anchor, and she stays put");
            Log($"impacts on the way out: {impacts - impacts0}, nav assists {assists}");
            Check(impacts == impacts0, "no collisions on the way out");

            // ---- leave the helm and lock out
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            if (!Check(!d.IsSeated, "left the helm while moored")) yield break;
            SubDoor inner = airlock.InnerDoor, hatch = airlock.OuterHatch;
            SubDoorHandle handle = sub.GetComponentsInChildren<SubDoorHandle>(true).FirstOrDefault(h => h.Door == inner);
            if (!Check(handle != null, "the airlock side of the inner doorway works the door")) yield break;
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 4.6f)), 0.45f, 12f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.82f, -0.8f, 0.3f)), 0.4f, 12f);
            if (!inner.TargetOpen)
            {
                yield return Press(inner, "open the inner door");
                yield return Wait(1.6f);
            }

            Check(inner.TargetOpen, "the inner door stands open (dry airlock)");
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-1.5f, -0.8f, 0.3f)), 0.3f, 8f);
            // The outer hatch is sealed while the airlock is dry, whatever the inner door does.
            yield return LookAtPoint(AimPoint(hatch));
            Log($"  hatch prompt, dry: '{(it.HasTarget ? it.Prompt : "none")}'");
            Check(it.HasTarget && it.TargetComponent == hatch && it.Prompt.Contains("inner door"), "dry with the inner door open, the hatch says shut the inner door first");
            yield return Tap(Key.E);
            yield return Wait(0.8f);
            Check(!hatch.TargetOpen, "and stays shut");
            yield return Press(handle, "shut the inner door from inside the airlock");
            yield return Wait(1.6f);
            Check(!inner.TargetOpen, "the inner door is shut");
            yield return LookAtPoint(AimPoint(hatch));
            Check(it.HasTarget && it.TargetComponent == hatch && it.Prompt.Contains("Flood"), $"the hatch says flood the airlock first ('{(it.HasTarget ? it.Prompt : "none")}')");
            yield return Press(valve, "turn the flood valve");
            yield return Wait(0.5f);
            Check(airlock.Phase == AirlockPhase.Flooding, "the valve floods the airlock");
            yield return Wait(6.5f);
            yield return LookAtPoint(sub.transform.TransformPoint(new Vector3(-3.6f, 0.05f, 0.5f)));
            yield return M2Shot("03_lockout_flooding");
            t = 0f;
            while (t < 16f && airlock.Phase != AirlockPhase.Flooded)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Check(airlock.Phase == AirlockPhase.Flooded, "flooded");
            Check(d.IsWeighted && !d.IsSwimming, "in the flooded airlock the diver stands in lead boots");
            yield return LookAtPoint(AimPoint(handle));
            Check(it.HasTarget && IsDoor(it.TargetComponent, inner) && it.Prompt.Contains("Drain"), $"flooded, the inner door says drain it first ('{(it.HasTarget ? it.Prompt : "none")}')");
            yield return Press(hatch, "open the outer hatch");
            yield return Wait(1.8f);
            if (!Check(hatch.TargetOpen && !inner.TargetOpen, "moored and flooded, the outer hatch opens (the inner door stays shut)")) yield break;

            // ---- out onto the quay: the hand-off from the boat's interior to open water at 100 m
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-2.3f, -0.8f, 0.3f)), 0.35f, 8f);
            Vector3 doorstep = sub.transform.TransformPoint(new Vector3(-3.75f, -0.8f, 0.3f));
            yield return WalkTo(doorstep + (doorstep - sub.transform.position).normalized * 1.2f, 0.4f, 10f);
            Log("on the quay: " + DiverState());
            if (!Check(d.CurrentInterior == null && d.IsWeighted, "out of the hatch onto the quay, in open water, in lead boots")) yield break;
            Check(Mathf.Abs(d.Position.y - doorstep.y) < 0.25f, $"standing on the quay's deck ({d.Position.y:0.00} vs {doorstep.y:0.00})");
            Animator animator = d.Animation != null ? d.Animation.Animator : null;
            if (animator != null)
            {
                yield return Wait(0.8f);
                CalibrateSole(animator);
            }

            // ---- the seabed walk: quay, path, porch, nave
            yield return WalkPath(new[] { C(0.3f, -21f), C(0.2f, -17.4f) }, 0.5f);
            // The lead-boot walk's planted-foot slide on the path (the walk clips at the boots' pace): AnimationValidator's
            // gate, measured in game on the final pose once the walk is under way (as the station's walk gate is).
            var seabedSlide = new SlideStats();
            if (animator != null) StartCoroutine(MeasureSteadySlide(animator, 1.5f, 5f, seabedSlide));
            yield return WalkPath(new[] { C(0f, -12f) }, 0.5f);
            float paceIn = paceMeasured;
            if (animator != null) Log(SlideReport("seabed walk (lead boots)", seabedSlide));
            // From behind the diver's left shoulder, the diver looking down the path: the flags in the helmet lamp's pool, the
            // route lamps, the porch beyond (pass 2: first person toward the porch, 11 m off, showed only the dark).
            yield return LookAtPoint(C(0f, -8.5f));
            if (!string.IsNullOrEmpty(m2Tag)) yield return M2ThirdPerson("05_seabed_walk_to_the_porch", d.transform, new Vector3(-0.9f, 1.75f, -2.4f), new Vector3(0.25f, 0.4f, 4.5f));
            if (!string.IsNullOrEmpty(m2Tag)) yield return M2WalkStrip("strip_lead_boots", C(0f, -6f));
            yield return WalkPath(new[] { C(0f, -6f), C(0f, -4.6f), C(0f, -1.8f), C(0f, 0.45f), C(0.25f, 3f) }, 0.5f);
            // A piece from the nave on the way in, if the roll put one there.
            ScrapPickup piece = loot.Where(p => p != null && p.IsSpawned && p.Item != null && !p.Item.TwoHanded)
                .Where(p => InChapel(p.transform.position, -4f, 4f, 0.9f, 20.9f))
                .OrderBy(p => Mathf.Abs(chapelRoot.InverseTransformPoint(p.transform.position).x)).FirstOrDefault();
            float pieceZ = 3f;
            if (piece != null)
            {
                // Down the aisle to the piece's row, across to it, and back to the aisle (the pews are in the way otherwise).
                pieceZ = Mathf.Clamp(chapelRoot.InverseTransformPoint(piece.transform.position).z, 3f, 20f);
                yield return WalkTo(C(0.3f, pieceZ), 0.45f, 40f);
                yield return Collect(piece, "a piece from the nave");
                Check(d.Inventory.Count == 1 && d.Inventory.SpeedFactor < 1f, $"carrying it ({d.Inventory.TotalKg:0.0} kg slows the boots to {d.Inventory.SpeedFactor:P0})");
                yield return WalkTo(C(0.3f, pieceZ), 0.45f, 30f);
            }
            else
            {
                Log("no light piece in the nave this roll");
            }

            // Up the aisle; three quarters of the way, the lamp finds the kneeling figure before the rood screen, the altar's
            // crosses glowing beyond.
            Vector3[] aisle = { C(0.3f, 8f), C(0.35f, 12.9f), C(0.3f, 16.6f), C(0.2f, 19.6f), C(0f, 20.7f), C(0f, 22.0f) };
            yield return WalkPath(aisle.Where(p => chapelRoot.InverseTransformPoint(p).z > pieceZ + 0.3f && chapelRoot.InverseTransformPoint(p).z < 17f).ToArray(), 0.5f);
            yield return LookAtPoint(C(1.3f, 20.5f, 1.0f));
            yield return M2Shot("04_nave");
            yield return WalkPath(aisle.Where(p => chapelRoot.InverseTransformPoint(p).z > Mathf.Max(pieceZ + 0.3f, 17f)).ToArray(), 0.5f);

            // ---- the crypt: the stair down the chancel's south side, the bell under the hole it made
            yield return WalkPath(new[] { C(-2.3f, 21.95f), C(-2.3f, 27.0f), C(-0.9f, 27.7f) }, 0.45f);
            Log("in the crypt: " + DiverState());
            Check(d.Position.y < chapelRoot.position.y - 2.5f, "down the stair into the crypt");
            // Between the piers to the bell's side: it lies on its shoulder under the hole it came through.
            yield return WalkPath(new[] { C(0.6f, 25.8f), C(1.4f, 24.5f) }, 0.4f);
            yield return LookAtPoint(C(1.6f, 27.6f, -2.6f));
            yield return M2Shot("06_crypt_the_bell");
            yield return WalkPath(new[] { C(0.6f, 25.8f), C(-0.9f, 27.4f), C(-2.3f, 27.0f), C(-2.3f, 22.6f), C(-2.25f, 21.95f), C(-1.2f, 21.95f), C(-0.9f, 22.4f) }, 0.3f);
            Check(d.Position.y > chapelRoot.position.y + 0.2f, "and back up into the chancel");

            // ---- the eagle: both hands, so the piece goes down first
            if (eagle == null || !eagle.IsSpawned) yield break;
            Vector3 ep = eagle.transform.position;
            yield return WalkTo(ep + Vector3.ProjectOnPlane(d.Position - ep, Vector3.up).normalized * 1.0f, 0.4f, 12f);
            yield return LookAtPoint(ep + Vector3.up * 0.15f);
            Log($"  eagle prompt: '{(it.HasTarget ? it.Prompt : "none")}'");
            if (d.Inventory.Count > 0)
            {
                Check(it.HasTarget && it.TargetComponent == eagle && it.Prompt.Contains("both hands"), "with a piece in hand the eagle needs both hands");
                yield return Tap(Key.E);
                yield return Wait(0.6f);
                Check(d.Inventory.Count == 1, "and E leaves it where it is");
                int lying = ChapelLoot().Length;
                yield return Tap(Key.G);
                yield return Wait(0.8f);
                Check(d.Inventory.Count == 0 && ChapelLoot().Length == lying + 1, "G drops the piece on the chancel floor");
                yield return LookAtPoint(ep + Vector3.up * 0.15f);
            }

            Check(it.HasTarget && it.TargetComponent == eagle && it.Prompt.StartsWith("Lift"), $"the eagle offers a two-handed lift ('{(it.HasTarget ? it.Prompt : "none")}')");
            yield return Tap(Key.E);
            yield return Wait(0.9f);
            if (!Check(d.Inventory.Count == 1 && d.Inventory.IsFull && ItemOf(d.Inventory[0]) != null && ItemOf(d.Inventory[0]).TwoHanded,
                    "lifted the eagle: both hands, every slot")) yield break;
            float expect = Mathf.Clamp(1f - d.Inventory.TotalKg * config.CarrySlowPerKg, config.CarryMinSpeed, 1f);
            Check(Mathf.Abs(d.Inventory.SpeedFactor - expect) < 0.001f, $"its {d.Inventory.TotalKg:0} kg slow the diver to {d.Inventory.SpeedFactor:P0}");

            // A turn in place with the eagle in both arms: the body steps round on the legs' stance (the carry and grip
            // layers once pinned both feet, M2_Chapel.md section 4), measured as the station's turn gate is.
            if (animator != null)
            {
                yield return Wait(0.6f);
                var turnLoaded = new SlideStats();
                for (int i = 0; i < 10; i++)
                {
                    MouseDelta(new Vector2(10f / 0.09f, 0f));
                    yield return null;
                }

                BallOnly = true;   // a stepping turn pivots on the ball: the heel swings round by design
                yield return MeasureSlide(animator, 1.6f, turnLoaded);
                BallOnly = false;
                yield return Wait(0.8f);
                Log(SlideReport("turn in place with the eagle", turnLoaded));
                Check(Mathf.Abs(d.Animation.BodyYawOffset) <= 30f, $"with the eagle the body steps round after the view ({d.Animation.BodyYawOffset:0.0} deg off it, 30 allowed)");
            }

            // ---- carry it back: the aisle, the porch, the path, the quay
            Vector3[] back =
            {
                C(0f, 22.0f), C(0f, 20.7f), C(0.2f, 19.6f), C(0.3f, 16.6f), C(0.35f, 12.9f), C(0.35f, 9.4f), C(0.3f, 8f),
                C(0.25f, 3f), C(0f, 0.45f), C(0f, -1.8f), C(0f, -4.6f), C(0f, -12f)
            };
            var loadedSlide = new SlideStats();
            yield return WalkPath(back.Take(back.Length - 1).ToArray(), 0.5f);
            if (animator != null) StartCoroutine(MeasureSteadySlide(animator, 2f, 5f, loadedSlide));
            yield return WalkPath(back.Skip(back.Length - 1).ToArray(), 0.5f);
            float paceLoaded = paceMeasured;
            if (animator != null) Log(SlideReport("seabed walk with the eagle (62 % pace)", loadedSlide));
            Log($"pace in lead boots: empty {paceIn:0.00} m/s, with the eagle {paceLoaded:0.00} m/s");
            Check(paceLoaded < paceIn * 0.8f, "the eagle's weight slows the walk back");
            // From behind, toward the boat's lights (from ahead, the helmet lamp burns the brass out at arm's length).
            if (!string.IsNullOrEmpty(m2Tag)) yield return M2ThirdPerson("07_carrying_the_eagle_back", d.transform, new Vector3(1.5f, 1.6f, -2.6f), new Vector3(-0.3f, 0.9f, 2.5f));
            if (!string.IsNullOrEmpty(m2Tag)) yield return M2WalkStrip("strip_carry_eagle", C(0.2f, -17.4f));
            // What the diver sees carrying it: looking down at the eagle in the arms, under the helmet lamp.
            CarryVisual carried = d.GetComponent<CarryVisual>();
            if (carried != null && carried.Carrying)
            {
                Vector3 held = (carried.LeftGrip + carried.RightGrip) * 0.5f;
                Camera eye = d.PlayerCamera;
                Vector3 vp = eye.WorldToViewportPoint(held);
                Log($"  first person, carrying: the eagle at viewport ({vp.x:0.00}, {vp.y:0.00}, {vp.z:0.00} m), {Vector3.Angle(eye.transform.forward, held - eye.transform.position):0} deg off the view, arms drawn {d.Animation.ArmsVisible}");
                yield return LookAtPoint(held + Vector3.up * 0.1f);
                vp = eye.WorldToViewportPoint(held);
                Log($"  looking at it: viewport ({vp.x:0.00}, {vp.y:0.00}, {vp.z:0.00} m), view pitch {Vector3.SignedAngle(Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up), eye.transform.forward, eye.transform.right):0} deg");
                Check(vp.z > 0.1f && vp.x > 0f && vp.x < 1f && vp.y > 0f && vp.y < 1f, "in first person the diver can look down at the eagle in the arms");
            }

            yield return M2Shot("08_first_person_with_the_eagle");
            // Look up again: the walk steers by yaw alone and the lamp follows the view (pass 2: left looking down at the
            // eagle, the lamp lit the ground in the moored boat's shot instead of her open hatch).
            yield return LookAtPoint(C(0.3f, -21f, 1.2f));
            yield return WalkPath(new[] { C(0.2f, -17.4f), C(0.3f, -21f) }, 0.5f);
            if (!string.IsNullOrEmpty(m2Tag))
            {
                yield return LookAtPoint(doorstep + Vector3.up);
                yield return M2Free("02_moored_at_the_quay", d.Position + new Vector3(-3.5f, 2.6f, -9f), sub.transform.position + Vector3.up * 0.5f);
            }

            // ---- lock in: through the hatch, shut it, drain, inner door
            yield return WalkTo(doorstep, 0.4f, 20f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-1.2f, -0.8f, 0.3f)), 0.4f, 12f);
            Log("through the hatch: " + DiverState());
            if (!Check(d.CurrentInterior != null && d.IsWeighted, "back through the hatch into the flooded airlock, still in lead boots")) yield break;
            SubLever hatchLever = Lever(SubLever.Kind.Hatch);
            yield return Press(hatchLever != null ? (Component)hatchLever : OpenLeaf(hatch), "shut the outer hatch", hatch);
            yield return Wait(1.8f);
            Check(!hatch.TargetOpen, "the outer hatch is shut");
            yield return Press(valve, "turn the valve to drain");
            yield return Wait(0.5f);
            Check(airlock.Phase == AirlockPhase.Draining, "the valve drains the airlock");
            t = 0f;
            while (t < 14f && airlock.Phase != AirlockPhase.Dry)
            {
                yield return null;
                t += Time.deltaTime;
            }

            yield return Wait(0.5f);
            Check(airlock.Phase == AirlockPhase.Dry && !d.IsWeighted, "drained: the diver is out of the water");
            yield return Press(handle, "open the inner door");
            yield return Wait(1.6f);
            Check(inner.TargetOpen, "the inner door opens on a dry airlock");
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.6f, -0.8f, 0.3f)), 0.4f, 8f);

            // ---- stow it in the hold
            Vector3 holdAt = AimPoint(hold);
            Vector3 holdLocal = sub.transform.InverseTransformPoint(holdAt);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, -1.0f)), 0.45f, 10f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.2f, -0.8f, holdLocal.z + 1.1f)), 0.4f, 10f);
            int held0 = session.State.cargoHold.Count;
            yield return Press(hold, "stow the eagle");
            yield return Wait(1.0f);
            Check(d.Inventory.Count == 0 && session.State.cargoHold.Count == held0 + 1, "stowed in the cargo hold");

            // ---- lift the anchor and sail home
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 1.6f)), 0.45f, 10f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 4.6f)), 0.45f, 10f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.6f, -0.8f, 6.9f)), 0.4f, 10f);
            yield return TrySit("chapel sit home");
            if (!Check(d.IsSeated, "back at the helm")) yield break;
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            yield return HoldFor(0.9f, Key.C);
            t = 0f;
            while (t < 12f && sub.IsHeldByCollar)
            {
                yield return null;
                t += Time.deltaTime;
            }

            if (!Check(!sub.IsHeldByCollar && !rb.isKinematic, $"holding C lifts the anchor and lets her go ({t:0.0} s)")) yield break;
            started = Time.time;
            // Out of the berth ahead (turning beside the quay would swing her stern into it), round, and home on the line.
            yield return SailLine(moored + mooredRot * new Vector3(0f, 2f, 0f), moored + mooredRot * new Vector3(0.5f, 6f, 36f), 2.5f, 99f, 6f);
            yield return SailTo(moored + mooredRot * new Vector3(28f, 6f, 62f), 10f, 4f, 6f, through: true);
            yield return SailTo(moored + mooredRot * new Vector3(30f, 4f, -36f), 10f, 5f, through: true);
            yield return SailTo(lastLamp, 10f, 4f, through: true);
            yield return SailAlongLamps(line, laneEnd, false);
            DockingPort port = DockingPort.FindNearest(sub.transform.position, float.MaxValue);
            // Under the station from the north, slowly, into the cradle's window (she may face either way along the pool).
            yield return SailLine(laneEnd, port.DockedPosition + new Vector3(0f, -9.3f, 1.5f), 2.5f, 1.1f, 3f);
            t = 0f;
            while (t < 25f && !sub.IsDocked)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Log($"home after {Time.time - started:0} s: {SubState()}; {fuelAtLaunch - session.State.subFuel:0.0} L burned on the dive; impacts {impacts - impacts0}, nav assists {assists}");
            Check(session.State.subFuel > 0f, "she came home under her own power");
            if (!Check(sub.IsDocked, "sailed home on the helm and the cradle took her in")) yield break;
            Check(impacts == impacts0, "no collisions on the whole dive");
            Check(assists == 0, $"no nav assists on the whole dive ({assists})");
            Check(ChapelLoot().Length == 0, "docking cleared what was left at sea (the ruin's salvage and the piece dropped in the chancel)");

            // ---- sell the hold at the exchange
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            int quote = session.Quotes.QuoteScrap(session.State.cargoHold);
            int money0 = session.Money;
            yield return OpenTerminal(exchange);
            Log("exchange after the chapel:\n" + exchange.PageText);
            yield return Tap(Key.Digit2);
            yield return Wait(2.8f);
            Check(session.State.cargoHold.Count == 0 && session.Money == money0 + quote, $"key 2 unloads and sells the hold ({money0} -> {session.Money}, +{quote})");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            sub.Impacted -= OnImpact;
        }

        // ------------------------------------------------------------------ chapel helpers

        private ScrapPickup[] ChapelLoot()
        {
            if (chapelRoot == null) return new ScrapPickup[0];
            Vector3 c = chapelRoot.position;
            return FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).Where(p => p != null && p.IsSpawned && (p.transform.position - c).sqrMagnitude < 70f * 70f).ToArray();
        }

        private bool InChapel(Vector3 world, float x0, float x1, float z0, float z1)
        {
            Vector3 l = chapelRoot.InverseTransformPoint(world);
            return l.x >= x0 && l.x <= x1 && l.z >= z0 && l.z <= z1;
        }

        private static ItemDefinition ItemOf(CarriedItem item)
        {
            GameConfig config = GameSession.ActiveConfig;
            return config != null && item.ItemIndex >= 0 && item.ItemIndex < config.Items.Count ? config.Items[item.ItemIndex] : null;
        }

        /// <summary>The collider of a door's leaf where it is now (an open sliding door's leaf is in its pocket).</summary>
        private static Component OpenLeaf(SubDoor door)
        {
            Collider c = door.GetComponentsInChildren<Collider>(true).FirstOrDefault(x => x.enabled && !x.isTrigger);
            return c != null ? c : (Component)door;
        }

        /// <summary>Where to look to use something: its collider's centre. Interactables aboard are mirrored into the
        /// interior proxy and their own colliders switched off, so a disabled box is read from its shape, not its bounds
        /// (which a disabled collider reports empty, at the origin).</summary>
        private static Vector3 AimPoint(Component c)
        {
            Collider col = c.GetComponentInChildren<Collider>(true);
            if (col == null) return c.transform.position;
            if (col.enabled && col.gameObject.activeInHierarchy) return col.bounds.center;
            return col switch
            {
                BoxCollider box => box.transform.TransformPoint(box.center),
                SphereCollider sphere => sphere.transform.TransformPoint(sphere.center),
                CapsuleCollider capsule => capsule.transform.TransformPoint(capsule.center),
                _ => col.transform.position
            };
        }

        /// <summary>The door itself or a handle that works it.</summary>
        private static bool IsDoor(Component c, SubDoor door) => c == door || (c is SubDoorHandle h && h.Door == door);

        /// <summary>Looks at something and presses E once its prompt is up, as a player does. `owner` is the interactable when
        /// the thing looked at is a part of it (a leaf, a lever).</summary>
        private IEnumerator Press(Component target, string what, Component owner = null)
        {
            DiverInteractor it = DiverController.Local.GetComponent<DiverInteractor>();
            Vector3 aim = AimPoint(target);
            yield return LookAtPoint(aim, 0.6f);
            int seen = 0;
            for (int f = 0; f < 12; f++)
            {
                if (it.HasTarget) seen++;
                yield return null;
            }

            DiverController diver = DiverController.Local;
            string at = diver.CurrentInterior != null ? "aboard " + Fmt(diver.LocalPositionInSubmarine) : "at " + Fmt(diver.Position);
            Log($"  {what}: prompt '{(it.HasTarget ? it.Prompt : "none")}' on {(it.TargetComponent != null ? it.TargetComponent.name : "-")} ({seen}/12 frames), {at}");
            if (!it.HasTarget) Check(false, what + ": no prompt");
            yield return Tap(Key.E);
        }

        private IEnumerator Collect(ScrapPickup scrap, string what)
        {
            DiverController d = DiverController.Local;
            DiverInteractor it = d.GetComponent<DiverInteractor>();
            Vector3 sp = scrap.transform.position;
            int count = d.Inventory.Count;
            yield return WalkTo(sp + Vector3.ProjectOnPlane(d.Position - sp, Vector3.up).normalized * 0.9f, 0.4f, 25f);
            // As a player does: look at it until the tag is up and steady, then press; again if it didn't take.
            for (int attempt = 0; attempt < 3 && d.Inventory.Count == count && scrap != null && scrap.IsSpawned; attempt++)
            {
                yield return LookAtPoint(sp + Vector3.up * 0.1f, 0.5f);
                int steady = 0;
                for (int f = 0; f < 30 && steady < 6; f++)
                {
                    steady = it.HasTarget && it.TargetComponent == scrap ? steady + 1 : 0;
                    yield return null;
                }

                Log($"  {what}: prompt '{(it.HasTarget ? it.Prompt : "none")}' (steady {steady} frames, try {attempt + 1})");
                yield return Tap(Key.E);
                yield return Wait(0.8f);
            }

            Check(d.Inventory.Count == count + 1, "picked up " + what);
        }

        /// <summary>Walks a list of points (a generous timeout each, at a slow loaded pace) and measures the pace on the way
        /// (<see cref="paceMeasured"/>, metres covered over the time walking).</summary>
        private IEnumerator WalkPath(Vector3[] points, float radius)
        {
            DiverController d = DiverController.Local;
            float walked = 0f, time = 0f;
            foreach (Vector3 p in points)
            {
                Vector3 before = d.Position;
                float t0 = Time.time;
                float dist = Vector3.ProjectOnPlane(p - before, Vector3.up).magnitude;
                yield return WalkTo(p, radius, 8f + dist / 0.3f);
                walked += Vector3.ProjectOnPlane(d.Position - before, Vector3.up).magnitude;
                time += Mathf.Max(0f, Time.time - t0 - 0.3f);   // WalkTo settles 0.3 s at the end
                if (!arrived) Log($"  (path point {Fmt(p)} not reached)");
            }

            paceMeasured = time > 0.5f ? walked / time : 0f;
        }

        private float paceMeasured;

        /// <summary>The slide gate on a walk already under way: waits out the start, then measures.</summary>
        private IEnumerator MeasureSteadySlide(Animator a, float delay, float seconds, SlideStats stats)
        {
            yield return Wait(delay);
            yield return MeasureSlide(a, seconds, stats);
        }

        /// <summary>The gate's line, and on a failure the first dozen samples over 10 cm/s.</summary>
        private string SlideReport(string label, SlideStats s)
        {
            string line = Stat(label, s);
            if (line.StartsWith("FAIL") && s.Outliers.Count > 0) line += "\n    " + string.Join("\n    ", s.Outliers.Take(12));
            return line;
        }

        /// <summary>
        /// Sails the boat toward a point on the real helm keys, the way a pilot steers by the dash: rudder (A/D) toward it,
        /// throttle (W/S) for a speed that falls with the distance left, ballast (Space/Ctrl) to its depth but never closer
        /// to the seabed than `clearance` (the echo sounder). Arrives within `radius` (flat) and 2.5 m of depth, no faster
        /// than `arriveSpeed`. Sets <see cref="sailed"/>.
        /// </summary>
        private IEnumerator SailTo(Vector3 target, float radius, float cruise, float clearance = 8f, float timeout = 150f, float arriveSpeed = 99f, bool through = false)
        {
            SubmarineVessel sub = SubmarineVessel.Main;
            SubNavigation nav = sub.GetComponent<SubNavigation>();
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            sailed = false;
            float t = 0f, stuck = 0f, bestDist = float.MaxValue;
            while (t < timeout)
            {
                Vector3 p = sub.transform.position;
                Vector3 flat = target - p;
                flat.y = 0f;
                float dist = flat.magnitude;
                Vector3 v = rb.linearVelocity;
                if ((dist < radius && Mathf.Abs(target.y - p.y) < (through ? 8f : 2.5f) && v.magnitude <= arriveSpeed) || sub.IsDocking || sub.IsDocked)
                {
                    sailed = true;
                    break;
                }

                Vector3 fwd = sub.transform.forward;
                fwd.y = 0f;
                float yawErr = dist > 0.3f ? Vector3.SignedAngle(fwd, flat, Vector3.up) : 0f;
                float yawRate = rb.angularVelocity.y * Mathf.Rad2Deg;
                float steer = yawErr - yawRate * 0.9f;   // lead the turn so she doesn't swing past
                SetKey(Key.D, steer > 3f);
                SetKey(Key.A, steer < -3f);
                // Slow for the turn, but not below the speed at which the rudder still bites.
                float want = through ? cruise : Mathf.Min(cruise, Mathf.Max(0.4f, dist * 0.16f));
                if (Mathf.Abs(yawErr) > 25f) want = Mathf.Clamp(want * 0.5f, 1.2f, cruise);
                if (dist < radius) want = Mathf.Min(want, arriveSpeed * 0.6f);
                float along = Vector3.Dot(v, sub.transform.forward);
                SetKey(Key.W, along < want - 0.2f);
                SetKey(Key.S, along > want + 0.4f);
                float bottom = float.IsInfinity(nav.BottomClearance) ? float.NegativeInfinity : p.y - nav.BottomClearance + clearance;
                float dy = Mathf.Max(target.y, bottom) - p.y - v.y * 2.5f;
                bool climb = nav.AheadClearance < 20f && Vector3.Dot(v, sub.transform.forward) > 0.4f;   // the seabed rising ahead
                if (climb && nav.AheadClearance < 10f) SetKey(Key.W, false);
                SetKey(Key.Space, dy > 0.6f || climb);
                SetKey(Key.LeftCtrl, dy < -0.6f && !climb);
                yield return null;
                t += Time.deltaTime;
                if (dist < bestDist - 0.5f)
                {
                    bestDist = dist;
                    stuck = 0f;
                }
                else
                {
                    stuck += Time.deltaTime;
                }

                if (stuck > 25f)
                {
                    Log($"  SAIL STUCK short of {Fmt(target)} ({dist:0.0} m): {SubState()}");
                    break;
                }
            }

            Release(Key.W, Key.S, Key.A, Key.D, Key.Space, Key.LeftCtrl);
            Log($"  sail -> {Fmt(target)}: {(sailed ? "arrived" : "short")} after {t:0.0} s at {Fmt(sub.transform.position)} yaw {sub.transform.eulerAngles.y:0} v {rb.linearVelocity.magnitude:0.00}");
            if (!sailed)
            {
                assists++;
                Log($"  NAV ASSIST (sail): did not reach {Fmt(target)} in {t:0} s; placing the boat there to continue the test. {SubState()}");
                PlaceSub(rb, target, Quaternion.LookRotation(Flat(target - sub.transform.position)));
                yield return Wait(0.5f);
                sailed = true;
            }
        }

        /// <summary>
        /// Sails along the line a -> b on the helm keys, steering for a point 12 m ahead of her on it (pure pursuit), so she
        /// converges on the line and arrives lined up with it: a run-in up a berth, or under a cradle. The speed falls with
        /// the distance left to `endSpeed` (never below what the rudder needs while she is still turning onto the line);
        /// arrives within 1 m of b's end of the line and 2 m off it. The depth runs from a's to b's.
        /// </summary>
        private IEnumerator SailLine(Vector3 a, Vector3 b, float cruise, float endSpeed, float clearance = 4f, float timeout = 150f)
        {
            SubmarineVessel sub = SubmarineVessel.Main;
            SubNavigation nav = sub.GetComponent<SubNavigation>();
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            Vector3 ab = b - a;
            ab.y = 0f;
            float length = Mathf.Max(0.1f, ab.magnitude);
            Vector3 dir = ab / length, side = Vector3.Cross(Vector3.up, dir);
            sailed = false;
            float t = 0f, stuck = 0f, best = float.MinValue;
            float s = 0f, cross = 0f;
            while (t < timeout)
            {
                Vector3 p = sub.transform.position;
                Vector3 ap = p - a;
                ap.y = 0f;
                s = Vector3.Dot(ap, dir);
                cross = Vector3.Dot(ap, side);
                Vector3 v = rb.linearVelocity;
                float left = length - s;
                if ((left < 2.5f && Mathf.Abs(cross) < 2.5f && v.magnitude <= endSpeed) || sub.IsDocking || sub.IsDocked)
                {
                    sailed = true;
                    break;
                }

                // Always a point ahead on the (extended) line: past its end she brakes straight on, not round.
                Vector3 aim = a + dir * (Mathf.Max(0f, s) + 12f);
                Vector3 to = aim - p;
                to.y = 0f;
                Vector3 fwd = sub.transform.forward;
                fwd.y = 0f;
                float yawErr = Vector3.SignedAngle(fwd, to, Vector3.up);
                float steer = yawErr - rb.angularVelocity.y * Mathf.Rad2Deg * 0.9f;
                SetKey(Key.D, steer > 3f);
                SetKey(Key.A, steer < -3f);
                float want = endSpeed >= cruise ? cruise : Mathf.Clamp(left * 0.1f, 0f, cruise);
                if (Mathf.Abs(yawErr) > 20f && left > 8f) want = Mathf.Max(want, Mathf.Min(1.2f, cruise));
                float along = Vector3.Dot(v, sub.transform.forward);
                SetKey(Key.W, along < want - 0.15f);
                SetKey(Key.S, along > want + 0.2f);
                float targetY = Mathf.Lerp(a.y, b.y, Mathf.Clamp01(s / length));
                float bottom = float.IsInfinity(nav.BottomClearance) ? float.NegativeInfinity : p.y - nav.BottomClearance + clearance;
                float dy = Mathf.Max(targetY, bottom) - p.y - v.y * 2.5f;
                bool climb = nav.AheadClearance < 20f && Vector3.Dot(v, sub.transform.forward) > 0.4f && !sub.IsDocking;
                if (climb && nav.AheadClearance < 10f) SetKey(Key.W, false);
                SetKey(Key.Space, dy > 0.5f || climb);
                SetKey(Key.LeftCtrl, dy < -0.5f && !climb);
                yield return null;
                t += Time.deltaTime;
                if (s > best + 0.5f)
                {
                    best = s;
                    stuck = 0f;
                }
                else
                {
                    stuck += Time.deltaTime;
                }

                if (stuck > 25f)
                {
                    Log($"  SAIL STUCK on the line to {Fmt(b)} ({length - s:0.0} m left, {cross:0.0} m off): {SubState()}");
                    break;
                }
            }

            Release(Key.W, Key.S, Key.A, Key.D, Key.Space, Key.LeftCtrl);
            Log($"  line -> {Fmt(b)}: {(sailed ? "arrived" : "short")} after {t:0.0} s, {length - s:0.0} m left, {cross:0.0} m off, yaw {sub.transform.eulerAngles.y:0} v {rb.linearVelocity.magnitude:0.00}");
            if (!sailed)
            {
                assists++;
                Log("  NAV ASSIST (line): placing the boat at the end of the line to continue the test");
                PlaceSub(rb, b, Quaternion.LookRotation(dir));
                yield return Wait(0.5f);
                sailed = true;
            }
        }

        /// <summary>Along the route lights lamp by lamp, 12 m over each lamp's head (the line between two lamps follows the
        /// seabed far better than one line from end to end), outbound from <paramref name="from"/> or home to it.</summary>
        private IEnumerator SailAlongLamps(RouteLights line, Vector3 laneEnd, bool outbound)
        {
            var points = new System.Collections.Generic.List<Vector3>();
            for (int k = 0; k < line.LampCount; k++) points.Add(line.LampPosition(k) + Vector3.up * 12f);
            if (outbound) points.Insert(0, laneEnd);
            else
            {
                points.Reverse();
                points.Add(laneEnd);
            }

            for (int i = 0; i + 1 < points.Count && sailed; i++) yield return SailLine(points[i], points[i + 1], 5.5f, 99f, 9f, 60f);
        }

        private void SetKey(Key key, bool down)
        {
            bool isDown = held.Contains(key);
            if (down == isDown) return;
            if (down) Hold(key);
            else Release(key);
        }

        // ------------------------------------------------------------------ milestone 2 shots (opt-in, subgame.m2tag)

        private string M2Dir()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Milestones", "M2_Screenshots", m2Tag);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private IEnumerator M2Shot(string name)
        {
            if (string.IsNullOrEmpty(m2Tag)) yield break;
            yield return Wait(0.3f);
            yield return ShotTo(Path.Combine(M2Dir(), name + ".jpg"));
        }

        private IEnumerator M2ThirdPerson(string name, Transform anchor, Vector3 localCam, Vector3 localLook)
        {
            DiverController d = DiverController.Local;
            if (d == null || d.Animation == null || d.PlayerCamera == null) yield break;
            d.Animation.DebugThirdPerson(true);
            yield return M2Free(name, anchor.TransformPoint(localCam), anchor.TransformPoint(localLook));
            d.Animation.DebugThirdPerson(false);
        }

        /// <summary>Animation evidence: eight side-on frames, 0.15 s apart, of the diver walking in lead boots toward a
        /// point (a camera 2.6 m to the diver's right, following).</summary>
        private IEnumerator M2WalkStrip(string name, Vector3 toward)
        {
            DiverController d = DiverController.Local;
            if (d == null || d.Animation == null || d.PlayerCamera == null) yield break;
            d.Animation.DebugThirdPerson(true);
            GameObject camGo = Instantiate(d.PlayerCamera.gameObject);
            foreach (AudioListener l in camGo.GetComponentsInChildren<AudioListener>()) Destroy(l);
            foreach (MonoBehaviour mb in camGo.GetComponents<MonoBehaviour>()) if (mb.GetType().Name == "CameraRig") Destroy(mb);
            camGo.transform.SetParent(null);
            Camera cam = camGo.GetComponent<Camera>();
            cam.enabled = true;
            cam.depth = 100;
            cam.fieldOfView = 45f;
            Vector3 dir = toward - d.Position;
            dir.y = 0f;
            dir.Normalize();
            Hold(Key.W);
            float steer = 0f;
            for (int i = 0; i < 14; i++)
            {
                Vector3 fwd = d.transform.forward;
                fwd.y = 0f;
                steer = Vector3.SignedAngle(fwd, dir, Vector3.up);
                MouseDelta(new Vector2(Mathf.Clamp(steer * 0.5f, -20f, 20f) / 0.09f, 0f));
                yield return null;
            }

            yield return Wait(0.8f);
            // Review lighting (animation evidence, not a mood shot): a soft key from the camera's side so the legs read.
            var key = new GameObject("StripKeyLight").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.1f;
            key.color = new Color(0.85f, 0.92f, 1f);
            key.shadows = LightShadows.None;
            key.transform.rotation = Quaternion.LookRotation(-Vector3.Cross(Vector3.up, dir) + Vector3.down * 0.6f + dir * 0.3f);
            for (int f = 0; f < 8; f++)
            {
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                cam.transform.SetPositionAndRotation(d.Position + side * 2.6f + Vector3.up * 1.0f, Quaternion.LookRotation(d.Position + Vector3.up * 0.9f - (d.Position + side * 2.6f + Vector3.up * 1.0f)));
                yield return ShotTo(Path.Combine(M2Dir(), $"{name}_{f}.jpg"));
                yield return Wait(0.15f);
            }

            Release(Key.W);
            Destroy(key.gameObject);
            Destroy(camGo);
            d.Animation.DebugThirdPerson(false);
            yield return Wait(0.3f);
        }

        /// <summary>A milestone 2 shot from a copy of the player's camera placed anywhere.</summary>
        private IEnumerator M2Free(string name, Vector3 position, Vector3 look)
        {
            if (string.IsNullOrEmpty(m2Tag)) yield break;
            yield return FreeShot(Path.Combine(M2Dir(), name + ".jpg"), position, look);
        }

        /// <summary>A shot from a copy of the player's camera (same pipeline, same water) placed anywhere.</summary>
        private IEnumerator FreeShot(string path, Vector3 position, Vector3 look)
        {
            DiverController d = DiverController.Local;
            if (d == null || d.PlayerCamera == null) yield break;
            GameObject camGo = Instantiate(d.PlayerCamera.gameObject);
            foreach (AudioListener l in camGo.GetComponentsInChildren<AudioListener>()) Destroy(l);
            foreach (Light l in camGo.GetComponentsInChildren<Light>()) Destroy(l);
            foreach (MonoBehaviour mb in camGo.GetComponents<MonoBehaviour>()) if (mb.GetType().Name == "CameraRig") Destroy(mb);
            camGo.transform.SetParent(null);
            Camera cam = camGo.GetComponent<Camera>();
            cam.enabled = true;
            cam.depth = 100;
            cam.fieldOfView = 60f;
            for (int i = 0; i < 3; i++)
            {
                cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position, Vector3.up));
                yield return null;
            }

            yield return ShotTo(path);
            Destroy(camGo);
        }
    }
}
#endif
