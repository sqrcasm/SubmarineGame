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
    /// <item>The rood screen: a figure behind its tracery, lit through it, is held (R1-1).</item>
    /// <item>Two figures: a held one at the lamp's reach can't be shoved by an unlit one pushing past it (R1-3).</item>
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

            // ---- 6. the rood screen (R1-1): a figure behind its tracery, lit through it
            congregation.DebugMakeLive(apse);
            congregation.DebugWakeNow();
            CongregationFigure behind = congregation.Figures[apse];
            Vector3 behindAt = C(-1.2f, 22.4f, 0.4f);
            // The diver at the nave's east end, past the pews (they fill each side from the aisle to the wall), looking up at
            // the screen's standing south bay; the figure just behind it, on the chancel's floor.
            Check(congregation.DebugPlaceFigure(apse, behindAt, C(-2.6f, 18.4f)), "a figure stood in the chancel behind the screen's south bay");
            d.DebugTeleportWorld(C(-2.6f, 18.4f), Chest(behind));
            yield return Wait(0.5f);
            yield return LookAtPoint(behind.transform.position + Vector3.up * 1.5f);
            d.LampRay(out Vector3 lampAt, out _);
            bool kneesHidden = Physics.Linecast(lampAt, behind.transform.position + Vector3.up * 0.5f, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore);
            bool hoodSeen = !Physics.Linecast(lampAt, behind.transform.position + Vector3.up * 1.6f, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore);
            Log($"  behind the screen: its knees {(kneesHidden ? "behind the dado" : "in sight")}, its hood {(hoodSeen ? "seen through the tracery" : "hidden")}");
            Vector3 was = behind.transform.position;
            yield return Wait(2f);
            Check(hoodSeen && behind.HeldLastStep && Vector3.Distance(behind.transform.position, was) < 0.01f,
                $"lit through the screen's tracery it is held ({Vector3.Distance(behind.transform.position, was) * 100f:0.0} cm in 2 s)");

            // ---- 7. two figures (R1-3): one held at the lamp's reach, the other unlit behind it, pushing past
            congregation.DebugMakeLive(truss, screen);
            congregation.DebugWakeNow();
            d.LampReach(out float lampRange, out _);
            d.DebugTeleportWorld(C(0f, -0.6f), C(0.15f, 14f, 1.2f));
            yield return Wait(0.5f);
            congregation.DebugPlaceFigure(truss, C(0.15f, 13.0f), C(0f, -0.6f));
            congregation.DebugPlaceFigure(screen, C(0.15f, 15.3f), C(0f, -0.6f));
            CongregationFigure front = congregation.Figures[truss], back = congregation.Figures[screen];
            yield return LookAtPoint(Chest(front));
            for (t = 0f; t < 2f && !front.HeldLastStep; t += Time.deltaTime) yield return null;
            Vector3 frontAt = front.transform.position, backStart = back.transform.position;
            float frontMoved = 0f;
            for (t = 0f; t < 7f; t += Time.deltaTime)
            {
                frontMoved = Mathf.Max(frontMoved, Vector3.Distance(front.transform.position, frontAt));
                yield return null;
            }

            Log($"  two figures: the front one {Vector3.Distance(d.CameraTransform.position, frontAt + Vector3.up):0.0} m off (the lamp reaches {lampRange:0} m); " +
                $"the back one came {Vector3.Distance(back.transform.position, backStart):0.0} m and stands {Vector3.Distance(back.transform.position, frontAt):0.0} m from the front one");
            Check(front.HeldLastStep && frontMoved < 0.002f, $"the held one never moved while the unlit one pushed past it ({frontMoved * 1000f:0.0} mm)");
            Check(Vector3.Distance(back.transform.position, backStart) > 0.5f, "the unlit one did come on until the lamp reached it or it could get no further");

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
            if (!Check(flare != null && Mathf.Abs(flare.HoldRadius - 8f) < 0.01f, $"a flare struck; it holds out to its light's own reach ({(flare != null ? flare.HoldRadius : 0f):0.0} m)")) yield break;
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
