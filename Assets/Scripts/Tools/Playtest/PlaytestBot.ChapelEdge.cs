#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame.Playtest
{
    /// <summary>
    /// Milestone 2's edge cases (improvement passes 1 and 2), on real input where a player could do them. The boat is placed
    /// beside the quay instead of sailed there (the `chapel` scenario sails it): the airlock spammed under way and moored,
    /// the hatch under way, off the quay's edge into the berth and back, down the shelf's lip and back, scrap set down
    /// against the rood screen and at the quay's edge facing the boat, the bell's hole, the hatch's doorway, a dry tank at
    /// the collar with the hatch standing open, and loot left in the ruin at the dock. Getting stuck is reported, not
    /// assisted. The bot is the host, so the server's checks on other peers' requests (D-120, the stale door press) don't
    /// run here: they are covered by reading and the rules' tests.
    /// </summary>
    public partial class PlaytestBot
    {
        private IEnumerator ChapelEdgeScenario()
        {
            DiverController d = DiverController.Local;
            GameSession session = GameSession.Instance;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameConfig config = session.Config;
            DiverInteractor it = d.GetComponent<DiverInteractor>();
            SubAirlock airlock = sub.GetComponentInChildren<SubAirlock>(true);
            AirlockValve valve = sub.GetComponentInChildren<AirlockValve>(true);
            GameObject site = GameObject.Find("OpenWater/SunkenChapel");
            chapelRoot = site != null ? site.transform : null;
            MapDefinition chapel = config.Maps.FirstOrDefault(m => m != null && m.Id == "map_chapel");
            StationTerminal board = Terminal(TerminalKind.ExpeditionBoard);
            if (!Check(airlock != null && valve != null && chapelRoot != null && chapel != null && board != null, "the airlock, the chapel and the board are there")) yield break;
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            SubDoor inner = airlock.InnerDoor, hatch = airlock.OuterHatch;
            SubDoorHandle handle = sub.GetComponentsInChildren<SubDoorHandle>(true).FirstOrDefault(h => h.Door == inner);
            SetGameView(1920, 1080);

            // ---- plot the chapel and launch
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
            if (!Check(marker != null && marker.HasCollar, "the chapel is plotted")) yield break;
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("edge sit");
            yield return HoldFor(0.9f, Key.C);
            if (sub.IsDocked && !sub.IsReleasePending)
            {
                yield return Wait(0.3f);
                yield return HoldFor(0.9f, Key.C);
            }

            yield return WaitLaunched(sub);
            if (!Check(!sub.IsDocked && !sub.IsLaunching, "launched")) yield break;
            Vector3 moored = marker.MooredPosition;
            Quaternion mooredRot = marker.MooredRotation;

            // ---- under way beside the quay (placed): the valve spammed, the hatch sealed
            PlaceSub(rb, moored + mooredRot * new Vector3(4f, 0f, -3f), mooredRot);
            yield return Wait(1.0f);
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            yield return IntoAirlock(sub, inner, handle);
            float t;
            SubLever hatchLever = Lever(SubLever.Kind.Hatch);
            Component hatchControl = hatchLever != null ? (Component)hatchLever : OpenLeaf(hatch);
            float hatchMoved = 0f;
            for (int i = 0; i < 8; i++)
            {
                yield return LookAtPoint(AimPoint(i % 2 == 0 ? valve : hatchControl), 1.5f, 0.4f);
                yield return Tap(Key.E);
                for (t = 0f; t < 0.12f; t += Time.deltaTime)
                {
                    hatchMoved = Mathf.Max(hatchMoved, hatch.OpenFraction);
                    yield return null;
                }
            }

            Log($"  after the valve and the hatch's lever pressed in turn eight times: {airlock.Phase} at {airlock.Level:0.00}, the hatch opened at most {hatchMoved:0.000}");
            Check(hatchMoved <= 0.001f && !hatch.TargetOpen && !inner.TargetOpen, "the valve and the hatch spammed under way: the hatch never moves, the inner door stays shut");
            yield return LookAtPoint(AimPoint(valve), 0.6f);
            if (airlock.Phase != AirlockPhase.Flooding && airlock.Phase != AirlockPhase.Flooded)
            {
                yield return Wait(0.5f);
                yield return Press(valve, "flood");
            }

            for (t = 0f; t < 16f && airlock.Phase != AirlockPhase.Flooded; t += Time.deltaTime) yield return null;
            yield return LookAtPoint(AimPoint(hatch));
            Log($"  under way and flooded, the hatch says '{(it.HasTarget ? it.Prompt : "none")}'");
            Check(it.HasTarget && it.Prompt.Contains("under way"), "under way and flooded, the hatch says it stays sealed");
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            Check(!hatch.TargetOpen, "and it stays shut");

            // ---- moor, then lock out onto the quay
            yield return Press(valve, "drain");
            for (t = 0f; t < 14f && airlock.Phase != AirlockPhase.Dry; t += Time.deltaTime) yield return null;
            yield return Press(handle, "open the inner door");
            yield return Wait(1.4f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.82f, -0.8f, 0.3f)), 0.4f, 12f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 4.6f)), 0.45f, 12f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.6f, -0.8f, 6.9f)), 0.45f, 12f);
            yield return TrySit("edge sit 2");
            PlaceSub(rb, moored + mooredRot * new Vector3(4f, 0f, 0f), mooredRot);
            yield return Wait(1.0f);
            yield return HoldFor(0.9f, Key.C);
            for (t = 0f; t < 16f && !sub.IsMoored; t += Time.deltaTime) yield return null;
            if (!Check(sub.IsMoored, "moored")) yield break;
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            yield return IntoAirlock(sub, inner, handle);
            // ---- moored, where the hatch may open: the valve, the inner door's handle and the hatch's lever pressed in turn,
            //      twelve presses in about five seconds, then the lock left to settle. Both doors are never open at once.
            Component[] spam = { valve, handle, hatchControl };
            bool bothOpen = false;
            for (int i = 0; i < 12; i++)
            {
                yield return LookAtPoint(AimPoint(spam[i % 3]), 1.5f, 0.4f);
                yield return Tap(Key.E);
                for (t = 0f; t < 0.15f; t += Time.deltaTime)
                {
                    bothOpen |= inner.OpenFraction > 0.001f && hatch.OpenFraction > 0.001f;
                    yield return null;
                }
            }

            for (t = 0f; t < 16f && (airlock.Phase == AirlockPhase.Flooding || airlock.Phase == AirlockPhase.Draining
                     || Mathf.Abs(inner.OpenFraction - (inner.TargetOpen ? 1f : 0f)) > 0.001f || Mathf.Abs(hatch.OpenFraction - (hatch.TargetOpen ? 1f : 0f)) > 0.001f); t += Time.deltaTime)
            {
                bothOpen |= inner.OpenFraction > 0.001f && hatch.OpenFraction > 0.001f;
                yield return null;
            }

            Log($"  moored, twelve presses of the valve, the inner door and the hatch: {airlock.Phase}, inner {(inner.TargetOpen ? "open" : "shut")}, hatch {(hatch.TargetOpen ? "open" : "shut")}");
            Check(!bothOpen, "the airlock spammed while moored (valve, inner door, hatch): never both doors open");
            // Back to a known state for the lockout: the hatch shut, the lock dry, the inner door shut.
            if (hatch.TargetOpen)
            {
                yield return Press(hatchControl, "shut the hatch", hatch);
                yield return Wait(1.8f);
            }

            if (airlock.Phase == AirlockPhase.Flooded)
            {
                yield return Press(valve, "drain");
                for (t = 0f; t < 16f && airlock.Phase != AirlockPhase.Dry; t += Time.deltaTime) yield return null;
            }

            if (inner.TargetOpen)
            {
                yield return Press(handle, "shut the inner door");
                yield return Wait(1.6f);
            }

            yield return Press(valve, "flood");
            for (t = 0f; t < 16f && airlock.Phase != AirlockPhase.Flooded; t += Time.deltaTime) yield return null;
            yield return Press(hatch, "open the hatch");
            yield return Wait(1.8f);
            Vector3 doorstep = sub.transform.TransformPoint(new Vector3(-3.75f, -0.8f, 0.3f));
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-2.3f, -0.8f, 0.3f)), 0.35f, 8f);
            yield return WalkTo(doorstep + (doorstep - sub.transform.position).normalized * 1.2f, 0.4f, 10f);
            if (!Check(d.CurrentInterior == null && d.IsWeighted, "out on the quay in lead boots")) yield break;
            float deck = d.Position.y;

            // ---- off the quay's edge into the berth, and the way back (no assists: a stuck diver is the finding)
            navAssist = false;
            Vector3 quayFace = moored + mooredRot * new Vector3(-3.05f, 0f, 0f);   // the quay's face, beside the boat
            Vector3 alongQuay = mooredRot * Vector3.forward;
            Vector3 offEdge = quayFace - alongQuay * 15f;                         // the quay's south end, clear of the boat
            yield return WalkTo(offEdge - (mooredRot * Vector3.right) * 1.2f, 0.5f, 40f);
            yield return WalkTo(offEdge + (mooredRot * Vector3.right) * 2.5f, 0.5f, 15f);
            for (t = 0f; t < 6f && !d.IsGrounded; t += Time.deltaTime) yield return null;
            float berth = d.Position.y;
            Log($"  off the quay's edge: landed {deck - berth:0.0} m down at {Fmt(d.Position)}");
            Check(deck - berth > 3f, "walking off the quay's edge drops a diver into the berth");
            // A player's way back: along the quay's face, past its south end, up the berth's ramp to where its bank meets
            // the terrace, and onto it.
            float t0 = Time.time;
            yield return WalkTo(offEdge - alongQuay * 21f + (mooredRot * Vector3.right) * 1.5f, 0.6f, 90f);
            yield return WalkTo(offEdge - alongQuay * 21f - (mooredRot * Vector3.right) * 6f, 0.6f, 60f);
            bool back = d.Position.y > deck - 0.8f;   // up on the terrace (south of it the ground rises a little)
            Log($"  the way back from the berth: {(back ? "up" : "not up")} after {Time.time - t0:0} s at {Fmt(d.Position)}");
            Check(back, "from the berth a diver can walk back up onto the terrace");
            if (!back) d.DebugTeleportWorld(offEdge - (mooredRot * Vector3.right) * 2f, offEdge);
            yield return Wait(0.5f);

            // ---- the shelf's lip to the north (the terrace ends at z 448 and falls at about 32 degrees): down and back
            Vector3 north = new Vector3(50f, deck, 444f);
            yield return WalkPath(new[] { new Vector3(52f, deck, 428f), north }, 0.6f);
            yield return WalkTo(new Vector3(50f, deck, 458f), 0.6f, 60f);
            float low = d.Position.y;
            yield return WalkTo(north, 0.6f, 90f);
            back = d.Position.y > deck - 1.0f;
            Log($"  down the shelf's lip {deck - low:0.0} m and back: {(back ? "up" : "not up")} at {Fmt(d.Position)}");
            Check(deck - low > 3f && back, "down the shelf's lip (at least 3 m) and back up in lead boots");
            if (!back) d.DebugTeleportWorld(north, north + Vector3.back);
            navAssist = true;

            // ---- a light piece from the nave: set down facing the rood screen, then carried out and set down at the quay's edge
            // facing the boat (pass 1, R1-2: it went through the hull into the berth)
            yield return WalkPath(new[] { C(0f, -12f), C(0f, -4.6f), C(0f, 0.45f), C(0.25f, 3f) }, 0.5f);
            ScrapPickup piece = ChapelLoot().Where(p => p.Item != null && !p.Item.TwoHanded && InChapel(p.transform.position, -4f, 4f, 0.9f, 20.9f))
                .OrderBy(p => Mathf.Abs(chapelRoot.InverseTransformPoint(p.transform.position).x)).FirstOrDefault();
            if (piece == null)
            {
                // The roll left no light piece in the nave: lay one in the aisle, so the drops always run (pass 2, R2-4).
                ItemDefinition kind = config.Items.FirstOrDefault(i => i != null && !i.TwoHanded && i.WorldPrefab != null && i.Id.Contains("chalice"))
                    ?? config.Items.FirstOrDefault(i => i != null && !i.TwoHanded && i.WorldPrefab != null);
                session.ServerSpawnScrap(new CarriedItem(config.IndexOfItem(kind), 30), C(0.3f, 6f, 0.4f), Quaternion.identity);
                yield return Wait(1.2f);
                piece = ChapelLoot().OrderBy(p => (p.transform.position - C(0.3f, 6f)).sqrMagnitude).FirstOrDefault();
                Log("  no light piece in the nave this roll: one laid in the aisle");
            }

            if (Check(piece != null, "a light piece in the nave to set down"))
            {
                float pieceZ = Mathf.Clamp(chapelRoot.InverseTransformPoint(piece.transform.position).z, 3f, 20f);
                yield return WalkTo(C(0.3f, pieceZ), 0.45f, 40f);
                yield return Collect(piece, "a piece to set down");
                // Facing the rood screen's panelling from 0.65 m, in a bay still standing (x -1.65 to -0.75; the end bay past it
                // has fallen): a step ahead is over the chancel's floor, behind 15 cm of wood, so only the line-of-sight test
                // keeps the piece in the nave (the quay's edge below is the ground test).
                yield return WalkPath(new[] { C(0.3f, Mathf.Max(pieceZ, 16.6f)), C(-1.0f, 18.6f) }, 0.4f);
                yield return WalkTo(C(-1.2f, 19.9f), 0.25f, 10f);
                yield return LookAtPoint(C(-1.2f, 20.6f, 0.9f), 1.5f);
                int lyingNave = ChapelLoot().Length;
                yield return Tap(Key.G);
                yield return Wait(1.5f);
                ScrapPickup atScreen = ChapelLoot().OrderBy(p => (p.transform.position - d.Position).sqrMagnitude).FirstOrDefault();
                Vector3 laid = atScreen != null ? chapelRoot.InverseTransformPoint(atScreen.transform.position) : Vector3.one * 99f;
                Log($"  set down facing the rood screen from {Fmt(chapelRoot.InverseTransformPoint(d.Position))} (the chapel's frame): the piece lies at {Fmt(laid)}");
                Check(ChapelLoot().Length == lyingNave + 1 && laid.z < 20.45f && Mathf.Abs(laid.y) < 0.4f,
                    "G facing the rood screen lays the piece in the nave, not through the screen into the chancel");
                if (atScreen != null)
                {
                    // A step back off it first: at the diver's feet it is below what the view can look down to, and the
                    // walk-up had no side to come from (the PlayMode run walked into the screen and never saw it).
                    yield return WalkTo(C(-1.2f, 18.6f), 0.3f, 8f);
                    yield return Collect(atScreen, "the piece again");
                }
                yield return WalkPath(new[] { C(-1.0f, 18.6f), C(0.3f, 16.6f), C(0.35f, 12.9f), C(0.3f, 8f), C(0.25f, 3f), C(0f, 0.45f), C(0f, -1.8f), C(0f, -4.6f),
                    C(0f, -12f), C(0.2f, -17.4f), C(0.3f, -21f) }, 0.5f);
                Vector3 edge = quayFace + (mooredRot * Vector3.right) * -0.45f - alongQuay * 2.3f;   // the deck's edge beside the hull, off the landing stage
                yield return WalkTo(edge - (mooredRot * Vector3.right) * 1.5f, 0.4f, 30f);
                yield return WalkTo(edge, 0.3f, 10f);
                yield return LookAtPoint(edge + (mooredRot * Vector3.right) * 4f + Vector3.up * 1.2f, 1.5f);
                int lying = ChapelLoot().Length;
                yield return Tap(Key.G);
                yield return Wait(1.5f);
                ScrapPickup dropped = ChapelLoot().OrderBy(p => (p.transform.position - d.Position).sqrMagnitude).FirstOrDefault();
                float below = dropped != null ? deck - dropped.transform.position.y : 99f;
                Log($"  set down facing the hull from {Fmt(d.Position)}: the piece lies {below:0.00} m below the deck at {(dropped != null ? Fmt(dropped.transform.position) : "-")}");
                Check(ChapelLoot().Length == lying + 1 && Mathf.Abs(below) < 0.5f, "G at the quay's edge facing the boat lays the piece on the deck, not through the hull into the berth");
            }

            // ---- through the bell's hole in the chancel floor, then off the bell, round the pier and up the crypt stair
            yield return WalkPath(new[] { C(0f, -4.6f), C(0f, 0.45f), C(0.25f, 3f), C(0.3f, 8f), C(0.35f, 12.9f), C(0.3f, 16.6f), C(0.2f, 19.6f), C(0f, 20.7f), C(0.4f, 24.5f) }, 0.5f);
            navAssist = false;
            yield return WalkTo(C(1.6f, 27.6f), 0.3f, 15f);
            for (t = 0f; t < 4f && d.Position.y > chapelRoot.position.y - 1.0f; t += Time.deltaTime) yield return null;
            bool fell = d.Position.y < chapelRoot.position.y - 1.0f;
            Log($"  over the bell's hole: {(fell ? "fell into the crypt" : "stayed on the floor")} at {Fmt(d.Position)}");
            if (fell)
            {
                yield return WalkPath(new[] { C(1.5f, 25.9f), C(-0.9f, 25.8f), C(-0.9f, 27.3f), C(-2.3f, 27.2f), C(-2.3f, 22.6f), C(-2.25f, 21.95f), C(-1.2f, 21.95f) }, 0.35f);
                Check(d.Position.y > chapelRoot.position.y + 0.2f, "fallen through the bell's hole, a diver walks off the bell and back up the crypt stair");
            }

            navAssist = true;
            yield return WalkPath(new[] { C(0f, 22.0f), C(0f, 20.7f), C(0.2f, 19.6f), C(0.3f, 16.6f), C(0.35f, 12.9f), C(0.3f, 8f), C(0.25f, 3f), C(0f, 0.45f),
                C(0f, -1.8f), C(0f, -4.6f), C(0f, -12f), C(0.2f, -17.4f), C(0.3f, -21f) }, 0.5f);

            // ---- in and out through the open hatch twice: handed over both ways, never caught in the doorway
            int left = ChapelLoot().Length;
            Vector3 outside = doorstep + (doorstep - sub.transform.position).normalized * 1.2f;
            Vector3 inside = sub.transform.TransformPoint(new Vector3(-2.3f, -0.8f, 0.3f));
            bool handoffs = true;
            for (int k = 0; k < 2; k++)
            {
                yield return WalkTo(outside, 0.4f, 60f);
                handoffs &= arrived && d.CurrentInterior == null;
                yield return WalkTo(inside, 0.35f, 12f);
                handoffs &= arrived && d.CurrentInterior != null;
            }

            Check(handoffs, "in and out through the open hatch twice: handed over both ways, never caught in the doorway");

            // ---- the hatch's doorway: a press to shut it from the doorway is refused, and says why; clear of it, it shuts.
            //      (Only the boat's own closes, the anchor's and the launch's seal, wait for the doorway to clear.)
            for (t = 0f; t < 8f && !hatch.Obstructed; t += Time.deltaTime)
            {
                Vector3 toward = outside - d.Position;
                toward.y = 0f;
                yield return LookAtPoint(d.CameraTransform.position + toward.normalized * 3f, 3f, 0.2f);
                Hold(Key.W);
                yield return null;
                Release(Key.W);
            }

            Check(hatch.Obstructed, "standing in the hatch's doorway");
            int toastsBefore = toasts.Count;
            yield return Press(hatchControl, "shut the hatch from the doorway", hatch);
            yield return Wait(1.5f);
            bool told = toasts.Skip(toastsBefore).Any(m => m.Contains("hatchway"));
            Log($"  shut from the doorway: open {hatch.OpenFraction:0.00}, obstructed {hatch.Obstructed}, told {told}");
            Check(hatch.OpenFraction > 0.95f && told, "a diver in the doorway keeps the hatch open, and the press says someone is in the hatchway");
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-1.2f, -0.8f, 0.3f)), 0.4f, 12f);
            yield return Press(hatchControl, "shut the hatch, clear of the doorway", hatch);
            for (t = 0f; t < 4f && hatch.OpenFraction > 0.001f; t += Time.deltaTime) yield return null;
            Check(hatch.OpenFraction <= 0.001f, "clear of the doorway, the same press shuts it");

            // ---- a dry tank at the collar with the hatch standing open and a crewmate at the helm (pass 1, R1-1, in the
            //      state co-op reaches: solo, the pilot can't be at the helm with the hatch open). Held C lifts the anchor,
            //      sealing the hatch first, never the tow beacon; kept held through the lift (8 s) it fires nothing more (pass 2, R2-1).
            yield return Press(hatchControl, "open the hatch again", hatch);
            yield return Wait(1.8f);
            Check(hatch.TargetOpen && airlock.Phase == AirlockPhase.Flooded, "the hatch stands open on the flooded airlock");
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("edge sit 3");
            // The anchor's lift needs the helm (D-122): stood up from while the lift seals the hatch, the anchor stays down.
            yield return HoldFor(0.9f, Key.C);
            SubmarineVessel.AnchorState lift = sub.Anchor;
            yield return Tap(Key.E);
            yield return Wait(2.0f);
            Log($"  stood up from the helm mid-lift ({lift}): {sub.Anchor}, the hatch {hatch.OpenFraction:0.00} open");
            Check((lift == SubmarineVessel.AnchorState.Sealing || lift == SubmarineVessel.AnchorState.Lifting) && sub.IsMoored && !d.IsSeated,
                "left alone while the lift seals the hatch, the anchor stays down (D-122)");
            // The hatch open again from the airlock, and a crewmate back at the helm.
            d.DebugTeleportIntoSubmarine(new Vector3(-1.5f, -0.8f, 0.3f));
            yield return Wait(0.5f);
            if (!hatch.TargetOpen)
            {
                yield return Press(hatchControl, "open the hatch once more", hatch);
                yield return Wait(1.8f);
            }

            Check(hatch.TargetOpen, "moored again, the hatch opens from the airlock");
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("edge sit 4");
            float fuelBefore = session.State.subFuel;
            session.State.subFuel = 0f;
            yield return Wait(0.6f);
            Check(!sub.CanCallTow, "moored with a dry tank, the tow beacon waits for the anchor");
            float hatchAtLift = -1f;
            bool reMoored = false;
            Hold(Key.C);
            for (t = 0f; t < 8f; t += Time.deltaTime)
            {
                if (hatchAtLift < 0f && sub.Anchor == SubmarineVessel.AnchorState.Lifting) hatchAtLift = hatch.OpenFraction;
                reMoored |= hatchAtLift >= 0f && !sub.IsAnchoring && sub.IsHeldByCollar;
                yield return null;
            }

            Release(Key.C);
            for (t = 0f; t < 12f && sub.IsHeldByCollar; t += Time.deltaTime)
            {
                if (hatchAtLift < 0f && sub.Anchor == SubmarineVessel.AnchorState.Lifting) hatchAtLift = hatch.OpenFraction;
                yield return null;
            }

            Log($"  C held 8 s at the collar, dry, the hatch open: the hatch was {hatchAtLift:0.000} open when the anchor came up; {SubState()}");
            Check(hatchAtLift >= 0f && hatchAtLift <= 0.001f, "the anchor comes up only once the open hatch is shut and sealed");
            Check(!sub.IsHeldByCollar && !sub.IsDocking && !sub.IsDocked && !reMoored, "C held through the lift: the anchor comes up once, and no tow fires");
            Check(sub.CanCallTow, "free of the collar with a dry tank, the beacon is offered");
            session.State.subFuel = fuelBefore;
            yield return Wait(0.6f);
            DockingPort port = DockingPort.FindNearest(sub.transform.position, float.MaxValue);
            PlaceSub(rb, port.DockedPosition + new Vector3(0f, -9.3f, 1.5f), port.DockedRotation);
            for (t = 0f; t < 40f && !sub.IsDocked; t += Time.deltaTime) yield return null;
            Check(sub.IsDocked, "docked");
            yield return Wait(1.0f);
            Check(left > 0 && ChapelLoot().Length == 0, $"docking cleared the {left} pieces left at the chapel, the dropped one with them");
        }

        /// <summary>From the helm (standing) to inside the airlock with the inner door shut behind.</summary>
        private IEnumerator IntoAirlock(SubmarineVessel sub, SubDoor inner, SubDoorHandle handle)
        {
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 4.6f)), 0.45f, 12f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.82f, -0.8f, 0.3f)), 0.4f, 12f);
            if (!inner.TargetOpen)
            {
                yield return Press(inner, "open the inner door");
                yield return Wait(1.6f);
            }

            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-1.5f, -0.8f, 0.3f)), 0.3f, 8f);
            yield return Press(handle, "shut the inner door");
            yield return Wait(1.6f);
        }
    }
}
#endif
