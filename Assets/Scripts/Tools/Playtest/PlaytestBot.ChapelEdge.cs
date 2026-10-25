#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame.Playtest
{
    /// <summary>
    /// Milestone 2's edge cases (improvement pass 1), on real input where a player could do them. The boat is placed beside
    /// the quay instead of sailed there (the `chapel` scenario sails it): the hatch under way, the valve spammed, the
    /// hatch's doorway when it shuts, off the quay's edge into the berth and back, down the shelf's lip and back, scrap
    /// dropped on the seabed, and loot left in the ruin at the dock. Getting stuck is reported, not assisted.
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
            bool bothOpen = false;
            float t;
            yield return LookAtPoint(AimPoint(valve), 0.6f);
            for (int i = 0; i < 8; i++)
            {
                yield return Tap(Key.E);
                for (t = 0f; t < 0.12f; t += Time.deltaTime)
                {
                    bothOpen |= inner.OpenFraction > 0.001f && hatch.OpenFraction > 0.001f;
                    yield return null;
                }
            }

            Log($"  after eight presses of the valve in a second: {airlock.Phase} at {airlock.Level:0.00}");
            Check(!bothOpen && !hatch.TargetOpen && !inner.TargetOpen, "the valve spammed under way: both doors stay shut");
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
            Check(back, "down the shelf's lip and back up in lead boots");
            if (!back) d.DebugTeleportWorld(north, north + Vector3.back);
            navAssist = true;

            // ---- a light piece from the nave, carried out and set down at the quay's edge facing the boat (pass 1, R1-2: it
            // went through the hull into the berth)
            yield return WalkPath(new[] { C(0f, -12f), C(0f, -4.6f), C(0f, 0.45f), C(0.25f, 3f) }, 0.5f);
            ScrapPickup piece = ChapelLoot().Where(p => p.Item != null && !p.Item.TwoHanded && InChapel(p.transform.position, -4f, 4f, 0.9f, 20.9f))
                .OrderBy(p => Mathf.Abs(chapelRoot.InverseTransformPoint(p.transform.position).x)).FirstOrDefault();
            if (piece != null)
            {
                float pieceZ = Mathf.Clamp(chapelRoot.InverseTransformPoint(piece.transform.position).z, 3f, 20f);
                yield return WalkTo(C(0.3f, pieceZ), 0.45f, 40f);
                yield return Collect(piece, "a piece to drop outside");
                yield return WalkPath(new[] { C(0.3f, pieceZ), C(0.25f, 3f), C(0f, 0.45f), C(0f, -1.8f), C(0f, -4.6f), C(0f, -12f), C(0.2f, -17.4f), C(0.3f, -21f) }, 0.5f);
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
            else
            {
                Log("no light piece in the nave this roll");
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

            // ---- lock in, lift the anchor, home: the dock clears what was left at the chapel
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-1.2f, -0.8f, 0.3f)), 0.4f, 12f);
            SubLever hatchLever = Lever(SubLever.Kind.Hatch);
            yield return Press(hatchLever != null ? (Component)hatchLever : OpenLeaf(hatch), "shut the outer hatch", hatch);
            yield return Wait(1.8f);
            Check(!hatch.TargetOpen, "the outer hatch is shut");
            yield return Press(valve, "drain");
            for (t = 0f; t < 14f && airlock.Phase != AirlockPhase.Dry; t += Time.deltaTime) yield return null;
            yield return Press(handle, "open the inner door");
            yield return Wait(1.4f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.82f, -0.8f, 0.3f)), 0.4f, 12f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 4.6f)), 0.45f, 12f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.6f, -0.8f, 6.9f)), 0.45f, 12f);
            yield return TrySit("edge sit 3");
            // A dry tank at the collar: the held C lifts the anchor (hatch sealed first, divers counted), not the tow beacon
            // (pass 1, R1-1).
            float fuelBefore = session.State.subFuel;
            session.State.subFuel = 0f;
            yield return Wait(0.6f);
            Check(!sub.CanCallTow, "moored with a dry tank, the tow beacon waits for the anchor");
            yield return HoldFor(2.0f, Key.C);
            for (t = 0f; t < 12f && sub.IsHeldByCollar; t += Time.deltaTime) yield return null;
            Check(!sub.IsHeldByCollar && !sub.IsDocking && !sub.IsDocked, "holding C lifts the anchor and fires no tow");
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
