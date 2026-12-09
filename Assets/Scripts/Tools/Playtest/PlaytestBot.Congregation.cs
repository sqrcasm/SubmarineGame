#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame.Playtest
{
    /// <summary>
    /// Milestone 4 (GameplayLoop §7, §14 row 4: "It moves only outside lamp cones; flares hold it"), on real input:
    /// <list type="bullet">
    /// <item>At the station the chapel's seven figures are statues on their spots. A flare bundle bought at the supplies
    /// terminal puts six flares in the stores and the diver's pouch takes four.</item>
    /// <item>The launch makes three figures live, all on spots the walking mesh reaches; they sleep until a diver comes in.</item>
    /// <item>In the nave (one live figure, the one by the fallen truss, so the bot knows where to look): the lamp holds it;
    /// looked away from, it comes for the diver, rising and reaching; it stops dead in the beam; a struck flare (F) holds
    /// it while the diver turns away; a diver outside the chapel is nobody's quarry; with the flare out and no lamp on it,
    /// it takes the diver: the blackout, the station's tow, waking in the station, every figure stone again on its spot.</item>
    /// </list>
    /// A watcher checks every frame that a figure with a light on it never moves and never changes its pose. Making that one
    /// figure live (DebugMakeLive) is test setup, as the other scenarios' teleports are. With subgame.m4tag set it takes the
    /// milestone's shots into Docs/Milestones/M4_Screenshots/{tag}.
    /// </summary>
    public partial class PlaytestBot
    {
        private string m4Tag;
        private int heldMoves;
        private float heldMoveMax;
        private int heldPoseChanges;
        private int drawnMoves;
        private float drawnMoveMax;
        private bool watching;

        private IEnumerator CongregationScenario()
        {
            DiverController d = DiverController.Local;
            GameSession session = GameSession.Instance;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameConfig config = session.Config;
            SubAirlock airlock = sub.GetComponentInChildren<SubAirlock>(true);
            AirlockValve valve = sub.GetComponentInChildren<AirlockValve>(true);
            GameObject site = GameObject.Find("OpenWater/SunkenChapel");
            chapelRoot = site != null ? site.transform : null;
            MapDefinition chapel = config.Maps.FirstOrDefault(m => m != null && m.Id == "map_chapel");
            ChapelCongregation congregation = ChapelCongregation.Instance;
            DiverFlares pouch = d.GetComponent<DiverFlares>();
            StationTerminal supplies = Terminal(TerminalKind.Supplies);
            if (!Check(airlock != null && valve != null && chapelRoot != null && chapel != null && congregation != null && pouch != null && supplies != null,
                    "the airlock, the chapel, its Congregation, the flare pouch and the supplies terminal are there")) yield break;
            SetGameView(1920, 1080);
            yield return Wait(1.0f);

            // ---- 1. the station: seven statues on their spots; a bundle of flares, and the pouch takes four
            Check(congregation.Figures.Count == 7 && congregation.Figures.All(f => f != null && !f.Live && (f.transform.position - f.Home).sqrMagnitude < 0.0025f),
                $"the chapel's {congregation.Figures.Count} figures stand on their spots, none of them live");
            Check(congregation.Spots.Count(s => s.Eligible) == 6, $"six spots are on the walking mesh ({congregation.Spots.Count(s => s.Eligible)}; the garth's well isn't)");
            int money0 = session.Money, stores0 = session.State.GetStoreCount(FlareModel.ItemId), pouch0 = pouch.Pouch;
            yield return OpenTerminal(supplies);
            yield return Tap(Key.Digit2);
            yield return Wait(1.2f);
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            float t = 0f;
            while (t < 3f && pouch.Pouch < config.FlarePouch)
            {
                yield return null;
                t += Time.deltaTime;
            }

            int bought = session.State.GetStoreCount(FlareModel.ItemId) + pouch.Pouch - stores0 - pouch0;
            Check(session.Money == money0 - 35 && bought == 6, $"key 2 buys a flare bundle: $35, six flares ({money0} -> {session.Money}, {bought} flares)");
            Check(pouch.Pouch == config.FlarePouch, $"dry in the station's air the pouch takes {config.FlarePouch} from the stores ({pouch.Pouch} in it, {session.State.GetStoreCount(FlareModel.ItemId)} left in the stores)");

            // ---- 2. launch for the chapel: three figures live, asleep; moor at the collar
            yield return QuitLaunch("for the Congregation");
            if (!quitReady) yield break;
            Check(congregation.LiveCount == chapel.Congregation, $"the launch made {chapel.Congregation} figures live ({congregation.LiveCount}: spots {string.Join(",", congregation.LiveSpots)})");
            Check(congregation.LiveSpots.All(i => congregation.Spots[i].Eligible), "all on spots the walking mesh reaches");
            Check(!congregation.Awake, "asleep while no diver is in the chapel");
            yield return QuitMoor();
            if (!quitReady) yield break;

            // ---- 3. lock out onto the quay (the pouch doesn't fill in the water)
            Vector3 doorstep = Vector3.zero;
            yield return LockOutOntoTheQuay(sub, d, airlock, valve, s => doorstep = s);
            if (!Check(d.CurrentInterior == null && d.IsWeighted, "out of the hatch onto the quay")) yield break;

            // The bot's figure: the one by the fallen truss, live and alone, so it knows where to look. (Making it live starts
            // the time on site over, so read the clock the anchor started first.)
            float sinceAnchor = congregation.SiteSeconds;
            int truss = IndexOfSpot(congregation, "FigureSpot_NaveTruss");
            congregation.DebugMakeLive(truss);
            CongregationFigure fig = truss >= 0 ? congregation.Figures[truss] : null;
            if (!Check(fig != null && fig.Live && congregation.LiveCount == 1, "the figure by the fallen truss is the one live figure")) yield break;
            StartCoroutine(WatchHeldFigures(congregation));

            // ---- 4. the wake: the Stir's time on site to Uneasy (pass 1, P1-1), the bell's toll; then the path, the porch
            float wakeAt = 60f * CongregationRules.WakeMinutes(config.StirUneasy, config.StirPerMinute, chapel.ThreatLevel,
                session.Difficulty != null ? session.Difficulty.MonsterAggression : 1f);
            Check(Mathf.Abs(congregation.WakeSeconds - wakeAt) < 1f && sinceAnchor > 0f && !congregation.Awake,
                $"asleep {sinceAnchor:0} s after the anchor; they wake at {congregation.WakeSeconds / 60f:0.0} minutes on site ({wakeAt / 60f:0.0} by §6.2)");
            int tolls = 0, tollsHeard = 0;
            float bellOff = -1f;
            System.Action onWoke = () => tolls++;
            System.Action<Vector3> onTolled = at =>
            {
                tollsHeard++;
                bellOff = Vector3.Distance(d.Position, at);
            };
            ChapelCongregation.Woke += onWoke;
            CongregationFigure.Tolled += onTolled;
            congregation.DebugAdvanceSite(congregation.WakeSeconds - congregation.SiteSeconds - 1.5f);
            yield return Wait(0.5f);
            Check(!congregation.Awake && tolls == 0 && tollsHeard == 0, "a second and a half short of it, still asleep");
            yield return Wait(2f);
            ChapelCongregation.Woke -= onWoke;
            CongregationFigure.Tolled -= onTolled;
            Check(congregation.Awake && tolls == 1 && tollsHeard == 1 && AudioDirector.CanPlay(SfxId.BellToll),
                $"at {congregation.SiteSeconds / 60f:0.00} minutes on site the figures wake, and the fallen bell tolls once ({bellOff:0} m from the diver on the quay)");
            yield return WalkPath(new[] { C(0.3f, -21f), C(0.2f, -17.4f), C(0f, -12f), C(0f, -6f), C(0f, -4.6f) }, 0.5f);
            yield return WalkPath(new[] { C(0f, -1.8f), C(0f, 0.45f), C(0.25f, 3f) }, 0.5f);
            Check(congregation.Inside(d.Position), "into the nave");

            // ---- 5. the lamp holds it
            yield return LookAtPoint(Chest(fig));
            for (t = 0f; t < 1f && !fig.HeldLastStep; t += Time.deltaTime) yield return null;
            Vector3 home = fig.transform.position;
            float moved = 0f;
            bool grind = false;
            for (t = 0f; t < 3f; t += Time.deltaTime)
            {
                moved = Mathf.Max(moved, Vector3.Distance(fig.transform.position, home));
                grind |= fig.IsMoving;
                yield return null;
            }

            Check(fig.HeldLastStep && moved < 0.01f && !grind,
                $"with the lamp on it the figure doesn't move ({moved * 100f:0.0} cm in 3 s, {Vector3.Distance(d.Position, home):0.0} m off)");
            // From partway to the figure, raised over the pews, the diver's lamp its only light (pass 2, P2-5: from the diver's
            // eyes, and then over their shoulder, the right-hand pews' backs hid all but its hood); higher while anything still
            // stands between the camera and one of the figure's samples.
            Vector3 eyeAt = d.CameraTransform.position;
            Vector3 toward = Vector3.ProjectOnPlane(eyeAt - Chest(fig), Vector3.up).normalized;
            Vector3 shotAt = Chest(fig) + toward * 3.4f + Vector3.up * 1.0f;
            for (int lift = 0; lift < 4 && !SeesWhole(shotAt, fig); lift++) shotAt += Vector3.up * 0.3f;
            yield return M4Free("01_a_figure_in_the_lamp", shotAt, Chest(fig));

            // ---- 6. looked away from, it comes for the diver: the grinding, the pose changes, it closes in
            float start = Distance(fig, d);
            yield return LookAtPoint(d.CameraTransform.position + (d.Position - fig.transform.position).normalized * 6f);
            bool heard = false, feared = false;
            int startlesBefore = ThreatDirector.Startles;
            for (t = 0f; t < 12f && Distance(fig, d) > 3.0f; t += Time.deltaTime)
            {
                heard |= fig.IsMoving && GrindPlaying(fig);
                feared |= BreathingAudio.Lead == "fear";
                yield return null;
            }

            float came = t, cameTo = Distance(fig, d);
            if (!feared)
            {
                // The lamp on it while the breathing catches up, so a slow fear can't cost the take that follows (pass 2, R2-15).
                yield return LookAtPoint(Chest(fig));
                for (float dwell = 0f; dwell < 1.5f && !feared; dwell += Time.deltaTime)
                {
                    feared |= BreathingAudio.Lead == "fear";
                    yield return null;
                }
            }

            int startles = ThreatDirector.Startles - startlesBefore;
            Check(cameTo < start - 2f, $"with no light on it, it came for the diver ({start:0.0} -> {cameTo:0.0} m in {came:0.0} s)");
            Check(heard, "stone grinding over stone while it moved");
            // Pass 2, P2-1: the take's warning in the helmet (P1-2), the figure's own startle and the breathing's reading of it
            // (R2-15: the chapel's ambient dread cues set the cue time too, so the check counts the figure's startles).
            Check(startles > 0 && feared,
                $"close by and unlit, it quickens the diver's breathing (it startled the diver {startles} times; the fear loop {(feared ? "led" : "never led")})");
            Check(fig.HasMoved && (fig.Pose == FigurePose.Standing || fig.Pose == FigurePose.Reaching), $"on the move it stands ({fig.RestPose} -> {fig.Pose})");

            // ---- 7. caught in the beam, it stops dead (and close, it is reaching)
            yield return LookAtPoint(Chest(fig));
            for (t = 0f; t < 1f && !fig.HeldLastStep; t += Time.deltaTime) yield return null;
            Vector3 caught = fig.transform.position;
            yield return Wait(2f);
            Check(fig.HeldLastStep && Vector3.Distance(fig.transform.position, caught) < 0.01f,
                $"the lamp finds it and it stops dead, {Distance(fig, d):0.0} m off ({Vector3.Distance(fig.transform.position, caught) * 100f:0.0} cm in 2 s)");
            Check(fig.Pose == FigurePose.Reaching, $"caught this close it is reaching ({fig.Pose})");
            yield return M4Shot("02_caught_reaching");

            // ---- 8. a flare holds it while the diver looks away
            int before = pouch.Pouch;
            yield return Tap(Key.F);
            yield return Wait(0.8f);
            Flare flare = Flare.All.FirstOrDefault();
            Check(pouch.Pouch == before - 1 && flare != null && flare.Holds, $"F strikes a flare from the pouch ({before} -> {pouch.Pouch}) and tosses it ahead");
            if (flare != null)
            {
                Log($"flare at {Vector3.Distance(flare.transform.position, d.Position):0.0} m from the diver, {Vector3.Distance(flare.LightPosition, Chest(fig)):0.0} m from the figure");
                Check(toasts.Any(m => m.Contains("left in the pouch")), "the pouch's count is said");
            }

            caught = fig.transform.position;
            yield return LookAtPoint(d.CameraTransform.position + (d.Position - fig.transform.position).normalized * 6f);
            yield return Wait(5f);
            Check(fig.HeldLastStep && Vector3.Distance(fig.transform.position, caught) < 0.01f,
                $"its back to the figure, the diver is safe in the flare's light ({Vector3.Distance(fig.transform.position, caught) * 100f:0.0} cm in 5 s)");
            // From the side and above the pews (pass 1, P1-7: from behind, the diver hid the flare).
            Vector3 flareAt = flare != null ? flare.transform.position : d.Position;
            Vector3 mid = (fig.transform.position + flareAt) * 0.5f;
            Vector3 across = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(fig.transform.position - flareAt, Vector3.up).normalized);
            yield return M4Free("03_a_flare_holds_it", mid + across * 2.6f + Vector3.up * 2.5f, mid + Vector3.up * 0.6f);

            // ---- 9. the flare buys the time to walk out: outside the chapel the diver is nobody's quarry
            yield return WalkPath(new[] { C(0f, 0.45f), C(0f, -1.8f), C(0f, -4.6f), C(0f, -7f) }, 0.5f);
            Check(!congregation.Inside(d.Position), "out of the porch, on the path");
            float burnt = flare != null ? config.FlareBurnSeconds - flare.Age + 1.5f : 0f;
            Log($"waiting {burnt:0} s for the flare to burn out");
            yield return LookAtPoint(C(0f, -20f, 1.5f));
            yield return Wait(Mathf.Max(0f, burnt));
            caught = fig.transform.position;
            yield return Wait(4f);
            Check(flare != null && !flare.Holds && flare.Spent, "the flare has burnt out");
            Check(!fig.IsMoving && Vector3.Distance(fig.transform.position, caught) < 0.01f,
                $"with the diver outside the chapel the figure doesn't follow ({Vector3.Distance(fig.transform.position, caught) * 100f:0.0} cm in 4 s, no light on it)");

            // ---- 10. back in, its back turned: the figure takes the diver; the tow; waking in the station
            int dives0 = session.State.divesLeft, money1 = session.Money;
            yield return WalkPath(new[] { C(0f, -1.8f), C(0f, 1.2f) }, 0.5f);
            yield return LookAtPoint(C(0f, -12f, 1.5f));
            for (t = 0f; t < 25f && !d.IsDead; t += Time.deltaTime) yield return null;
            Check(d.IsDead && toasts.Any(m => m.StartsWith("Stone hands")), $"its back to the figure, the diver is taken ({t:0.0} s): \"{toasts.LastOrDefault(m => m.StartsWith("Stone"))}\"");
            yield return Wait(1.5f);
            float woke = 0f;
            while (woke < 60f && d.IsDead)
            {
                yield return null;
                woke += Time.deltaTime;
            }

            Log($"woke after {woke:0} s: {DiverState()} / {SubState()}");
            Check(sub.IsDocked && session.Money < money1 && session.State.divesLeft == dives0 - 1,
                $"the whole crew down: the station's tow brought the boat home, charged ({money1} -> {session.Money}), and the dive counts");
            Check(!d.IsDead && d.CurrentInterior == null, "the diver wakes in the station");
            yield return Wait(1f);
            Check(congregation.LiveCount == 0 && congregation.Figures.All(f => f != null && !f.Live && (f.transform.position - f.Home).sqrMagnitude < 0.0025f && f.Pose == f.RestPose),
                "home, every figure is stone again on its own spot, in its own pose");
            Check(Flare.All.Count == 0, "the spent flare went with the rest of the sea");
            int stored = session.State.GetStoreCount(FlareModel.ItemId), want = Mathf.Min(config.FlarePouch, pouch.Pouch + stored);
            for (t = 0f; t < 3f && pouch.Pouch < want; t += Time.deltaTime) yield return null;
            Check(pouch.Pouch == want, $"in the station the pouch fills again from the stores ({pouch.Pouch} of {config.FlarePouch}, {session.State.GetStoreCount(FlareModel.ItemId)} left in the stores)");

            watching = false;
            yield return null;
            Check(heldMoves == 0 && heldPoseChanges == 0,
                $"no figure moved or changed its pose with a light on it, all dive ({heldMoves} frames moved, at most {heldMoveMax * 1000f:0.0} mm; {heldPoseChanges} pose changes)");
            Check(drawnMoves == 0, $"and none moved in a light by the watcher's own geometry ({drawnMoves} frames, at most {drawnMoveMax * 1000f:0.0} mm)");
        }

        // ------------------------------------------------------------------ the Congregation with a remote crewmate

        /// <summary>
        /// The coop scenarios' last part (milestone 4): a third dive, the host at the helm (dry, its lamp out), the remote
        /// diver put in the nave by the live figure. The server holds the figure in the remote's lamp, read from the pitch the
        /// remote's machine replicates; looked away from, it comes for them; caught again, it stops. The remote's own machine
        /// (CoopClient's log) never draws it moving while it sees a light on it, even through the latency relay. A flare
        /// the remote strikes reaches their machine with its spawn, lit, and holds the figure. Then, unlit, the figure takes
        /// the remote diver; the host sails home and the crewmate wakes in the station, every figure stone again.
        /// </summary>
        private IEnumerator CoopCongregation(DiverController remote)
        {
            DiverController d = DiverController.Local;
            ChapelCongregation congregation = ChapelCongregation.Instance;
            if (!Check(congregation != null && remote != null && remote.IsSpawned, "the chapel's Congregation and the remote diver are there")) yield break;
            ChapelCongregation.DebugAsleep = false;
            yield return QuitLaunch("coop C");
            if (!quitReady) yield break;
            yield return QuitMoor();
            if (!quitReady) yield break;
            SubmarineVessel sub = SubmarineVessel.Main;
            int truss = IndexOfSpot(congregation, "FigureSpot_NaveTruss");
            congregation.DebugMakeLive(truss);
            CongregationFigure fig = truss >= 0 ? congregation.Figures[truss] : null;
            if (!Check(fig != null && fig.Live && congregation.LiveCount == 1, "coop: the figure by the fallen truss is the one live figure")) yield break;

            // The remote diver in the nave, its lamp on the figure; the host's is out at the helm. Then the bell's time comes
            // (pass 1, P1-1: they wake on the time on site, not when someone steps in), and its toll plays on both machines.
            int mark = CoopMark();
            Vector3 stand = C(0.25f, 3f);
            remote.DebugPlaceRemote(false, stand, Chest(fig));
            float t;
            for (t = 0f; t < 4f && !congregation.Inside(remote.transform.position); t += Time.deltaTime) yield return null;
            Vector3 seenAt = remote.transform.position;
            Check(congregation.Inside(seenAt), $"the server has the remote diver in the nave ({t:0.0} s; at ({seenAt.x:0.0},{seenAt.y:0.0},{seenAt.z:0.0}), " +
                                                $"{Vector3.Distance(seenAt, stand):0.0} m from where their machine put them)");
            congregation.DebugWakeNow();
            for (t = 0f; t < 4f && !(congregation.Awake && fig.HeldLastStep); t += Time.deltaTime) yield return null;
            Check(congregation.Awake, $"the bell's time comes and the figures wake ({t:0.0} s)");
            yield return CoopAwait(mark, "BELL ", 4f);
            string bell = CoopSince(mark).Split('\n').FirstOrDefault(l => l.Contains("BELL ")) ?? string.Empty;
            int bellAt = bell.IndexOf("BELL ", System.StringComparison.Ordinal);
            Check(coopSeen, $"the toll reached the remote's machine{(bellAt >= 0 ? ": " + bell.Substring(bellAt).Trim() : string.Empty)}");
            Check(!d.LampLit && d.IsSeated, "the host is at the helm, dry, its lamp out");
            Vector3 caught = fig.transform.position;
            yield return Wait(3f);
            Check(fig.HeldLastStep && Vector3.Distance(fig.transform.position, caught) < 0.01f,
                $"the remote diver's lamp holds it: the server reads their beam from the pitch their machine sends " +
                $"({Vector3.Distance(fig.transform.position, caught) * 100f:0.0} cm in 3 s, {Distance(fig, remote):0.0} m off)");

            // The remote looks away: it comes for them. Then back: it stops.
            Vector3 away = remote.transform.position + (remote.transform.position - fig.transform.position).normalized * 6f + Vector3.up * 1.5f;
            float start = Distance(fig, remote);
            remote.DebugPlaceRemote(false, remote.transform.position, away);
            for (t = 0f; t < 10f && Distance(fig, remote) > Mathf.Max(3f, start - 2.5f); t += Time.deltaTime) yield return null;
            Check(Distance(fig, remote) < start - 1.5f, $"with the remote diver looking away it comes for them ({start:0.0} -> {Distance(fig, remote):0.0} m in {t:0.0} s)");
            remote.DebugPlaceRemote(false, remote.transform.position, Chest(fig));
            for (t = 0f; t < 3f && !fig.HeldLastStep; t += Time.deltaTime) yield return null;
            caught = fig.transform.position;
            yield return Wait(2f);
            Check(fig.HeldLastStep && Vector3.Distance(fig.transform.position, caught) < 0.01f,
                $"the remote's lamp finds it again and it stops ({Vector3.Distance(fig.transform.position, caught) * 100f:0.0} cm in 2 s)");

            // A flare from the remote diver's pouch.
            DiverFlares remotePouch = remote.GetComponent<DiverFlares>();
            remotePouch.DebugFill(4);
            yield return Wait(0.6f);
            int flareMark = CoopMark();
            remote.DebugActRemote(DiverController.DebugAct.StrikeFlare);
            for (t = 0f; t < 4f && Flare.All.Count == 0; t += Time.deltaTime) yield return null;
            Flare flare = Flare.All.FirstOrDefault();
            Check(flare != null && remotePouch.Pouch == 3, $"the remote diver strikes a flare: the server tosses it from their hand ({remotePouch.Pouch} left in their pouch)");
            yield return CoopAwait(flareMark, "FLARE age=", 6f);
            string flareLine = CoopSince(flareMark).Split('\n').FirstOrDefault(l => l.Contains("FLARE age=")) ?? string.Empty;
            float age = -1f;
            int at = flareLine.IndexOf("age=", System.StringComparison.Ordinal);
            if (at >= 0) float.TryParse(flareLine.Substring(at + 4).Split(' ')[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out age);
            // Its age by that machine's estimate of the server's clock, which may run a few hundredths behind.
            Check(coopSeen && age > -0.5f && age < 1f, $"the flare reached the remote's machine with its spawn, lit ({age:0.00} s old there)");
            Check(flareLine.Contains("tossed=True"), "and the remote's machine tossed it from the hand");
            remote.DebugPlaceRemote(false, remote.transform.position, away);
            caught = fig.transform.position;
            yield return Wait(4f);
            Check(fig.HeldLastStep && Vector3.Distance(fig.transform.position, caught) < 0.01f,
                $"the remote's flare holds it while they look away ({Vector3.Distance(fig.transform.position, caught) * 100f:0.0} cm in 4 s)");

            // The take: the flare put out (test setup: its burn is the congregation scenario's), the remote's back turned. The
            // host waits in the porch, its back to the nave too, so the figure has another quarry once it has taken the remote:
            // it must stand over them for its 4 s first (D-146; pass 1, R1-8: solo, nobody was left for it to want).
            d.DebugTeleportWorld(C(0f, -1.4f), C(0f, -12f, 1.5f));
            yield return Wait(0.5f);
            if (flare != null && flare.IsSpawned) flare.NetworkObject.Despawn(true);
            int takeMark = CoopMark();
            for (t = 0f; t < 25f && !remote.IsDead; t += Time.deltaTime) yield return null;
            Check(remote.IsDead, $"unlit, the figure takes the remote diver ({t:0.0} s)");
            Vector3 overBody = fig.transform.position;
            float stood = 0f;
            for (; stood < 6f && Vector3.Distance(fig.transform.position, overBody) < 0.02f; stood += Time.deltaTime) yield return null;
            Check(stood > 3.6f && stood < 5.5f, $"it stands over the taken diver {stood:0.0} s, then comes for the host in the porch (4 s, D-146)");
            yield return LookAtPoint(Chest(fig));
            for (t = 0f; t < 2f && !fig.HeldLastStep; t += Time.deltaTime) yield return null;
            Check(fig.HeldLastStep, "the host turns and the lamp holds it");
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("coop C sit");
            yield return CoopAwait(takeMark, "TOAST Stone hands", 6f);
            Check(coopSeen, "on the remote's own machine: taken, and told");
            string seen = CoopSince(mark);
            Check(seen.Contains($"FIGURE {fig.NetworkObjectId} lit=True held=True"),
                $"the remote's machine found a light on the figure (network id {fig.NetworkObjectId}) by the playtests' own test, and drew it held");
            Check(!seen.Contains("HELDMOVE"), "and never drew a figure moving, turning or changing its pose in a light it saw (pass 2, R2-5, R2-16)" +
                (seen.Contains("HELDMOVE") ? ": " + string.Join(" | ", seen.Split('\n').Where(l => l.Contains("HELDMOVE")).Take(4)) : ""));
            // A peer's drawing test, measured on the remote's machine over the session (pass 2, R2-19).
            string drawLine = seen.Split('\n').LastOrDefault(l => l.Contains("DRAW "));
            Match draw = drawLine != null ? Regex.Match(drawLine, @"DRAW (\d+) frames, (\d+) with a test: ([0-9.]+) ms a frame on average, ([0-9.]+) at worst") : Match.Empty;
            double drawMean = draw.Success ? double.Parse(draw.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) : -1;
            double drawWorst = draw.Success ? double.Parse(draw.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture) : -1;
            Check(draw.Success && int.Parse(draw.Groups[2].Value) > 0 && drawMean < 0.5 && drawWorst < 3,
                $"the remote's drawing test: {(draw.Success ? $"{drawMean:0.000} ms a frame on average, {drawWorst:0.000} at worst, over {draw.Groups[1].Value} frames ({draw.Groups[2].Value} with a test)" : "no measurement in its log")}");

            // Home: the host lifts the anchor and the cradle takes her; the crewmate wakes, every figure stone again.
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            yield return HoldFor(0.9f, Key.C);
            for (t = 0f; t < 20f && sub.Anchor != SubmarineVessel.AnchorState.Free; t += Time.deltaTime) yield return null;
            float siteThen = congregation.SiteSeconds;
            yield return Wait(1.5f);
            Check(!sub.IsMoored && congregation.SiteSeconds - siteThen > 1.2f,
                $"the anchor up with a diver still out, the time on site runs on ({siteThen:0.0} -> {congregation.SiteSeconds:0.0} s; pass 2, R2-2)");
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            DockingPort cradle = DockingPort.FindNearest(sub.transform.position, float.MaxValue);
            PlaceSub(rb, cradle.DockedPosition + new Vector3(0.8f, -8f, 1.2f), cradle.DockedRotation);
            for (t = 0f; t < 25f && !sub.IsDocked; t += Time.deltaTime) yield return null;
            Check(sub.IsDocked, $"coop: home in the cradle ({t:0} s)");
            int wakeMark = CoopMark();
            for (t = 0f; t < 30f && remote.IsDead; t += Time.deltaTime) yield return null;
            yield return CoopAwait(wakeMark, "dead=False", 5f);
            Check(!remote.IsDead && coopSeen, $"the remote crewmate wakes in the station ({t:0} s)");
            // Taken outside the boat, they were revived with one jump from the nave to the station: the host must have them
            // where their machine does (pass 1: a jump's slide could freeze part way on the host, DiverController.SendJumpSoon).
            Vector3 theirs = Vector3.zero;
            bool known = false;
            float off = float.PositiveInfinity;
            for (t = 0f; t < 3f; t += Time.deltaTime)
            {
                known = CoopWorldPosition(wakeMark, out theirs);
                off = known ? Vector3.Distance(remote.transform.position, theirs) : float.PositiveInfinity;
                if (known && off < 0.3f) break;
                yield return null;
            }

            Check(known && off < 0.3f, $"the host has the revived crewmate where their machine has them ({off:0.00} m apart, {t:0.0} s; theirs " +
                                       $"({theirs.x:0.0},{theirs.y:0.0},{theirs.z:0.0}))");
            Check(congregation.LiveCount == 0 && congregation.Figures.All(f => f != null && !f.Live && (f.transform.position - f.Home).sqrMagnitude < 0.0025f),
                "coop: home, every figure is stone again on its own spot");

            // The crewmate leaves with flares in their pouch: they go back in the stores (pass 1, R1-2).
            int carried = remotePouch != null ? remotePouch.Pouch : 0;
            int kept = GameSession.Instance.State.GetStoreCount(FlareModel.ItemId);
            remote.DebugActRemote(DiverController.DebugAct.Leave);
            for (t = 0f; t < 30f && remote != null && remote.IsSpawned; t += Time.unscaledDeltaTime) yield return null;
            StopCoopClient();
            int now = GameSession.Instance.State.GetStoreCount(FlareModel.ItemId);
            Check(carried > 0 && now == kept + carried, $"the crewmate left with {carried} flares in their pouch: they are back in the stores ({kept} -> {now})");
        }

        // ------------------------------------------------------------------ helpers

        private static int IndexOfSpot(ChapelCongregation c, string name)
        {
            for (int i = 0; i < c.Spots.Count; i++)
                if (c.Spots[i] != null && c.Spots[i].name == name) return i;
            return -1;
        }

        private static Vector3 Chest(CongregationFigure f) => f.transform.position + Vector3.up * CongregationRules.SampleHeight(f.Pose, 1);

        private static float Distance(CongregationFigure f, DiverController d) =>
            Vector3.ProjectOnPlane(f.transform.position - d.transform.position, Vector3.up).magnitude;

        private static bool GrindPlaying(CongregationFigure f)
        {
            AudioSource s = f.GetComponentsInChildren<AudioSource>(true).FirstOrDefault(a => a.name == "GrindLoop");
            return s != null && s.isPlaying;
        }

        /// <summary>
        /// Every frame while it runs: a figure the server held on the last frame and still holds must not have moved or
        /// changed its pose in between (the server's step obeys its own rule; its root is what every peer is sent). And by the
        /// playtests' own light test, not the game's (CongregationWatch): a figure the diver's lamp or a burning flare lit on
        /// both frames must not have moved. Solo the only lamp is the host's own, whose beam as drawn is its beam, so this
        /// reads the same light twice; a crewmate's beam as drawn on their own machine is the co-op client's check (pass 2,
        /// R2-5, R2-16).
        /// </summary>
        private IEnumerator WatchHeldFigures(ChapelCongregation c)
        {
            watching = true;
            heldMoves = heldPoseChanges = drawnMoves = 0;
            heldMoveMax = drawnMoveMax = 0f;
            var lastDrawnLit = new bool[c.Figures.Count];
            int n = c.Figures.Count;
            var lastPos = new Vector3[n];
            var lastPose = new FigurePose[n];
            var lastHeld = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (c.Figures[i] == null) continue;
                lastPos[i] = c.Figures[i].transform.position;
                lastPose[i] = c.Figures[i].Pose;
            }

            while (watching && c != null)
            {
                yield return null;
                for (int i = 0; i < n; i++)
                {
                    CongregationFigure f = c.Figures[i];
                    if (f == null) continue;
                    bool held = f.HeldLastStep && f.Live;
                    if (held && lastHeld[i])
                    {
                        float m = Vector3.Distance(f.transform.position, lastPos[i]);
                        if (m > 0.002f)
                        {
                            heldMoves++;
                            heldMoveMax = Mathf.Max(heldMoveMax, m);
                        }

                        if (f.Pose != lastPose[i]) heldPoseChanges++;
                    }

                    bool drawnLit = f.Live && CongregationWatch.LitAsDrawn(f.transform.position, f.transform.forward, f.Pose);
                    if (drawnLit && lastDrawnLit[i])
                    {
                        float m = Vector3.Distance(f.transform.position, lastPos[i]);
                        if (m > 0.002f)
                        {
                            drawnMoves++;
                            drawnMoveMax = Mathf.Max(drawnMoveMax, m);
                        }
                    }

                    lastDrawnLit[i] = drawnLit;
                    lastHeld[i] = held;
                    lastPos[i] = f.transform.position;
                    lastPose[i] = f.Pose;
                }
            }
        }

        /// <summary>Nothing static between a camera at <paramref name="from"/> and any of the figure's samples (shot 01).</summary>
        private static bool SeesWhole(Vector3 from, CongregationFigure f)
        {
            for (int i = 0; i < CongregationRules.SampleCount(f.Pose); i++)
            {
                Vector3 s = CongregationRules.SamplePoint(f.Pose, i, f.transform.position, f.transform.forward);
                if (Physics.Linecast(from, s, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore)) return false;
            }

            return true;
        }

        private string M4Dir()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Milestones", "M4_Screenshots", m4Tag);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private IEnumerator M4Shot(string name)
        {
            if (string.IsNullOrEmpty(m4Tag)) yield break;
            yield return Wait(0.3f);
            yield return ShotTo(Path.Combine(M4Dir(), name + ".jpg"));
        }

        private IEnumerator M4Free(string name, Vector3 position, Vector3 look)
        {
            if (string.IsNullOrEmpty(m4Tag)) yield break;
            DiverController d = DiverController.Local;
            if (d != null && d.Animation != null) d.Animation.DebugThirdPerson(true);
            yield return FreeShot(Path.Combine(M4Dir(), name + ".jpg"), position, look);
            if (d != null && d.Animation != null) d.Animation.DebugThirdPerson(false);
        }
    }
}
#endif
