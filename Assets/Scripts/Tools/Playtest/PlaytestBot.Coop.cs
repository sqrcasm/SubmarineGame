#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SubGame.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame.Playtest
{
    /// <summary>
    /// The milestone 3 follow-up (P1-6): co-op on two processes. The editor is the host (this bot), and the development build
    /// in Builds/Win64 joins it over loopback as the second diver (<see cref="CoopClient"/> logs what that machine sees). The
    /// host moves the remote diver through DiverController's debug requests, which its owner carries out with the game's own
    /// movement and requests; everything else is the real network path between two processes.
    /// <list type="bullet">
    /// <item>A remote client's requests the server must refuse: the clamps from the station, the anchor from the quay.</item>
    /// <item>Where a remote diver breathes is the server's call (R1-5): on the quay at empty the bottle drains, even while that
    /// client claims to be dry.</item>
    /// <item>The recall's subtitle reaches a remote diver in the water.</item>
    /// <item>A remote diver's blackout in the hatchway (R1-1): alive, the body holds the hatch open and the anchor waits at
    /// Sealing; down, the hatch shuts and the anchor comes up. Home, the crewmate wakes in the station.</item>
    /// <item>A remote pilot's blackout lets go of the helm (R2-5); with the host home in the station the whole crew at sea is
    /// down, so the station's tow brings her in (D-127). The banks' word reaches the pilot, not the host at home.</item>
    /// <item>Milestone 4: a remote diver's lamp holds a live figure (the server reads their beam from the replicated pitch)
    /// and their own machine never draws it moving in that beam; a flare they strike reaches them lit with its spawn and
    /// holds it; unlit, the figure takes them (<see cref="CoopCongregation"/>).</item>
    /// </list>
    /// Two processes on one machine, not two machines: the transport, the replication and every sender check are the real
    /// ones. Loopback alone has no latency, so <c>cooplag</c> plays the same through <see cref="LatencyRelay"/>: 40 ms each
    /// way with 10 ms of jitter and 2 % of the datagrams lost, a home connection's. Needs the development build
    /// (PlayerBuilder.Build).
    /// </summary>
    public partial class PlaytestBot
    {
        private Process coopClient;
        private LatencyRelay coopRelay;
        private string coopLogPath;
        private bool coopSeen;

        private void OnDestroy() => StopCoopClient();

        private void StopCoopClient()
        {
            try
            {
                if (coopClient != null && !coopClient.HasExited) coopClient.Kill();
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[Coop] could not stop the client: " + e.Message);
            }

            coopClient = null;
            coopRelay?.Dispose();
            coopRelay = null;
        }

        /// <summary>The client's log so far (it keeps the file open).</summary>
        private string CoopLog()
        {
            try
            {
                using var fs = new FileStream(coopLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(fs);
                return reader.ReadToEnd();
            }
            catch (IOException)
            {
                return string.Empty;
            }
        }

        private int CoopMark() => CoopLog().Length;

        private string CoopSince(int mark)
        {
            string all = CoopLog();
            return mark < all.Length ? all.Substring(mark) : string.Empty;
        }

        /// <summary>Where the client's newest STATE line since <paramref name="mark"/> has its own diver, when it stands
        /// unparented in the world there (milestone 4: the host compares its own copy; the line is to the decimetre).</summary>
        private bool CoopWorldPosition(int mark, out Vector3 at)
        {
            at = Vector3.zero;
            string since = CoopSince(mark);
            int i = since.LastIndexOf("STATE ", System.StringComparison.Ordinal);
            if (i < 0) return false;
            string line = since.Substring(i).Split('\n')[0];
            int w = line.IndexOf(" world (", System.StringComparison.Ordinal);
            if (w < 0) return false;
            string[] xyz = line.Substring(w + 8).Trim().TrimEnd(')').Split(',');
            if (xyz.Length != 3) return false;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            const System.Globalization.NumberStyles f = System.Globalization.NumberStyles.Float;
            if (!float.TryParse(xyz[0], f, inv, out float x) || !float.TryParse(xyz[1], f, inv, out float y) || !float.TryParse(xyz[2], f, inv, out float z)) return false;
            at = new Vector3(x, y, z);
            return true;
        }

        /// <summary>Waits for the client's log to show <paramref name="text"/> after <paramref name="mark"/>; sets coopSeen.</summary>
        private IEnumerator CoopAwait(int mark, string text, float timeout)
        {
            coopSeen = false;
            for (float t = 0f; t < timeout; t += 0.2f)
            {
                if (CoopSince(mark).Contains(text))
                {
                    coopSeen = true;
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.2f);
            }
        }

        private IEnumerator CoopScenario(bool lag)
        {
            string root = Path.GetDirectoryName(Application.dataPath) ?? ".";
            string exe = Path.Combine(root, "Builds", "Win64", "SubmarineGame.exe");
            if (!Check(File.Exists(exe), "the development build to join as the second diver (Builds/Win64)")) yield break;
            SetGameView(1920, 1080);
            var transport = NetworkManager.Singleton.NetworkConfig.NetworkTransport as UnityTransport;
            ushort port = transport != null ? transport.ConnectionData.Port : (ushort)7777;
            int joinPort = port;
            if (lag)
            {
                coopRelay = new LatencyRelay(port, 40, 10, 0.02);
                joinPort = coopRelay.Port;
                Log($"  through a latency relay on port {joinPort}: 40 ms each way, 10 ms of jitter, 2 % lost");
            }

            coopLogPath = Path.Combine(root, "Docs", "Playtest", "Logs", "playtest_coop_client.log");
            string playerLog = Path.Combine(root, "Temp", "coop_client_player.log");
            if (File.Exists(coopLogPath)) File.Delete(coopLogPath);
            coopClient = Process.Start(new ProcessStartInfo(exe,
                $"-client -ip 127.0.0.1 -port {joinPort} -coopclient -cooplog \"{coopLogPath}\" -screen-fullscreen 0 -screen-width 960 -screen-height 540 -logFile \"{playerLog}\"")
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? root,
            });
            Log($"started the second diver's build (pid {(coopClient != null ? coopClient.Id : -1)}) for 127.0.0.1:{joinPort}");
            float t;
            DiverController remote = null;
            for (t = 0f; t < 150f && remote == null; t += Time.unscaledDeltaTime)
            {
                remote = DiverController.All.FirstOrDefault(x => x != null && x.IsSpawned && !x.IsOwner);
                yield return null;
            }

            if (!Check(remote != null, $"the second diver joined over the network ({t:0} s)"))
            {
                StopCoopClient();
                yield break;
            }

            yield return Wait(4f);
            Log("  the client's log so far:\n" + CoopLog());
            Check(CoopLog().Contains("STATE diver " + remote.OwnerClientId), $"the client has its own diver {remote.OwnerClientId} up on its machine");
            ulong rtt = transport != null ? transport.GetCurrentRtt(remote.OwnerClientId) : 0;
            Log($"  the round trip to the second diver: {rtt} ms");
            if (lag) Check(rtt >= 60, $"the relay's latency is on the wire: a {rtt} ms round trip");

            DiverController d = DiverController.Local;
            GameSession session = GameSession.Instance;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameConfig config = session.Config;
            PilotSeat seat = sub.Seat;
            MapDefinition chapel = config.Maps.FirstOrDefault(m => m != null && m.Id == "map_chapel");
            StationTerminal board = Terminal(TerminalKind.ExpeditionBoard);
            if (!Check(seat != null && chapel != null && board != null, "the helm, the chapel and the board are there")) yield break;

            // ---- 1. a request from off the boat: the clamps, with everything else ready for the launch
            yield return PlotChapel(board, chapel, config);
            Check(sub.CanUndock(out string undockWhy), "the launch is otherwise ready (" + (undockWhy ?? "clear") + ")");
            remote.DebugActRemote(DiverController.DebugAct.TryReleaseClamps);
            yield return Wait(1.5f);
            Check(sub.IsDocked && !sub.IsReleasePending, "the second diver can't release the clamps from the station: the server refuses a request from off the boat");

            // ---- 2. dive A: moored at the chapel
            yield return QuitLaunch("coop A");
            if (!quitReady) yield break;
            yield return QuitMoor();
            if (!quitReady) yield break;
            sub = SubmarineVessel.Main;

            // ---- 3. the second diver on the quay: the server classes where they breathe, whatever they claim (R1-5)
            Vector3 doorstep = sub.transform.TransformPoint(new Vector3(-3.75f, -0.8f, 0.3f));
            Vector3 quay = doorstep + (doorstep - sub.transform.position).normalized * 1.2f;
            remote.DebugPlaceRemote(false, quay, sub.transform.position);
            yield return Wait(2.0f);
            Log($"  the second diver on the quay: the server sees them at {Fmt(remote.transform.position)}, weighted flag {(remote.NetFlags & DiverController.FlagWeighted) != 0}");
            sub.DebugSetAir(0f);
            yield return Wait(2.0f);
            DiverBreath b0 = remote.ServerBreath;
            Check(b0.mode == BreathMode.Bottle, $"at empty on the quay, the server has the remote diver on the bail-out bottle ({b0.mode}, {b0.bottle:0.0} s)");
            remote.DebugActRemote(DiverController.DebugAct.ClaimDry);
            yield return Wait(3.0f);
            DiverBreath b1 = remote.ServerBreath;
            bool claimed = (remote.NetFlags & DiverController.FlagWeighted) == 0;
            Log($"  claiming to be dry for 3 s: the weighted flag {(claimed ? "dropped" : "still up")}; the server has them {b1.mode}, bottle {b0.bottle:0.0} -> {b1.bottle:0.0} s");
            Check(claimed && b1.mode == BreathMode.Bottle && b1.bottle < b0.bottle - 2f,
                "the remote client claims to be dry, but the server classes them by where they are: still on the bottle, draining (R1-5)");
            remote.DebugActRemote(DiverController.DebugAct.ClaimHonest);

            // The recall: the banks just above the reserve line, so the boat's own draw crosses it.
            int mark = CoopMark();
            sub.DebugSetAir(AirModel.Reserve(config, sub.AirCapacity) / sub.AirCapacity + 0.002f);
            yield return CoopAwait(mark, "TOAST RECALL", 10f);
            Check(coopSeen, "the recall: the remote diver in the water is told on their own machine");

            // The anchor from the quay: only the helm may lift it.
            remote.DebugActRemote(DiverController.DebugAct.TryLiftAnchor);
            yield return Wait(1.5f);
            Check(sub.IsMoored, $"the remote diver on the quay can't lift the anchor: the server answers only the helm ({sub.Anchor})");

            // ---- 4. a remote diver's blackout in the hatchway (R1-1). Test setup on the server: the airlock flooded and open, as
            //         a crewmate's lockout leaves it.
            sub.DebugSetAir(1f);
            SubAirlock airlock = sub.GetComponentInChildren<SubAirlock>(true);
            SubDoor inner = airlock.InnerDoor, hatch = airlock.OuterHatch;
            inner.ServerSetOpen(false);
            for (t = 0f; t < 5f && inner.OpenFraction > 0.001f; t += Time.deltaTime) yield return null;
            airlock.RequestCycle();
            for (t = 0f; t < 20f && airlock.Phase != AirlockPhase.Flooded; t += Time.deltaTime) yield return null;
            hatch.ServerSetOpen(true);
            for (t = 0f; t < 5f && hatch.OpenFraction < 0.99f; t += Time.deltaTime) yield return null;
            if (!Check(airlock.Phase == AirlockPhase.Flooded && hatch.TargetOpen, $"moored, the airlock flooded and its hatch open ({airlock.Phase})")) yield break;
            // In the hatch's doorway, just inside the hull (at the doorstep, x -3.75, the diver is handed to the sea and a diver put
            // there is put back in the cabin; in the entry zone's outer half, the lead boots walked them out on the open hatch's sill).
            remote.DebugPlaceRemote(true, new Vector3(-2.2f, -0.8f, 0.3f), Vector3.zero);
            for (t = 0f; t < 4f && !hatch.Obstructed; t += Time.deltaTime) yield return null;
            Log($"  the second diver in the doorway: at boat-local {Fmt(sub.transform.InverseTransformPoint(remote.transform.position))}, " +
                $"parented {remote.transform.IsChildOf(sub.transform)}, the hatch obstructed {hatch.Obstructed}");
            Check(hatch.Obstructed, "alive in the doorway, the remote diver holds the hatch open (the interlock sees them)");
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            yield return HoldFor(0.9f, Key.C);
            yield return Wait(2.0f);
            Check(sub.Anchor == SubmarineVessel.AnchorState.Sealing && hatch.OpenFraction > 0.5f,
                $"the host lifts the anchor: it waits at Sealing while a living crewmate stands in the doorway ({sub.Anchor}, the hatch {hatch.OpenFraction:0.00} open)");
            mark = CoopMark();
            sub.DebugSetAir(0f);
            remote.DebugAdvanceBreath(BreathSource.Water, false, config.BottleSeconds + config.DrownSeconds - 3f);
            for (t = 0f; t < 10f && !remote.IsDead; t += Time.deltaTime) yield return null;
            sub.DebugSetAir(1f);
            Check(remote.IsDead, $"the remote diver drowns in the doorway, and the server knows it ({t:0.0} s)");
            for (t = 0f; t < 20f && (sub.Anchor != SubmarineVessel.AnchorState.Free || hatch.OpenFraction > 0.01f); t += Time.deltaTime) yield return null;
            Check(!hatch.TargetOpen && hatch.OpenFraction < 0.01f && sub.Anchor == SubmarineVessel.AnchorState.Free,
                $"the body doesn't hold the hatch: it shuts and the anchor comes up (R1-1) ({sub.Anchor}, {t:0.0} s)");
            yield return CoopAwait(mark, "dead=True", 5f);
            Check(coopSeen && CoopSince(mark).Contains("TOAST Your bottle's dry"), "on the remote's own machine: down, told the bottle ran dry");

            // Home: the cradle takes her, and the crewmate wakes in the station.
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            DockingPort cradle = DockingPort.FindNearest(sub.transform.position, float.MaxValue);
            PlaceSub(rb, cradle.DockedPosition + new Vector3(0.8f, -8f, 1.2f), cradle.DockedRotation);
            for (t = 0f; t < 25f && !sub.IsDocked; t += Time.deltaTime) yield return null;
            Check(sub.IsDocked, $"home in the cradle ({t:0} s)");
            mark = CoopMark();
            for (t = 0f; t < 30f && remote.IsDead; t += Time.deltaTime) yield return null;
            yield return CoopAwait(mark, "TOAST You came to at Hadal Rest", 5f);
            Check(!remote.IsDead && coopSeen, $"the remote crewmate wakes in the station, and is told so ({t:0} s)");

            // ---- 5. dive B: a remote pilot's blackout (R2-5), the host home in the station, the tow (D-127)
            yield return QuitLaunch("coop B");
            if (!quitReady) yield break;
            sub = SubmarineVessel.Main;
            seat = sub.Seat;
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 5f);
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            Check(!d.IsSeated, "the host stands up from the helm");
            remote.DebugPlaceRemote(true, new Vector3(-1.05f, -0.8f, 8.25f), Vector3.zero);
            for (int k = 0; k < 10; k++)
            {
                yield return Wait(0.5f);
                Transform rp = remote.transform.parent;
                Log($"  +{(k + 1) * 0.5f:0.0} s the server has the second diver {(rp != null ? "in " + rp.name + " at " + Fmt(remote.transform.localPosition) : "in the world at " + Fmt(remote.transform.position))}");
                if (rp != null && Vector3.Distance(remote.transform.localPosition, new Vector3(-1.05f, -0.8f, 8.25f)) < 0.5f && k >= 2) break;
            }
            Log($"  the second diver by the helm: boat-local {Fmt(sub.transform.InverseTransformPoint(remote.transform.position))}, " +
                $"{Vector3.Distance(remote.transform.position, seat.transform.position):0.0} m from the seat, parented {remote.transform.IsChildOf(sub.transform)}, " +
                $"down {remote.IsDead}, the seat {(seat.IsOccupied ? "held by " + seat.Occupant : "free")}");
            mark = CoopMark();
            remote.DebugActRemote(DiverController.DebugAct.Sit);
            for (t = 0f; t < 5f && seat.Occupant != remote.OwnerClientId; t += Time.deltaTime) yield return null;
            yield return CoopAwait(mark, "seated=True", 5f);
            if (!Check(seat.IsOccupied && seat.Occupant == remote.OwnerClientId && coopSeen, "the second diver takes the helm over the network")) yield break;
            if (PlayerSpawnPoint.TryPick(d.OwnerClientId, out Vector3 home, out Quaternion homeRot))
                d.DebugTeleportWorld(home + Vector3.up * 0.05f, home + homeRot * Vector3.forward * 3f);
            yield return Wait(1.5f);
            Check(d.CurrentInterior == null && !d.IsWeighted, $"the host back in the station at {Fmt(d.Position)}");
            int money1 = session.Money, dives1 = session.State.divesLeft, hostToasts = toasts.Count;
            mark = CoopMark();
            sub.DebugSetAir(0f);
            yield return Wait(1.0f);
            remote.DebugAdvanceBreath(BreathSource.Cabin, false, config.StaleGraceSeconds + config.StaleHarmSeconds - 4f);
            for (t = 0f; t < 10f && !remote.IsDead; t += Time.deltaTime) yield return null;
            Check(remote.IsDead, $"the remote pilot's stale cabin runs out: down ({t:0.0} s)");
            yield return Wait(0.5f);
            Check(!seat.IsOccupied, "the server lets go of the helm for the remote pilot (R2-5)");
            yield return CoopAwait(mark, "seated=False", 5f);
            string seen = CoopSince(mark);
            Check(coopSeen && seen.Contains("dead=True"), "on the remote's own machine: the pilot is down and out of the seat");
            Check(seen.Contains("TOAST The air banks are empty") && !toasts.Skip(hostToasts).Any(m => m.StartsWith("The air banks are empty")),
                "the banks' word reached the pilot aboard and not the host in the station");
            for (t = 0f; t < 25f && !sub.IsDocked; t += Time.deltaTime) yield return null;
            Check(sub.IsDocked && session.Money < money1 && session.State.divesLeft == dives1 - 1,
                $"the host is home, so the whole crew at sea is down: the station's tow brings her in, for its fee ({money1} -> {session.Money}, {t:0} s)");
            sub.DebugSetAir(1f);
            mark = CoopMark();
            for (t = 0f; t < 30f && remote.IsDead; t += Time.deltaTime) yield return null;
            yield return CoopAwait(mark, "dead=False", 5f);
            Check(!remote.IsDead && coopSeen, $"the remote pilot wakes in the station ({t:0} s)");

            // ---- 6. the Congregation with a remote crewmate (milestone 4); it ends with the crewmate leaving
            ulong remoteId = remote.OwnerClientId;
            yield return CoopCongregation(remote);

            Log("  the client's log:\n" + CoopLog());
            if (coopRelay != null)
                Log($"  the relay forwarded {coopRelay.Forwarded} datagrams and dropped {coopRelay.Dropped}; the round trip now " +
                    $"{(transport != null ? transport.GetCurrentRtt(remoteId) : 0)} ms");
            StopCoopClient();
        }
    }
}
#endif
