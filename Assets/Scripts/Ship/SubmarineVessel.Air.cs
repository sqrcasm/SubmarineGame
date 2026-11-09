using System;
using System.Collections;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The air banks (GameplayLoop §6.1, milestone 3, D-123 to D-127). The server draws the banks every physics step: the
    /// boat's own air whenever she is out of the cradle, and each diver in the water, more the deeper they are (AirModel).
    /// It classes every diver by where they breathe (the station, the cabin, the water), steps each one's breathing (the
    /// bail-out bottle, the stale cabin, the distress that ends in a blackout), sounds the recall horn at the reserve line
    /// and again each minute while divers are out below it, sends the station's tow when the whole crew is down at sea,
    /// and wakes everyone who blacked out once the boat is back in the cradle. Every peer gets the bank's level for the
    /// gauge, the dash, the checklist and the helm's launch warning.
    /// </summary>
    public partial class SubmarineVessel
    {
        [Header("Air banks (milestone 3)")]
        [Tooltip("Seconds between the recall horn's blasts.")]
        [SerializeField] private float hornGap = 0.9f;
        [Tooltip("A diver who blacked out wakes in the station this many seconds after the boat is back in the cradle.")]
        [SerializeField] private float reviveDelay = 3f;
        [Tooltip("The minutes on site the launch check asks the banks to hold for the divers, beyond the way out and the reserve.")]
        [SerializeField] private float diveAirMinutes = 3f;

        private readonly NetworkVariable<float> air = new NetworkVariable<float>();
        private float airSendTimer;
        private float recallTimer;
        private float dockedSince = -1f;
        private bool emptySaid, reserveSaid;

        /// <summary>Raised on every peer when the recall horn sounds (blasts); the playtest bot listens.</summary>
        public event Action<int> RecallSounded;
        /// <summary>Raised on every peer when the banks run dry at sea.</summary>
        public event Action BanksEmptied;

        /// <summary>Cubic metres of free air in the banks (every peer).</summary>
        public float Air => air.Value;
        public float AirCapacity => Mathf.Max(1f, stats.airCapacity);
        public float Air01 => Mathf.Clamp01(air.Value / AirCapacity);
        /// <summary>The bank's pressure on the gauge, 0..200 bar.</summary>
        public float AirBar => AirModel.Bar(air.Value, AirCapacity);
        public bool HasAir => air.Value > AirModel.Empty;
        public bool AirAtReserve => air.Value <= AirModel.Reserve(GameSession.ActiveConfig, AirCapacity);

        /// <summary>What the plotted dive needs in the banks at the launch (0 when nothing is plotted): the way out at cruise,
        /// three minutes on site for the divers this crew sends, and the reserve, which is the way home.</summary>
        public float DiveAirNeed
        {
            get
            {
                GameSession session = GameSession.Instance;
                MapDefinition map = session != null ? session.SelectedMap : null;
                if (map == null || session.Config == null) return 0f;
                int divers = AirModel.DiversFor(Mathf.Max(1, DiverController.All.Count));
                return AirModel.DiveNeed(session.Config, stats, AirCapacity, map.DistanceMeters, RuinDepth(map), divers, diveAirMinutes);
            }
        }

        public float DiveAirNeedBar => AirModel.Bar(DiveAirNeed, AirCapacity);

        /// <summary>True when the banks hold less than the plotted dive needs: the helm asks for a second hold, and the
        /// checklist's air step stays open.</summary>
        public bool LowAirForDive
        {
            get
            {
                float need = DiveAirNeed;
                return need > 0f && air.Value < need - 0.01f;
            }
        }

        /// <summary>The plotted ruin's depth: where its collar is, or the map's figure when there is none.</summary>
        private static float RuinDepth(MapDefinition map)
        {
            RuinMarker marker = RuinMarker.ForSelectedMap();
            WaterWorld water = WaterWorld.Instance;
            if (marker != null && marker.Map == map && water != null) return water.DepthAt(marker.MooredPosition);
            return map.MaxDepthMeters;
        }

        public void DebugSetAir(float fraction)
        {
            if (!IsServer) return;
            GameSession session = GameSession.Instance;
            if (session == null || session.State == null) return;
            session.State.subAir = Mathf.Clamp01(fraction) * stats.airCapacity;
            air.Value = session.State.subAir;
        }

        // ------------------------------------------------------------------ server

        /// <summary>The banks at spawn: the ledger's charge (filled when unknown, as the resume does).</summary>
        private void ServerInitAir()
        {
            GameSession session = GameSession.Instance;
            if (session != null && session.State != null)
            {
                if (session.State.subAir < 0f) session.State.subAir = stats.airCapacity;
                air.Value = session.State.subAir;
            }
            else
            {
                air.Value = stats.airCapacity;
            }
        }

        /// <summary>Every physics step, whatever the boat is doing.</summary>
        private void ServerBreathe(float dt)
        {
            GameSession session = GameSession.Instance;
            if (session == null || session.State == null || session.Config == null || dt <= 0f) return;
            GameConfig config = session.Config;
            ExpeditionState state = session.State;
            if (state.subAir < 0f) state.subAir = stats.airCapacity;

            bool away = !docked.Value;
            if (away) dockedSince = -1f;
            else if (dockedSince < 0f) dockedSince = Time.time;

            float before = state.subAir;
            bool banks = before > AirModel.Empty;
            float draw = AirModel.BoatDraw(config, away);
            // The crew still standing at sea (aboard or in the water). A crewmate who stayed in the station can't bring the
            // boat home, so they don't count against the tow below.
            int standingAtSea = 0, down = 0;
            bool anyInWater = false;
            float crewLeft = -1f;
            foreach (DiverController d in DiverController.All)
            {
                if (d == null || !d.IsSpawned) continue;
                if (d.ServerBreath.BlackedOut)
                {
                    down++;
                    // Everyone who blacked out wakes in the station once the boat is back in the cradle (D-127).
                    if (!away && !docking.Value && Time.time - dockedSince >= reviveDelay && Time.time - d.ServerDownAt >= reviveDelay)
                        d.ServerRevive(ReviveMessage());
                    continue;
                }

                BreathSource source = SourceOf(d, away);
                if (source == BreathSource.Water)
                {
                    anyInWater = true;
                    if (banks) draw += AirModel.DiverDraw(config, DiverDepth(d));
                }

                d.ServerStepBreath(config, source, banks, dt);
                if (d.ServerBreath.BlackedOut)
                {
                    down++;
                    d.ServerBlackout();
                    Debug.Log($"[Air] diver {d.OwnerClientId} blacked out ({source}, banks {AirModel.Bar(before, stats.airCapacity):0} bar)");
                }
                else if (source != BreathSource.Station)
                {
                    standingAtSea++;
                    crewLeft = Mathf.Max(crewLeft, d.ServerBreath.SecondsLeft(config, source == BreathSource.Water));
                }
            }

            // What the crew at sea could still breathe, for a resume if the session closes now (pass 2, R2-4).
            state.crewAirLeft = away ? crewLeft : -1f;
            state.subAir = AirModel.Draw(before, draw, dt);
            float reserve = AirModel.Reserve(config, stats.airCapacity);
            switch (AirModel.Crossed(before, state.subAir, reserve))
            {
                case AirAlarm.Reserve:
                    recallTimer = config.RecallRepeatSeconds;
                    reserveSaid = true;
                    Debug.Log($"[Air] the banks crossed the reserve line ({AirModel.Bar(state.subAir, stats.airCapacity):0} bar): recall");
                    RecallRpc(3);
                    break;
                case AirAlarm.Empty:
                    Debug.Log("[Air] the banks are empty");
                    emptySaid = true;
                    BanksEmptyRpc();
                    break;
            }

            // Launched short (the helm's second hold), the banks never cross a line at sea, so the word is said once she is out
            // of the cradle: at empty the banks-empty word (pass 1, R1-10), below the reserve the recall's three blasts (pass 2,
            // R2-7). In the cradle the horn's minute starts over, so the first repeat comes a minute after the recall.
            if (!away)
            {
                emptySaid = reserveSaid = false;
                recallTimer = config.RecallRepeatSeconds;
            }
            else if (!launching.Value)
            {
                if (!banks && !emptySaid)
                {
                    emptySaid = reserveSaid = true;
                    Debug.Log("[Air] at sea with the banks empty");
                    BanksEmptyRpc();
                }
                else if (banks && state.subAir <= reserve && !reserveSaid)
                {
                    reserveSaid = true;
                    recallTimer = config.RecallRepeatSeconds;
                    Debug.Log($"[Air] at sea below the reserve line ({AirModel.Bar(state.subAir, stats.airCapacity):0} bar): recall");
                    RecallRpc(3);
                }
            }

            // Below the reserve, the horn again each minute while anyone is still in the water.
            if (away && anyInWater && state.subAir <= reserve && state.subAir > AirModel.Empty)
            {
                recallTimer -= dt;
                if (recallTimer <= 0f)
                {
                    recallTimer = config.RecallRepeatSeconds;
                    RecallRpc(1);
                }
            }

            // The whole crew down at sea: the station's tow comes for her (GameplayLoop §6.6, D-127). It charges the fee and
            // cuts the anchor; the dive counts when the cradle has her. (Counting a crewmate in the station as standing left a
            // co-op boat at sea with everyone aboard down, for good.)
            if (away && down > 0 && standingAtSea == 0 && !docking.Value && !launching.Value && !breached.Value && !releasePending)
            {
                Debug.Log("[Air] the whole crew is down: the station sends the tow");
                ServerTow();
            }
        }

        /// <summary>The boat is leaving the cradle: anyone still down from the last dive wakes in the station first (pass 1,
        /// R1-11: waking waits 3 s in the cradle, and a relaunch inside that took them through the next dive still down).</summary>
        private void ServerWakeTheDown()
        {
            if (!IsServer) return;
            foreach (DiverController d in DiverController.All)
                if (d != null && d.IsSpawned && d.ServerBreath.BlackedOut) d.ServerRevive(ReviveMessage());
        }

        /// <summary>
        /// Where a diver breathes (D-125), worked out on the server from the diver's position and what the server owns: the
        /// hull, the airlock's water and the sea (milestone 3 follow-up, R1-5: it was the owner's lead-boots flag, so a modified
        /// client could claim the station's air at the ruin). The tests are the owner's own (DiverController.MoveWorld and
        /// MoveInterior), so the two agree. The position is still the owner's, as all movement is.
        /// </summary>
        private BreathSource SourceOf(DiverController d, bool away)
        {
            if (!away) return BreathSource.Station;
            float chest = d.ChestHeight;
            bool aboard = false, inAirlockWater = false, inOpenWater = false;
            if (interior != null && d.transform.IsChildOf(transform))
            {
                Vector3 local = interior.WorldToLocal(d.transform.position);
                // Parented to the boat but nowhere in her hull or doorways is a claim the server doesn't take: the sea decides.
                aboard = !interior.ShouldExit(local + Vector3.up * 0.9f);
                SubAirlock airlock = interior.Airlock;
                inAirlockWater = aboard && airlock != null && airlock.SubmergesLocal(local + Vector3.up * chest);
            }

            if (!aboard)
            {
                WaterWorld water = WaterWorld.Instance;
                Vector3 at = d.transform.position + Vector3.up * chest;
                inOpenWater = water != null && water.IsUnderwater(at) && !water.InSwimColumn(at);
            }

            return AirModel.Source(true, aboard, inAirlockWater, inOpenWater);
        }

        private static float DiverDepth(DiverController d)
        {
            WaterWorld water = WaterWorld.Instance;
            return water != null ? water.DepthAt(d.transform.position + Vector3.up * 1.2f) : 0f;
        }

        private string ReviveMessage()
        {
            GameSession session = GameSession.Instance;
            int fee = session != null && session.State != null ? session.LastTowFee : 0;
            return fee > 0 ? $"You came to at Hadal Rest. The station hauled the boat home: tow fee {(session != null ? session.FormatMoney(fee) : "$" + fee)}."
                : "You came to at Hadal Rest.";
        }

        /// <summary>The bank's level for every peer, sent like the fuel (pass 1 of the playtest: no per-frame traffic).</summary>
        private void ServerSendAir(float dt)
        {
            GameSession s = GameSession.Instance;
            if (s == null || s.State == null) return;
            airSendTimer -= dt;
            float a = s.State.subAir;
            bool due = airSendTimer <= 0f && Mathf.Abs(a - air.Value) > 0.01f;
            bool urgent = (a <= AirModel.Empty && air.Value > AirModel.Empty) || a - air.Value > 1f;
            if (!due && !urgent) return;
            air.Value = a;
            airSendTimer = 0.25f;
        }

        // ------------------------------------------------------------------ every peer

        [Rpc(SendTo.Everyone)]
        private void RecallRpc(int blasts)
        {
            StartCoroutine(SoundHorn(blasts));
            RecallSounded?.Invoke(blasts);
            DiverController local = DiverController.Local;
            if (local == null) return;
            // Aboard and in the water alike: the horn carries through the hull and the sea. A crewmate in the station is too
            // far off to hear it, and isn't on the boat's air.
            if (!IsLocalAboard() && (local.NetFlags & DiverController.FlagWeighted) == 0) return;
            Toast.Show(blasts > 1 ? "RECALL. The air banks are at reserve: back to the boat." : "The recall horn. Air at reserve.", 5f);
        }

        private IEnumerator SoundHorn(int blasts)
        {
            Vector3 at = transform.position + transform.up * 3.2f + transform.forward * 3f;
            for (int i = 0; i < blasts; i++)
            {
                AudioDirector.PlayOneShot(SfxId.RecallHorn, at, 1f, transform);
                if (i < blasts - 1) yield return new WaitForSeconds(hornGap + 2.3f);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void BanksEmptyRpc()
        {
            BanksEmptied?.Invoke();
            // Each diver hears their own helmet go quiet (DiverAirEffects); the word goes to those on the boat's air.
            DiverController local = DiverController.Local;
            if (local == null) return;
            bool wet = (local.NetFlags & DiverController.FlagWeighted) != 0;
            if (IsLocalAboard() && !wet) Toast.Show("The air banks are empty. The cabin's going stale: get her home.", 6f);
            else if (wet) Toast.Show("The air banks are empty. On your bail-out bottle: 60 seconds.", 6f);
        }
    }
}
