#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame.Playtest
{
    /// <summary>
    /// Milestone 4, improvement pass 1: the Congregation's edge cases on real input (the keys, the lamp turned with the
    /// mouse). The boat is placed in the collar's window instead of sailed there (the congregation scenario's way).
    /// <list type="bullet">
    /// <item>The pouch: a flare refused in the station's air; the strike's pace (three presses, one flare); an empty pouch;
    /// no refill in a stale cabin, then a refill, said, when the banks have air (R1-7, P1-5).</item>
    /// <item>The wake: the Stir's time on site to Uneasy, the bell (P1-1).</item>
    /// <item>A kneeler rises when it first moves (R1-8).</item>
    /// <item>The rood screen: a figure behind its tracery, lit through it, is held; every line the lamp has to it crosses a
    /// standing bay's open tracery (R1-1; pass 2, R2-7).</item>
    /// <item>Two figures in the aisle: a held one at the lamp's reach can't be shoved by an unlit one set against it from
    /// behind (R1-3; pass 2, R2-6, R2-13).</item>
    /// <item>The server's step with every figure awake, measured (pass 2, P2-2).</item>
    /// <item>A flare holds out to its light's reach, and while it gives any light (R1-4).</item>
    /// <item>The pouch's flares over a quit at sea: none lost (R1-2).</item>
    /// </list>
    /// Making figures live, waking them and standing them somewhere (ChapelCongregation's debug calls) is test setup.
    /// </summary>
    public partial class PlaytestBot
    {
        private IEnumerator CongregationEdgeScenario()
        {
            DiverController d = DiverController.Local;
            GameSession session = GameSession.Instance;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameConfig config = session.Config;
            SubAirlock airlock = sub.GetComponentInChildren<SubAirlock>(true);
            AirlockValve valve = sub.GetComponentInChildren<AirlockValve>(true);
            GameObject site = GameObject.Find("OpenWater/SunkenChapel");
            chapelRoot = site != null ? site.transform : null;
            ChapelCongregation congregation = ChapelCongregation.Instance;
            DiverFlares pouch = d.GetComponent<DiverFlares>();
            StationTerminal supplies = Terminal(TerminalKind.Supplies);
            if (!Check(airlock != null && valve != null && chapelRoot != null && congregation != null && pouch != null && supplies != null,
                    "the airlock, the chapel, its Congregation, the pouch and the supplies terminal are there")) yield break;
            SetGameView(1920, 1080);
            yield return Wait(1.0f);
            int truss = IndexOfSpot(congregation, "FigureSpot_NaveTruss");
            int screen = IndexOfSpot(congregation, "FigureSpot_NaveScreen");
            int apse = IndexOfSpot(congregation, "FigureSpot_Apse");

            // ---- 1. the station: a bundle, the pouch takes four and says so; no flare in the station's air
            int heard = toasts.Count;
            yield return OpenTerminal(supplies);
            yield return Tap(Key.Digit2);
            yield return Wait(1.2f);
            yield return Tap(Key.Escape);
            float t;
            for (t = 0f; t < 3f && pouch.Pouch < config.FlarePouch; t += Time.deltaTime) yield return null;
            Check(pouch.Pouch == config.FlarePouch && toasts.Skip(heard).Any(m => m.StartsWith("The pouch takes 4 flares")),
                $"the pouch takes {pouch.Pouch} from the stores and says so (\"{toasts.Skip(heard).FirstOrDefault(m => m.StartsWith("The pouch"))}\")");
            heard = toasts.Count;
            yield return Tap(Key.F);
            yield return Wait(0.6f);
            Check(Flare.All.Count == 0 && pouch.Pouch == config.FlarePouch && toasts.Skip(heard).Any(m => m.StartsWith("Strike flares outside")),
                "F in the station's air: refused, said, nothing struck");

            // ---- 2. launch, moor; at the helm, a stale cabin doesn't fill the pouch, air in the banks does
            yield return QuitLaunch("edge");
            if (!quitReady) yield break;
            yield return QuitMoor();
            if (!quitReady) yield break;
            sub.DebugSetAir(0f);
            yield return Wait(1.0f);
            pouch.DebugFill(2);
            int stores = session.State.GetStoreCount(FlareModel.ItemId);
            yield return Wait(1.6f);
            Check(d.Breath.mode == BreathMode.Stale && pouch.Pouch == 2 && session.State.GetStoreCount(FlareModel.ItemId) == stores,
                $"in a stale cabin the pouch doesn't fill ({d.Breath.mode}, {pouch.Pouch} in it, {stores} in the stores)");
            heard = toasts.Count;
            sub.DebugSetAir(1f);
            for (t = 0f; t < 4f && pouch.Pouch < Mathf.Min(config.FlarePouch, 2 + stores); t += Time.deltaTime) yield return null;
            Check(pouch.Pouch == Mathf.Min(config.FlarePouch, 2 + stores) && toasts.Skip(heard).Any(m => m.StartsWith("The pouch takes")),
                $"with air in the banks it fills from the stores and says so ({pouch.Pouch} in it)");

            // ---- 3. the wake (P1-1)
            float wakeAt = 60f * CongregationRules.WakeMinutes(config.StirUneasy, config.StirPerMinute, congregation.Map.ThreatLevel,
                session.Difficulty != null ? session.Difficulty.MonsterAggression : 1f);
            Check(Mathf.Abs(congregation.WakeSeconds - wakeAt) < 1f && !congregation.Awake, $"asleep; they wake at {congregation.WakeSeconds / 60f:0.00} minutes on site");
            int woke = 0;
            System.Action onWoke = () => woke++;
            ChapelCongregation.Woke += onWoke;

            // ---- 4. out onto the quay; the strike's pace and an empty pouch
            Vector3 doorstep = Vector3.zero;
            yield return LockOutOntoTheQuay(sub, d, airlock, valve, s => doorstep = s);
            if (!Check(d.CurrentInterior == null && d.IsWeighted, "out of the hatch onto the quay")) yield break;
            pouch.DebugFill(4);
            yield return Wait(0.3f);
            for (int k = 0; k < 3; k++)
            {
                yield return Tap(Key.F);
                yield return Wait(0.15f);
            }

            yield return Wait(0.6f);
            Check(Flare.All.Count == 1 && pouch.Pouch == 3, $"three presses inside a second strike one flare ({Flare.All.Count} struck, {pouch.Pouch} left)");
            pouch.DebugFill(0);
            heard = toasts.Count;
            yield return Wait(1.3f);
            yield return Tap(Key.F);
            yield return Wait(0.6f);
            Check(Flare.All.Count == 1 && toasts.Skip(heard).Any(m => m.StartsWith("No flares in the pouch")), "with the pouch empty, F says so and strikes nothing");
            pouch.DebugFill(4);

            // ---- 5. a kneeler rises (R1-8): the figure before the rood screen, alone, the diver's back to it
            congregation.DebugMakeLive(screen);
            congregation.DebugWakeNow();
            yield return WalkPath(new[] { C(0.3f, -21f), C(0.2f, -17.4f), C(0f, -12f), C(0f, -4.6f), C(0f, -1.8f), C(0.2f, 1.5f) }, 0.5f);
            CongregationFigure kneeler = congregation.Figures[screen];
            Check(kneeler.RestPose == FigurePose.Kneeling && woke >= 1, $"the figure before the screen kneels, and the bell tolled when they woke ({woke})");
            yield return LookAtPoint(C(0f, -12f, 1.5f));
            for (t = 0f; t < 10f && !kneeler.HasMoved; t += Time.deltaTime) yield return null;
            yield return Wait(0.5f);
            Check(kneeler.HasMoved && kneeler.Pose != FigurePose.Kneeling, $"looked away from, it rises as it comes ({kneeler.RestPose} -> {kneeler.Pose})");
            yield return LookAtPoint(Chest(kneeler));
            for (t = 0f; t < 2f && !kneeler.HeldLastStep; t += Time.deltaTime) yield return null;
            Check(kneeler.HeldLastStep, "and the lamp holds it");

            // ---- 6. the rood screen (R1-1): a figure behind its tracery, lit through it. The diver stands before the screen's
            //         standing bay at x -1.2, past the pews, and looks at the figure before it is placed (pass 2, R2-7: from x
            //         -2.6 the line ran through the fallen end bay, open either way). Every line the lamp has to the figure must
            //         cross that bay's open tracery (between its posts, above the dado), which the old collider closed.
            congregation.DebugMakeLive(apse);
            congregation.DebugWakeNow();
            CongregationFigure behind = congregation.Figures[apse];
            Vector3 behindAt = C(-1.2f, 22.4f, 0.4f), standAt = C(-1.2f, 17.0f);
            d.DebugTeleportWorld(standAt, behindAt + Vector3.up * 1.4f);
            yield return Wait(0.5f);
            Check(congregation.DebugPlaceFigure(apse, behindAt, standAt), "a figure stood in the chancel behind the screen's standing bay");
            yield return LookAtPoint(behind.transform.position + Vector3.up * 1.4f);
            d.LampRay(out Vector3 lampAt, out _);
            int seenLines = 0, elsewhere = 0;
            var crossings = new System.Text.StringBuilder();
            Vector3 lampLocal = chapelRoot.InverseTransformPoint(lampAt);
            for (int i = 0; i < CongregationRules.SampleCount(behind.Pose); i++)
            {
                Vector3 sample = CongregationRules.SamplePoint(behind.Pose, i, behind.transform.position, behind.transform.forward);
                if (Physics.Linecast(lampAt, sample, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore))
                {
                    crossings.Append(" hidden;");
                    continue;
                }

                // Where the line crosses the screen's plane (chapel z 20.55), in the chapel's frame.
                Vector3 b = chapelRoot.InverseTransformPoint(sample);
                Vector3 at = Vector3.Lerp(lampLocal, b, (20.55f - lampLocal.z) / (b.z - lampLocal.z));
                bool inBay = at.x > -1.59f && at.x < -0.81f && at.y > 1.23f && at.y < 2.86f;
                seenLines++;
                if (!inBay) elsewhere++;
                crossings.Append($" x {at.x:0.00}, {at.y:0.00} m up{(inBay ? string.Empty : " (outside the bay's tracery)")};");
            }

            Log($"  behind the screen, the lamp's lines to its samples:{crossings}");
            Vector3 was = behind.transform.position;
            yield return Wait(2f);
            Check(seenLines > 0 && elsewhere == 0 && behind.HeldLastStep && Vector3.Distance(behind.transform.position, was) < 0.01f,
                $"lit only through the standing bay's tracery ({seenLines} lines seen, {elsewhere} elsewhere), it is held ({Vector3.Distance(behind.transform.position, was) * 100f:0.0} cm in 2 s)");

            // ---- 7. two figures (R1-3) in the aisle between the pews (pass 2, R2-6: in the open the back one stopped 0.7 m
            //         short and never touched it): the front one held where the lamp's reach just takes it; the back one set
            //         against it from behind (0.55 m, inside their 0.6 m: the contact is the test's start, R2-13), beyond the
            //         reach and unlit, walking on toward the diver. The crowd pushes overlapping figures apart, which is what
            //         shoved a held one before R1-3. Edging round the held one, the back one can come into the lamp's reach and
            //         be held too (the final run, after 1.2 s): the contact counts only while it is unlit, and when it is lit
            //         its nearest sample must be inside the reach of one of the beams.
            congregation.DebugMakeLive(truss, screen);
            congregation.DebugWakeNow();
            d.LampReach(out float lampRange, out _);
            d.DebugTeleportWorld(C(0f, 0.6f), C(0f, 14.4f, 1.2f));
            yield return Wait(0.5f);
            yield return LookAtPoint(C(0f, 14.4f, 1.15f));
            d.LampRay(out Vector3 lampFrom, out _);
            float lampZ = chapelRoot.InverseTransformPoint(lampFrom).z;
            congregation.DebugPlaceFigure(truss, C(0f, lampZ + lampRange - 0.35f), C(0f, 0.6f));
            congregation.DebugPlaceFigure(screen, C(0f, lampZ + lampRange + 0.2f), C(0f, 0.6f));
            CongregationFigure front = congregation.Figures[truss], back = congregation.Figures[screen];
            Vector3 frontAt = front.transform.position;
            float frontMoved = 0f, minGap = float.PositiveInfinity, against = 0f, litAt = -1f, litReach = 0f, litSide = 0f, litGap = 0f;
            bool frontHeld = true;
            for (t = 0f; t < 5f; t += Time.deltaTime)
            {
                yield return null;
                frontMoved = Mathf.Max(frontMoved, Vector3.Distance(front.transform.position, frontAt));
                frontHeld &= front.HeldLastStep;
                Vector3 backAt = back.transform.position;
                float gap = Vector3.ProjectOnPlane(backAt - front.transform.position, Vector3.up).magnitude;
                if (back.HeldLastStep)
                {
                    if (litAt < 0f)
                    {
                        // Where it was when a light first held it: its nearest sample to either of the lamp's beams.
                        litAt = t;
                        litGap = gap;
                        litSide = chapelRoot.InverseTransformPoint(backAt).x;
                        d.LampRay(out Vector3 ruleFrom, out _);
                        d.LampRayDrawn(out Vector3 drawnFrom, out _);
                        litReach = float.PositiveInfinity;
                        for (int i = 0; i < CongregationRules.SampleCount(back.Pose); i++)
                        {
                            Vector3 s = CongregationRules.SamplePoint(back.Pose, i, backAt, back.transform.forward);
                            litReach = Mathf.Min(litReach, Mathf.Min(Vector3.Distance(ruleFrom, s), Vector3.Distance(drawnFrom, s)));
                        }
                    }

                    continue;
                }

                minGap = Mathf.Min(minGap, gap);
                if (gap <= 0.62f) against += Time.deltaTime;
            }

            bool backLit = litAt >= 0f;
            Log($"  two figures in the aisle: the front one {Vector3.Distance(lampFrom, frontAt + Vector3.up * 1.15f):0.0} m from the lamp (it reaches {lampRange:0.0} m); " +
                $"the back one, set against it from behind at 0.55 m (they touch at 0.60), stood unlit within 0.62 m of it {against:0.0} s of the 5, closest {minGap:0.00} m; " +
                (backLit
                    ? $"a light first held it at {litAt:0.0} s, {litGap:0.00} m from the held one and {litSide:+0.00;-0.00} m across the aisle, its nearest sample {litReach:0.00} m from the lamp"
                    : "no light held it"));
            Check(frontHeld && frontMoved < 0.002f, $"the held one never moved while the unlit one was against it ({frontMoved * 1000f:0.0} mm)");
            Check(minGap <= 0.62f && against >= 0.3f && (!backLit || litReach <= lampRange + 0.02f),
                $"the back one stood unlit against it ({against:0.0} s within 0.62 m), " +
                (backLit ? $"and a light held it only inside the lamp's reach ({litReach:0.00} of {lampRange:0.00} m)" : "and no light held it"));

            // ---- 7b. the server's step with every figure awake (pass 2, P2-2): every spot on the walking mesh live, the diver in
            //          the nave looking down it, 240 frames of ChapelCongregation's step (its profiler marker)
            int[] onMesh = Enumerable.Range(0, congregation.Spots.Count).Where(i => congregation.Spots[i] != null && congregation.Spots[i].Eligible).ToArray();
            congregation.DebugMakeLive(onMesh);
            congregation.DebugWakeNow();
            d.DebugTeleportWorld(C(0f, 4f), C(0f, 19f, 1.2f));
            yield return Wait(0.5f);
            double stepSum = 0, stepWorst = 0;
            int stepFrames = 0;
            using (var step = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "Congregation.Step", 300))
            {
                for (int k = 0; k < 240; k++) yield return null;
                for (int i = 0; i < step.Count; i++)
                {
                    double ms = step.GetSample(i).Value / 1e6;
                    stepSum += ms;
                    stepWorst = System.Math.Max(stepWorst, ms);
                    stepFrames++;
                }
            }

            double stepMean = stepFrames > 0 ? stepSum / stepFrames : -1;
            int movingNow = congregation.Figures.Count(f => f != null && f.Live && f.IsMoving);
            Log($"  the server's step, {congregation.LiveCount} figures awake ({movingNow} moving at the end), one diver inside: {stepMean:0.000} ms a frame on average, " +
                $"{stepWorst:0.000} at worst, over {stepFrames} frames");
            Check(congregation.LiveCount == onMesh.Length && stepFrames >= 200 && stepMean >= 0 && stepMean < 0.5 && stepWorst < 3,
                $"the server's step with every figure awake: {stepMean:0.000} ms a frame on average, {stepWorst:0.000} at worst ({stepFrames} frames)");

            // ---- 8. a flare holds out to its light's reach, while it gives any light (R1-4)
            congregation.DebugMakeLive(truss);
            congregation.DebugWakeNow();
            d.DebugTeleportWorld(C(0f, 4f), C(0f, -6f));
            yield return Wait(0.5f);
            yield return LookAtPoint(C(0f, -6f, 0.5f));
            int before = Flare.All.Count;
            yield return Tap(Key.F);
            yield return Wait(1.0f);
            Flare flare = Flare.All.Skip(before).FirstOrDefault();
            if (!Check(flare != null && Mathf.Abs(flare.HoldRadius - 8f) < 0.01f, $"a flare struck; its light reaches {(flare != null ? flare.HoldRadius : 0f):0.0} m, its hold with it (D-150)")) yield break;
            // Inside its light (7.3 m from it), the figure held; the diver looks away from both.
            Vector3 toward = (C(0f, 14f) - flare.transform.position);
            toward.y = 0f;
            toward.Normalize();
            congregation.DebugPlaceFigure(truss, flare.transform.position + toward * 7.0f, flare.transform.position);
            yield return LookAtPoint(C(0f, -12f, 1.2f));
            CongregationFigure lit = congregation.Figures[truss];
            Vector3 heldAt = lit.transform.position;
            yield return Wait(2f);
            float reach = Vector3.Distance(flare.LightPosition, heldAt + Vector3.up * 1.15f);
            Check(lit.HeldLastStep && Vector3.Distance(lit.transform.position, heldAt) < 0.01f, $"{reach:0.0} m from the flare, in its light, it is held");
            float wait = config.FlareBurnSeconds - flare.Age - 0.6f;
            Log($"  waiting {wait:0} s for the flare's last half second");
            yield return Wait(Mathf.Max(0f, wait));
            Check(flare.Holds && lit.HeldLastStep && Vector3.Distance(lit.transform.position, heldAt) < 0.01f,
                $"half a second from the end, failing ({FlareModel.Brightness(flare.Age, config.FlareBurnSeconds):P0}), it still holds");
            yield return Wait(1.2f);
            Check(!flare.Holds && flare.Spent, "out: it holds nothing");
            for (t = 0f; t < 4f && !lit.HasMoved; t += Time.deltaTime) yield return null;
            Check(lit.HasMoved, "and the figure, no longer lit, comes on");
            ChapelCongregation.Woke -= onWoke;

            // ---- 9. the pouch's flares over a quit at sea (R1-2): none lost. With persistence off (the PlayMode suite) a reload
            //         is a new expedition, so only the reset is checked, as in the chapelquit scenario.
            bool saved = !RuntimeFlags.DisablePersistence && !GameSession.DisablePersistence;
            d.DebugTeleportWorld(doorstep + (doorstep - sub.transform.position).normalized * 1.2f, sub.transform.position);
            congregation.DebugMakeLive();
            yield return Wait(1f);
            int carried = pouch.Pouch, kept = session.State.GetStoreCount(FlareModel.ItemId);
            Log($"  before the quit: {carried} in the pouch, {kept} in the stores{(saved ? string.Empty : "; persistence is off, so only the reset is checked")}");
            yield return QuitAndReload("with flares in the pouch at sea", saved);
            if (!quitReady || !saved) yield break;
            DiverFlares again = DiverController.Local.GetComponent<DiverFlares>();
            for (t = 0f; t < 3f && again != null && again.Pouch == 0; t += Time.deltaTime) yield return null;
            int total = (again != null ? again.Pouch : 0) + GameSession.Instance.State.GetStoreCount(FlareModel.ItemId);
            Check(total == carried + kept, $"reloaded, the flares the pouch held at sea are in the stores again: {total} in all ({carried} + {kept} before)");
        }
    }
}
#endif
