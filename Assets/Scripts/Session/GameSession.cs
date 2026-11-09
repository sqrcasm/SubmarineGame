using System;
using System.Collections.Generic;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The crew's run. The server owns the authoritative <see cref="ExpeditionState"/> (loaded from / saved to disk) and
    /// runs every transaction through <see cref="EconomyService"/>; clients request transactions by RPC and receive a
    /// JSON snapshot of the state after each change. Also spawns the world's networked objects (submarine, test scrap).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class GameSession : NetworkBehaviour, ISessionProbe
    {
        public static GameSession Instance { get; private set; }
        public static GameConfig ActiveConfig => Instance != null ? Instance.config : null;
        public static System.Random Random { get; } = new System.Random();

        /// <summary>When set before the session spawns (tests), it never loads or writes save files.</summary>
        public static bool DisablePersistence { get; set; }

        /// <summary>Raised on every peer whenever the state (money, upgrades, cargo, selection) changes.</summary>
        public static event Action StateChanged;

        /// <summary>Raised on the requesting peer when one of its transactions completes.</summary>
        public static event Action<TransactionResult> TransactionCompleted;

        /// <summary>Raised on every peer when the Company closes an audit (the expedition board prints the slip).</summary>
        public static event Action<AuditResult> AuditClosed;

        /// <summary>Raised on every peer the moment a cycle's last dive is in (cycle, quota, sold): the board prints the
        /// notice (Pass 2, R-6).</summary>
        public static event Action<int, int, int> AuditDue;

        /// <summary>Raised on every peer when a paid transaction's slip feeds out of a terminal's printer, so every copy of
        /// that terminal prints the same slip (Pass 1, M-1).</summary>
        public static event Action<Slip> SlipPrinted;

        /// <summary>A transaction slip, the same on every peer.</summary>
        public readonly struct Slip
        {
            public readonly TerminalKind Kind;
            public readonly string Label;
            public readonly int MoneyDelta;
            public readonly int Balance;
            public readonly int CrewNumber;
            /// <summary>For a sale, the rate paid in percent (and whose: the Company's on audit day, else Marta's), with the
            /// quota progress after it. -1 for anything else.</summary>
            public readonly int RatePercent;
            public readonly bool CompanyRate;
            public readonly int Sold;
            public readonly int Quota;

            public Slip(TerminalKind kind, string label, int moneyDelta, int balance, int crewNumber, int ratePercent, bool companyRate, int sold, int quota)
            {
                Kind = kind;
                Label = label;
                MoneyDelta = moneyDelta;
                Balance = balance;
                CrewNumber = crewNumber;
                RatePercent = ratePercent;
                CompanyRate = companyRate;
                Sold = sold;
                Quota = quota;
            }
        }

        /// <summary>The number a crew member signs slips with.</summary>
        public static int CrewNumber(ulong clientId) => 4471 + (int)clientId;

        [SerializeField] private GameConfig config;
        [SerializeField] private bool persist = true;
        [SerializeField] private string saveSlot = SaveSystem.DefaultSlot;
        private float saveRetryAt = -1f;
        // While a dive is under way the save is written this often, so a session that ends without a quit (a crash, a killed
        // process) resumes from where the boat was, not from the launch's save (milestone 3 follow-up, R1-4: the resume
        // sailed her home on the fuel and air she launched with).
        private const float SeaSaveSeconds = 10f;
        private float seaSaveAt = -1f;

        /// <summary>Playtest (the chapelquit bot): the next shutdown writes no save, as a killed process doesn't. Consumed
        /// by that shutdown.</summary>
        public static bool DebugSkipClosingSave { get; set; }

        /// <summary>How long the last save took to write (ms), for the playtest bot's log.</summary>
        public float LastSaveMilliseconds { get; private set; }
        /// <summary>When the last save was written (unscaled seconds), for the playtest bot.</summary>
        public float LastSaveAt { get; private set; } = -1f;
        [SerializeField] private GameObject submarinePrefab;
        [SerializeField] private GameObject genericScrapPrefab;
        [SerializeField] private float stowReach = 4f;

        private ExpeditionState state;
        private EconomyService economy;
        private EconomyService quotes;
        private SaveSystem saves;
        private SubmarineStats stats;
        private readonly List<ScrapRecord> scrapScratch = new List<ScrapRecord>();
        private readonly List<CarriedItem> carriedScratch = new List<CarriedItem>();
        private readonly List<ScrapSpawnPoint> lootSpawns = new List<ScrapSpawnPoint>();
        private readonly List<LootPoint> lootPoints = new List<LootPoint>();
        private readonly List<LootDrop> lootDrops = new List<LootDrop>();

        public GameConfig Config => config;
        public ExpeditionState State => state;
        public SubmarineStats Stats => stats;
        public EconomyService Quotes => quotes;
        public bool IsReady => state != null;
        public int Money => state != null ? state.money : 0;

        // Read every frame by the HUD, ruin markers and the threat director: cached, and looked up again only when the
        // id string in the state is a different instance (every state change or snapshot replaces it).
        private string cachedDifficultyId, cachedMapId;
        private DifficultyDefinition cachedDifficulty;
        private MapDefinition cachedMap;

        public DifficultyDefinition Difficulty
        {
            get
            {
                if (state == null || config == null) return null;
                if (cachedDifficulty == null || !ReferenceEquals(cachedDifficultyId, state.difficultyId))
                {
                    cachedDifficultyId = state.difficultyId;
                    cachedDifficulty = config.FindDifficulty(state.difficultyId) ?? config.DefaultDifficulty;
                }

                return cachedDifficulty;
            }
        }

        public MapDefinition SelectedMap
        {
            get
            {
                if (state == null || config == null) return null;
                if (!ReferenceEquals(cachedMapId, state.selectedMapId))
                {
                    cachedMapId = state.selectedMapId;
                    cachedMap = config.FindMap(state.selectedMapId);
                }

                return cachedMap;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            DebugSkipClosingSave = false;
            StateChanged = null;
            TransactionCompleted = null;
            AuditClosed = null;
            AuditDue = null;
            SlipPrinted = null;
        }

        public string FormatMoney(int amount) => config != null ? config.FormatMoney(amount) : "$" + amount;

        // ------------------------------------------------------------------ lifecycle

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (IsServer)
            {
                bool usePersistence = persist && !DisablePersistence && !RuntimeFlags.DisablePersistence;
                saves = new SaveSystem(usePersistence ? (ISaveStorage)new FileSaveStorage() : new MemorySaveStorage());
                LoadResult loaded = usePersistence ? saves.Load(out state, saveSlot) : LoadResult.NoSave;
                if (loaded == LoadResult.Corrupt || loaded == LoadResult.NewerVersion)
                {
                    // Never save over a file we couldn't read (CR-16): keep it beside the new one.
                    string backup = saves.SetAside(saveSlot);
                    Debug.LogWarning($"[Save] {saveSlot} could not be read ({loaded}); kept as {backup}.json, starting a new expedition.");
                    Toast.Show(loaded == LoadResult.NewerVersion ? "Save from a newer version kept aside. New expedition." : "Save damaged: kept aside. New expedition.", 6f);
                }

                if (loaded != LoadResult.Loaded || state == null) state = ExpeditionState.CreateNew(config, CrewSize);
                if (config != null && config.FindMap(state.selectedMapId) == null && config.DefaultMap != null) state.selectedMapId = config.DefaultMap.Id;
                economy = new EconomyService(config, state);
                quotes = economy;
                // A save from before the quota opens cycle 1 here, and a dive that was under way when the game closed
                // ends here: the sub is back in the cradle, so the dive is used.
                bool atSea = state.expeditionStarted;
                int money0 = state.money, hold0 = state.cargoHold.Count;
                if (economy.Resume(CrewSize) && atSea)
                    ReportResumedAtSea(money0 - state.money, hold0 - state.cargoHold.Count, economy.ResumeFuelHome, economy.ResumeAirHome,
                        economy.ResumeTowed, economy.ResumeAirGaveOut);
                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                ServerSpawnWorld();
                Save();
                RaiseChanged();
            }
            else
            {
                RequestSnapshotRpc();
            }
        }

        /// <summary>The last session closed at sea: say what coming home cost, as the tow at sea does (pass 3: a reload took
        /// the fee and the flooded hold without a word), and what the trip home burned (D-134).</summary>
        private void ReportResumedAtSea(int towFee, int lost, float fuelHome, float airHome, bool towed, bool airGaveOut)
        {
            float capacity = economy.CurrentStats.airCapacity;
            Debug.Log($"[Quota] the last session closed at sea: that dive is used ({state.divesLeft} left, audit day {state.auditDay}), towed {towed}, tow fee {towFee}, " +
                      $"hold lost {lost}, the trip home {fuelHome:0.0} L and {airHome:0.0} m3{(airGaveOut ? ", the air gave out on the way" : "")}");
            string trip = fuelHome > 0f ? $"{fuelHome:0} L of fuel" + (airHome > 0f ? $" and {AirModel.Bar(airHome, capacity):0} bar of air" : "") : null;
            // Worded from the tow itself, not from the money taken: a broke crew's tow costs nothing (pass 2, R2-6).
            string fee = towFee > 0 ? $", fee {FormatMoney(towFee)}" : string.Empty;
            string message = "Last session ended at sea. " + (towed
                ? (airGaveOut ? $"The air gave out on the way home: towed{fee}."
                    : trip != null ? $"Ran dry on the way home on {trip}: towed{fee}." : $"Towed home{fee}.")
                : (trip != null ? $"Sailed home: {trip}." : "Back in the cradle."));
            if (lost > 0) message += lost == 1 ? " The flooded hold lost 1 piece." : $" The flooded hold lost {lost} pieces.";
            message += state.auditDay ? " Audit day: close the audit at the board." : " The dive counts.";
            Toast.Show(message, 7f);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                bool killed = DebugSkipClosingSave;
                DebugSkipClosingSave = false;
                if (killed) Debug.Log("[Save] closing save skipped (playtest: a killed process)");
                else Save();
                if (NetworkManager != null)
                {
                    NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                    NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
                }
            }

            if (Instance == this) Instance = null;
        }

        private void OnApplicationQuit()
        {
            if (IsServer && !DebugSkipClosingSave) Save();
        }

        /// <summary>Players in the session, the host included (server only). The quota is sized for it until the
        /// cycle's first launch.</summary>
        private int CrewSize => NetworkManager != null && NetworkManager.IsServer ? Mathf.Max(1, NetworkManager.ConnectedClientsIds.Count) : 1;

        private void OnClientConnected(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId || state == null) return;
            // A late joiner gets the current cycle. Joining before the cycle's first launch also resizes its quota, and
            // then every peer needs the new snapshot.
            if (economy.SetCrew(CrewSize)) ServerCommit();
            else SnapshotRpc(JsonUtility.ToJson(state), RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (!IsSpawned || state == null || clientId == NetworkManager.ServerClientId || NetworkManager.ShutdownInProgress) return;
            // The leaving player may still be in the list while the callback runs.
            int crew = 0;
            foreach (ulong id in NetworkManager.ConnectedClientsIds)
            {
                if (id != clientId) crew++;
            }

            if (economy.SetCrew(Mathf.Max(1, crew))) ServerCommit();
        }

        private void ServerSpawnWorld()
        {
            if (SubmarineVessel.Main == null && submarinePrefab != null)
            {
                DockingPort dock = DockingPort.FindNearest(Vector3.zero, float.MaxValue);
                Vector3 pos = dock != null ? dock.DockedPosition : Vector3.zero;
                Quaternion rot = dock != null ? dock.DockedRotation : Quaternion.identity;
                GameObject sub = Instantiate(submarinePrefab, pos, rot);
                sub.GetComponent<NetworkObject>().Spawn(true);
            }

            ServerSpawnStash();
        }

        /// <summary>The station's one-off scrap (the dock stash) that this ledger hasn't taken yet. (A ruin's loot points are
        /// rolled at each launch instead: <see cref="ServerRollRuin"/>.)</summary>
        private void ServerSpawnStash()
        {
            List<ScrapSpawnPoint> points = ScrapSpawnPoint.All;
            for (int i = 0; i < points.Count; i++)
            {
                ScrapSpawnPoint p = points[i];
                if (p == null || p.Item == null || p.Map != null) continue;
                if (state != null && state.collectedSpawns.Contains(p.SpawnId)) continue;
                int index = config.IndexOfItem(p.Item);
                int value = p.PresetValue > 0 ? p.PresetValue : p.Item.RollValue(Random);
                ServerSpawnScrap(new CarriedItem(index, value), p.transform.position, p.transform.rotation, p.SpawnId);
            }
        }

        /// <summary>A fired crew's world goes with its ledger (Pass 1, C-3): scrap left lying in the station is taken, and
        /// the dock stash is put back, so the new crew starts as a new expedition does. (Before, a crew about to be fired
        /// could drop its scrap on the deck, close the audit short and sell it after.)</summary>
        private void ServerResetScrap()
        {
            foreach (ScrapPickup pickup in FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude))
            {
                if (pickup != null && pickup.IsSpawned) pickup.NetworkObject.Despawn(true);
            }

            ServerSpawnStash();
        }

        /// <summary>
        /// The plotted ruin's salvage for this dive (milestone 2, GameplayLoop §8): its spawn table rolled over its loot
        /// points when the boat launches. Ruin loot is new every dive, not a one-off like the stash, so nothing about it goes
        /// in the save; whatever an earlier dive left lying at sea is cleared first.
        /// </summary>
        private void ServerRollRuin(MapDefinition map)
        {
            ServerClearSea();
            if (map == null || config == null) return;
            lootSpawns.Clear();
            lootPoints.Clear();
            List<ScrapSpawnPoint> all = ScrapSpawnPoint.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == null || all[i].Map != map) continue;
                lootSpawns.Add(all[i]);
                lootPoints.Add(all[i].LootPoint);
            }

            RuinLoot.Roll(map, lootPoints, Random, lootDrops);
            int total = 0;
            for (int i = 0; i < lootDrops.Count; i++)
            {
                LootDrop d = lootDrops[i];
                Transform at = lootSpawns[d.Point].transform;
                ServerSpawnScrap(new CarriedItem(config.IndexOfItem(d.Item), d.Value), at.position, at.rotation);
                total += d.Value;
            }

            Debug.Log($"[Ruin] {map.Id}: {lootDrops.Count} pieces on {lootPoints.Count} points, value {total}");
        }

        /// <summary>Clears the sea: when the boat is home (docked or towed) whatever lies out there, the ruin's salvage and
        /// anything dropped outside, is lost to it; and at a launch, before the new roll. Scrap in the station stays.
        /// Returns the pieces cleared.</summary>
        public int ServerClearSea()
        {
            if (!IsServer) return 0;
            int cleared = 0;
            WaterWorld water = WaterWorld.Instance;
            foreach (ScrapPickup pickup in FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude))
            {
                if (pickup == null || !pickup.IsSpawned) continue;
                if (water != null && water.TryGetPocket(pickup.transform.position, out AirPocketVolume pocket) && pocket.IsInterior) continue;
                pickup.NetworkObject.Despawn(true);
                cleared++;
            }

            if (cleared > 0) Debug.Log($"[Ruin] the boat is home: {cleared} pieces left at sea are gone");
            // Flares, burning or spent, go with it (milestone 4); one struck in the station's pool stays as scrap does.
            for (int i = Flare.All.Count - 1; i >= 0; i--)
            {
                Flare flare = Flare.All[i];
                if (flare == null || !flare.IsSpawned) continue;
                if (water != null && water.TryGetPocket(flare.transform.position, out AirPocketVolume pocket) && pocket.IsInterior) continue;
                flare.NetworkObject.Despawn(true);
            }

            return cleared;
        }

        /// <summary>Records that the scrap from a spawn point was taken, so it does not respawn on the next session.</summary>
        public void ServerMarkCollected(string spawnId)
        {
            if (!IsServer || state == null || string.IsNullOrEmpty(spawnId) || state.collectedSpawns.Contains(spawnId)) return;
            state.collectedSpawns.Add(spawnId);
            ServerCommit();
        }

        public void ServerSpawnScrap(CarriedItem item, Vector3 position, Quaternion rotation, string spawnId = null)
        {
            if (!IsServer) return;
            ItemDefinition def = item.ItemIndex >= 0 && item.ItemIndex < config.Items.Count ? config.Items[item.ItemIndex] : null;
            GameObject prefab = def != null && def.WorldPrefab != null ? def.WorldPrefab : genericScrapPrefab;
            if (prefab == null) return;
            GameObject go = Instantiate(prefab, position, rotation);
            var pickup = go.GetComponent<ScrapPickup>();
            if (pickup != null)
            {
                pickup.ServerInit(item.ItemIndex, item.Value);
                pickup.ServerSpawnId = spawnId;
            }
            go.GetComponent<NetworkObject>().Spawn(true);
        }

        // ------------------------------------------------------------------ state replication

        /// <summary>Writes the save. A failed write (a locked file, a full disk) never throws into the transaction that
        /// asked for it (CR-16): it is retried every few seconds until it lands.</summary>
        private void Save() => Save(false);

        /// <summary>
        /// Writes the save, now or in the background. In the background (the save at sea every few seconds, R1-4) only the
        /// serializing is done on the main thread and the file is written on a worker (milestone 3 follow-up: the whole write
        /// took ~8 ms of a frame). Every save takes a number, and a write never lands over a later one, so a background write
        /// still on its way can't put back an older state than a transaction's save made after it.
        /// </summary>
        private void Save(bool background)
        {
            if (saves == null || state == null) return;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            string json = saves.Serialize(StateToSave());
            long sequence = ++saveSequence;
            LastSaveAt = Time.unscaledTime;
            if (background)
            {
                LastSaveMilliseconds = MillisecondsSince(started);
                System.Threading.Tasks.Task.Run(() => WriteSave(json, sequence, false));
                return;
            }

            try
            {
                WriteSave(json, sequence, true);
                LastSaveMilliseconds = MillisecondsSince(started);
                if (saveRetryAt > 0f) Debug.Log("[Save] write recovered");
                saveRetryAt = -1f;
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                if (saveRetryAt < 0f) Debug.LogWarning("[Save] write failed, retrying: " + e.Message);
                saveRetryAt = Time.unscaledTime + 3f;
            }
        }

        private readonly object saveWriteLock = new object();
        private long saveSequence, savedSequence;
        private volatile string backgroundSaveError;

        /// <summary>How long the last background write took on its worker (ms), for the playtest bot's log.</summary>
        public float LastBackgroundWriteMilliseconds { get; private set; }

        /// <summary>Any thread. Skips a save older than one already written.</summary>
        private void WriteSave(string json, long sequence, bool rethrow)
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                lock (saveWriteLock)
                {
                    if (sequence <= savedSequence) return;
                    saves.Write(json, saveSlot);
                    savedSequence = sequence;
                }

                if (!rethrow) LastBackgroundWriteMilliseconds = MillisecondsSince(started);
            }
            catch (Exception e) when (!rethrow && (e is System.IO.IOException || e is UnauthorizedAccessException))
            {
                backgroundSaveError = e.Message;   // the main thread retries (Update)
            }
        }

        private static float MillisecondsSince(long timestamp) =>
            (float)((System.Diagnostics.Stopwatch.GetTimestamp() - timestamp) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);

        private void Update()
        {
            if (!IsServer) return;
            string failed = backgroundSaveError;
            if (failed != null)
            {
                backgroundSaveError = null;
                if (saveRetryAt < 0f) Debug.LogWarning("[Save] write failed, retrying: " + failed);
                saveRetryAt = Time.unscaledTime + 3f;
            }

            if (saveRetryAt > 0f && Time.unscaledTime >= saveRetryAt) Save();
            // At sea: the tank, the banks and the crew's breathing written every few seconds (R1-4). The launch saved already.
            if (state == null || !state.expeditionStarted)
            {
                seaSaveAt = -1f;
            }
            else if (seaSaveAt < 0f)
            {
                seaSaveAt = Time.unscaledTime + SeaSaveSeconds;
            }
            else if (Time.unscaledTime >= seaSaveAt)
            {
                seaSaveAt = Time.unscaledTime + SeaSaveSeconds;
                Save(true);
            }
        }

        /// <summary>The state as it is saved: the flares in the divers' pouches go back in the stores (milestone 4, D-145), since
        /// a resumed session starts with empty pouches that fill from the stores again.</summary>
        private ExpeditionState StateToSave()
        {
            int pouched = DiverFlares.TotalPouched();
            if (pouched <= 0) return state;
            ExpeditionState copy = state.Clone();
            copy.AddStores(FlareModel.ItemId, pouched);
            return copy;
        }

        /// <summary>A diver's pouch takes what it can from the boat's stores, up to <paramref name="capacity"/> (milestone 4).
        /// <paramref name="apply"/> writes the pouch's new count before the stores are committed, so no save has the flares in
        /// neither (pass 1, R1-2); at sea the save goes to the worker, as the save every few seconds does.</summary>
        public void ServerDrawFlares(int pouch, int capacity, Action<int> apply)
        {
            if (!IsServer || state == null) return;
            int after = FlareModel.TopUp(state, pouch, capacity);
            if (after == pouch) return;
            apply?.Invoke(after);
            SubmarineVessel boat = SubmarineVessel.Main;
            ServerCommit(boat != null && !boat.IsDocked);
        }

        /// <summary>A pouch that left puts its flares back in the stores (pass 1, R1-2). While the session closes, the closing
        /// save writes them; otherwise they are saved in the background and sent to every peer.</summary>
        public void ServerReturnFlares(int count)
        {
            if (!IsServer || state == null || count <= 0) return;
            state.AddStores(FlareModel.ItemId, count);
            Debug.Log($"[Flare] {count} flares back in the stores from a pouch that left");
            if (NetworkManager == null || NetworkManager.ShutdownInProgress || !IsSpawned) return;
            ServerCommit(true);
        }

        private void RaiseChanged()
        {
            stats = config != null ? SubmarineStats.Compute(config.SubmarineStats, state, config) : default;
            StateChanged?.Invoke();
        }

        private void ServerCommit() => ServerCommit(false);

        private void ServerCommit(bool backgroundSave)
        {
            Save(backgroundSave);
            RaiseChanged();
            SnapshotRpc(JsonUtility.ToJson(state), RpcTarget.NotServer);
        }

        [Rpc(SendTo.Server)]
        private void RequestSnapshotRpc(RpcParams rpcParams = default)
        {
            if (state != null) SnapshotRpc(JsonUtility.ToJson(state), RpcTarget.Single(rpcParams.Receive.SenderClientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void SnapshotRpc(string json, RpcParams rpcParams)
        {
            if (IsServer) return;
            state = JsonUtility.FromJson<ExpeditionState>(json);
            quotes = new EconomyService(config, state);
            RaiseChanged();
        }

        private void Reply(ulong clientId, in TransactionResult result, SfxId successSound)
        {
            ResultRpc((int)result.Status, result.MoneyDelta, result.Amount, result.Message ?? string.Empty, (int)successSound,
                RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void ResultRpc(int status, int moneyDelta, float amount, string message, int successSound, RpcParams rpcParams)
        {
            var result = new TransactionResult((TransactionStatus)status, moneyDelta, amount, message);
            AudioDirector.PlayUI(result.Success ? (SfxId)successSound : SfxId.UiDeny);
            if (!string.IsNullOrEmpty(message)) Toast.Show(message, result.Success ? 3f : 4f);
            TransactionCompleted?.Invoke(result);
        }

        private void Complete(in TransactionResult result, ulong clientId, SfxId successSound)
        {
            if (result.Success) ServerCommit();
            Reply(clientId, result, successSound);
        }

        /// <summary>A paid transaction: committed and answered as usual, then every peer's terminal of this kind prints the
        /// slip (Pass 1, M-1: the requester's own copy of the terminal used to be the only one that printed). A sale's slip
        /// also carries the rate paid and the quota progress.</summary>
        private void CompletePaid(in TransactionResult result, ulong clientId, SfxId successSound, TerminalKind kind, string label)
        {
            Complete(result, clientId, successSound);
            if (!result.Success || result.MoneyDelta == 0) return;
            bool sale = kind == TerminalKind.Salvage && result.MoneyDelta > 0;
            SlipRpc((int)kind, label, result.MoneyDelta, state.money, CrewNumber(clientId), sale ? Mathf.RoundToInt(economy.SaleRate * 100f) : -1,
                state.auditDay, state.soldThisCycle, state.quotaTarget);
        }

        [Rpc(SendTo.Everyone)]
        private void SlipRpc(int kind, string label, int moneyDelta, int balance, int crewNumber, int ratePercent, bool companyRate, int sold, int quota)
        {
            SlipPrinted?.Invoke(new Slip((TerminalKind)kind, label, moneyDelta, balance, crewNumber, ratePercent, companyRate, sold, quota));
        }

        private static string Liters(float liters) => Mathf.RoundToInt(liters).ToString("000");

        private bool SubDocked()
        {
            SubmarineVessel sub = SubmarineVessel.Main;
            return sub != null && sub.IsDocked;
        }

        private static TransactionResult Fail(TransactionStatus status, string message) => TransactionResult.Fail(status, message);

        // CR-14: a client's transaction must come from a diver standing at a terminal of the right kind (with slack
        // for latency). The host owns the save anyway, so its own requests (and the capture tools') are trusted.
        private const float TerminalReach = 4.5f;

        private bool AtTerminal(ulong sender, TerminalKind kind)
        {
            if (sender == NetworkManager.ServerClientId) return true;
            return DiverController.TryGet(sender, out DiverController diver) && StationTerminal.AnyWithin(kind, diver.transform.position, TerminalReach);
        }

        private bool RefuseAway(ulong sender, TerminalKind kind)
        {
            if (AtTerminal(sender, kind)) return false;
            Reply(sender, Fail(TransactionStatus.Invalid, "Step up to the terminal."), SfxId.None);
            return true;
        }

        // ------------------------------------------------------------------ transactions (any peer → server)

        // Purchases and sales go at the price their requester was shown, or not at all (D-96, D-103): the request carries
        // it, and the server refuses one whose price has changed in between (an audit closing or opening, a crewmate's
        // difficulty change, another purchase). The requester's screen then shows the new price.

        /// <summary>Pumps up to <paramref name="liters"/> at <paramref name="seenPricePerLiter"/>, the price on the
        /// pump.</summary>
        public void RequestBuyFuel(float liters, float seenPricePerLiter) => BuyFuelRpc(liters, seenPricePerLiter);
        /// <summary>Charges the banks with up to <paramref name="cubicMetres"/> at <paramref name="seenPricePerCubicMetre"/>, the
        /// price on the pump (milestone 3).</summary>
        public void RequestBuyAir(float cubicMetres, float seenPricePerCubicMetre) => BuyAirRpc(cubicMetres, seenPricePerCubicMetre);
        public void RequestRepair() => RepairRpc();
        /// <summary>Buys the tier after <paramref name="seenLevel"/> for <paramref name="seenCost"/>: a second press before
        /// the first one's snapshot arrives is refused instead of buying the tier after that (pass 2).</summary>
        public void RequestBuyUpgrade(UpgradeDefinition upgrade, int seenLevel, int seenCost) => UpgradeRpc(config.IndexOfUpgrade(upgrade), seenLevel, seenCost);
        public void RequestBuySupply(ItemDefinition item) => SupplyRpc(config.IndexOfItem(item));
        /// <summary>Sells for <paramref name="seenTotal"/>, the price on the exchange, into <paramref name="seenCycle"/>'s
        /// quota. Refused when either has changed (pass 2: a hold priced at the Company rate could land at Marta's after
        /// a crewmate closed the audit; pass 3: a difficulty change could reprice it).</summary>
        public void RequestSellCarried(int seenCycle, int seenTotal) => SellCarriedRpc(seenCycle, seenTotal);
        public void RequestSellHold(int seenCycle, int seenTotal) => SellHoldRpc(seenCycle, seenTotal);
        public void RequestStowCargo() => StowRpc();
        public void RequestTakeCargo() => TakeRpc();
        public void RequestSelectMap(MapDefinition map) => SelectMapRpc(IndexOf(config.Maps, map));
        public void RequestSetDifficulty(DifficultyDefinition difficulty) => DifficultyRpc(IndexOf(config.Difficulties, difficulty));
        public void RequestCloseAudit() => CloseAuditRpc();
        public void RequestResetSave() => ResetRpc();

        private static int IndexOf<T>(IReadOnlyList<T> list, T item) where T : class
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == item) return i;
            }

            return -1;
        }

        [Rpc(SendTo.Server)]
        private void BuyFuelRpc(float liters, float seenPricePerLiter, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (RefuseAway(sender, TerminalKind.FuelPump)) return;
            if (!SubDocked())
            {
                Reply(sender, Fail(TransactionStatus.Locked, "Dock the submarine to take on fuel."), SfxId.None);
                return;
            }

            if (RefuseRepriced(sender, !Mathf.Approximately(seenPricePerLiter, economy.FuelPricePerLiter))) return;
            TransactionResult result = economy.BuyFuel(liters);
            CompletePaid(result, sender, SfxId.FuelPump, TerminalKind.FuelPump, "DIESEL BLEND " + Liters(result.Amount) + " L");
        }

        [Rpc(SendTo.Server)]
        private void BuyAirRpc(float cubicMetres, float seenPricePerCubicMetre, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (RefuseAway(sender, TerminalKind.FuelPump)) return;
            if (!SubDocked())
            {
                Reply(sender, Fail(TransactionStatus.Locked, "Dock the submarine to charge the banks."), SfxId.None);
                return;
            }

            if (RefuseRepriced(sender, !Mathf.Approximately(seenPricePerCubicMetre, economy.AirPricePerCubicMetre))) return;
            TransactionResult result = economy.BuyAir(cubicMetres);
            float bar = result.Success ? AirModel.Bar(result.Amount, Mathf.Max(1f, economy.CurrentStats.airCapacity)) : 0f;
            CompletePaid(result, sender, SfxId.FuelPump, TerminalKind.FuelPump, "COMPRESSED AIR " + Mathf.RoundToInt(bar).ToString("000") + " BAR");
        }

        [Rpc(SendTo.Server)]
        private void RepairRpc(RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (RefuseAway(sender, TerminalKind.Workshop)) return;
            if (!SubDocked())
            {
                Reply(sender, Fail(TransactionStatus.Locked, "Dock the submarine to patch the hull."), SfxId.None);
                return;
            }

            CompletePaid(economy.RepairHull(), sender, SfxId.Repair, TerminalKind.Workshop, "HULL PATCH");
        }

        [Rpc(SendTo.Server)]
        private void UpgradeRpc(int index, int seenLevel, int seenCost, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (index < 0 || index >= config.Upgrades.Count)
            {
                Reply(sender, Fail(TransactionStatus.Invalid, "Unknown upgrade."), SfxId.None);
                return;
            }

            if (RefuseAway(sender, TerminalKind.Workshop)) return;

            if (!SubDocked())
            {
                Reply(sender, Fail(TransactionStatus.Locked, "Upgrades are fitted in the dock."), SfxId.None);
                return;
            }

            UpgradeDefinition upgrade = config.Upgrades[index];
            if (economy.GetUpgradeLevel(upgrade) != seenLevel)
            {
                Reply(sender, Fail(TransactionStatus.NothingToDo, $"{upgrade.DisplayName} is already Mk {economy.GetUpgradeLevel(upgrade)}."), SfxId.None);
                return;
            }

            if (RefuseRepriced(sender, seenCost != economy.QuoteUpgrade(upgrade))) return;
            TransactionResult result = economy.BuyUpgrade(upgrade);
            CompletePaid(result, sender, SfxId.UpgradeInstall, TerminalKind.Workshop, upgrade.DisplayName.ToUpperInvariant() + " MK " + Mathf.RoundToInt(result.Amount));
        }

        [Rpc(SendTo.Server)]
        private void SupplyRpc(int index, RpcParams rpcParams = default)
        {
            ItemDefinition item = index >= 0 && index < config.Items.Count ? config.Items[index] : null;
            if (RefuseAway(rpcParams.Receive.SenderClientId, TerminalKind.Supplies)) return;
            CompletePaid(economy.BuySupply(item), rpcParams.Receive.SenderClientId, SfxId.UiBuy, TerminalKind.Supplies,
                item != null ? item.DisplayName.ToUpperInvariant() : "REQUISITION");
        }

        /// <summary>Refuses a request whose price has changed since its requester read it (D-96, D-103).</summary>
        private bool RefuseRepriced(ulong sender, bool repriced)
        {
            if (!repriced) return false;
            Reply(sender, Fail(TransactionStatus.Locked, "The price has changed. Check it."), SfxId.None);
            return true;
        }

        /// <summary>A sale that would land in another cycle, or for another total, than its seller read is refused, before
        /// anything leaves their hands or the hold.</summary>
        private bool RefuseStaleSale(ulong sender, int seenCycle, int seenTotal, List<ScrapRecord> scrap)
        {
            if (seenCycle != state.cycle)
            {
                Reply(sender, Fail(TransactionStatus.Locked, "The audit has closed: Marta buys again. Check the price."), SfxId.None);
                return true;
            }

            return RefuseRepriced(sender, seenTotal != economy.QuoteScrap(scrap));
        }

        [Rpc(SendTo.Server)]
        private void SellCarriedRpc(int seenCycle, int seenTotal, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (!DiverController.TryGet(sender, out DiverController diver) || diver.Inventory == null) return;
            if (RefuseAway(sender, TerminalKind.Salvage)) return;
            scrapScratch.Clear();
            for (int i = 0; i < diver.Inventory.Count; i++)
            {
                CarriedItem c = diver.Inventory[i];
                string id = c.ItemIndex >= 0 && c.ItemIndex < config.Items.Count ? config.Items[c.ItemIndex].Id : "scrap";
                scrapScratch.Add(new ScrapRecord(id, c.Value));
            }

            if (RefuseStaleSale(sender, seenCycle, seenTotal, scrapScratch)) return;
            carriedScratch.Clear();
            diver.Inventory.ServerTakeAll(carriedScratch);
            CompletePaid(economy.SellScrap(scrapScratch), sender, SfxId.UiSell, TerminalKind.Salvage, "SALVAGE  " + scrapScratch.Count.ToString("00") + " PCS");
        }

        [Rpc(SendTo.Server)]
        private void SellHoldRpc(int seenCycle, int seenTotal, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (RefuseAway(sender, TerminalKind.Salvage)) return;
            if (!SubDocked())
            {
                Reply(sender, Fail(TransactionStatus.Locked, "The cargo hold can only be unloaded in the dock."), SfxId.None);
                return;
            }

            scrapScratch.Clear();
            scrapScratch.AddRange(state.cargoHold);
            if (RefuseStaleSale(sender, seenCycle, seenTotal, scrapScratch)) return;
            TransactionResult result = economy.SellScrap(scrapScratch);
            if (result.Success) state.cargoHold.Clear();
            CompletePaid(result, sender, SfxId.UiSell, TerminalKind.Salvage, "CARGO HOLD  " + scrapScratch.Count.ToString("00") + " PCS");
        }

        [Rpc(SendTo.Server)]
        private void StowRpc(RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (!DiverController.TryGet(sender, out DiverController diver) || diver.Inventory == null || !NearHold(diver)) return;
            carriedScratch.Clear();
            diver.Inventory.ServerTakeAll(carriedScratch);
            if (carriedScratch.Count == 0) return;
            ServerStow(carriedScratch);
            Reply(sender, new TransactionResult(TransactionStatus.Ok, 0, carriedScratch.Count,
                carriedScratch.Count == 1 ? "Stowed 1 item in the hold." : "Stowed " + carriedScratch.Count + " items in the hold."), SfxId.Drop);
        }

        /// <summary>Puts carried pieces in the boat's hold and commits: stowing, and what a diver who blacks out aboard was
        /// holding (milestone 3).</summary>
        public void ServerStow(List<CarriedItem> pieces)
        {
            if (!IsServer || state == null || pieces == null || pieces.Count == 0) return;
            for (int i = 0; i < pieces.Count; i++)
            {
                CarriedItem c = pieces[i];
                string id = c.ItemIndex >= 0 && c.ItemIndex < config.Items.Count ? config.Items[c.ItemIndex].Id : "scrap";
                state.cargoHold.Add(new ScrapRecord(id, c.Value));
            }

            ServerCommit();
        }

        [Rpc(SendTo.Server)]
        private void TakeRpc(RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (!DiverController.TryGet(sender, out DiverController diver) || diver.Inventory == null || !NearHold(diver)) return;
            if (state.cargoHold.Count == 0 || diver.Inventory.IsFull) return;
            ScrapRecord last = state.cargoHold[state.cargoHold.Count - 1];
            ItemDefinition def = config.FindItem(last.itemId);
            if (!diver.Inventory.ServerTryAdd(new CarriedItem(def != null ? config.IndexOfItem(def) : -1, last.value))) return;
            state.cargoHold.RemoveAt(state.cargoHold.Count - 1);
            ServerCommit();
            Reply(sender, new TransactionResult(TransactionStatus.Ok, 0, 1, string.Empty), SfxId.PickUp);
        }

        private bool NearHold(DiverController diver)
        {
            CargoHold hold = SubmarineVessel.Main != null ? SubmarineVessel.Main.GetComponentInChildren<CargoHold>() : null;
            if (hold == null) return true;
            return (hold.transform.position - diver.transform.position).sqrMagnitude <= stowReach * stowReach;
        }

        [Rpc(SendTo.Server)]
        private void SelectMapRpc(int index, RpcParams rpcParams = default)
        {
            MapDefinition map = index >= 0 && index < config.Maps.Count ? config.Maps[index] : null;
            if (RefuseAway(rpcParams.Receive.SenderClientId, TerminalKind.ExpeditionBoard)) return;
            Complete(economy.SelectMap(map), rpcParams.Receive.SenderClientId, SfxId.UiClick);
        }

        [Rpc(SendTo.Server)]
        private void DifficultyRpc(int index, RpcParams rpcParams = default)
        {
            DifficultyDefinition d = index >= 0 && index < config.Difficulties.Count ? config.Difficulties[index] : null;
            // The difficulty sizes the quota now, so it is set at the board like the course (pass 2: it had no reach check).
            if (RefuseAway(rpcParams.Receive.SenderClientId, TerminalKind.ExpeditionBoard)) return;
            Complete(economy.SetDifficulty(d), rpcParams.Receive.SenderClientId, SfxId.UiClick);
        }

        [Rpc(SendTo.Server)]
        private void ResetRpc(RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (sender != NetworkManager.ServerClientId) return;   // host only
            if (!SubDocked())
            {
                Reply(sender, Fail(TransactionStatus.Locked, "Dock before starting over."), SfxId.None);
                return;
            }

            // The same start-over as firing (pass 2: this one used to leave the divers' hands and the loose scrap, so a
            // crew about to be fired could start over instead and keep them).
            state.ResetToNew(config, CrewSize);
            ServerClearCrewWorld();
            Complete(new TransactionResult(TransactionStatus.Ok, 0, 0f, "New expedition ledger opened."), sender, SfxId.Register);
        }

        // ------------------------------------------------------------------ the audit (GameplayLoop §3)

        [Rpc(SendTo.Server)]
        private void CloseAuditRpc(RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (RefuseAway(sender, TerminalKind.ExpeditionBoard)) return;
            AuditResult audit = economy.CloseAudit(CrewSize);
            if (!audit.Closed)
            {
                Reply(sender, audit.ToTransaction(), SfxId.None);
                return;
            }

            // Fired: the hold, stores and upgrades went with the ledger (reset in place); what the divers carry and what lies
            // in the station go too, and the dock stash is put back for the new crew.
            if (audit.Fired) ServerClearCrewWorld();
            Debug.Log($"[Quota] audit, cycle {audit.Cycle}: sold {audit.Sold} of {audit.Quota}, " +
                      (audit.Met ? $"met, overtime {audit.Overtime}, next quota {audit.NextQuota}" : "missed: crew terminated, new ledger"));
            ServerCommit();
            Reply(sender, audit.ToTransaction(), audit.Met ? SfxId.Register : SfxId.None);
            AuditClosedRpc(audit.Cycle, audit.Quota, audit.Sold, audit.Overtime, audit.NextQuota, audit.NextDives, audit.Met);
        }

        /// <summary>Every peer's copy of the board prints the same slip (sent after the snapshot and the reply).</summary>
        [Rpc(SendTo.Everyone)]
        private void AuditClosedRpc(int cycle, int quota, int sold, int overtime, int nextQuota, int nextDives, bool met)
        {
            AuditResult audit = met
                ? AuditResult.Passed(cycle, quota, sold, overtime, nextQuota, nextDives, string.Empty)
                : AuditResult.Terminated(cycle, quota, sold, string.Empty);
            AuditClosed?.Invoke(audit);
        }

        /// <summary>Scrub the dive this crew member's board shows (the count makes a second, stale scrub harmless).</summary>
        public void RequestScrubDive(int seenDivesLeft) => ScrubDiveRpc(seenDivesLeft);

        /// <summary>Docked with a dry tank, the crew writes off the next dive at the board (Pass 1, C-1), so a crew with no
        /// money for fuel still reaches its audit.</summary>
        [Rpc(SendTo.Server)]
        private void ScrubDiveRpc(int seenDivesLeft, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (RefuseAway(sender, TerminalKind.ExpeditionBoard)) return;
            if (!SubDocked())
            {
                Reply(sender, Fail(TransactionStatus.Locked, "The sub is away."), SfxId.None);
                return;
            }

            TransactionResult result = economy.ScrubDive(seenDivesLeft);
            if (result.Success) Debug.Log($"[Quota] {result.Message} Cycle {state.cycle}: sold {state.soldThisCycle} of {state.quotaTarget}.");
            Complete(result, sender, SfxId.LeverClunk);
            if (result.Success && state.auditDay) AuditDueRpc(state.cycle, state.quotaTarget, state.soldThisCycle);
        }

        [Rpc(SendTo.Everyone)]
        private void AuditDueRpc(int cycle, int quota, int sold) => AuditDue?.Invoke(cycle, quota, sold);

        /// <summary>A new ledger's world, for firing and for the host's NEW EXPEDITION alike: what the divers carry is taken,
        /// loose scrap in the station goes, and the dock stash is put back (pass 1 C-3, pass 2).</summary>
        private void ServerClearCrewWorld()
        {
            foreach (DiverController diver in DiverController.All)
            {
                if (diver == null || diver.Inventory == null) continue;
                diver.Inventory.ServerTakeAll(carriedScratch);
            }

            carriedScratch.Clear();
            for (int i = 0; i < DiverFlares.All.Count; i++)
                if (DiverFlares.All[i] != null) DiverFlares.All[i].ServerEmpty();
            ServerResetScrap();
        }

        /// <summary>The hull gave way at sea: the hold floods and the hull is patched for the tow (the rule is
        /// <see cref="EconomyService.Breach"/>). Returns the pieces lost.</summary>
        public int ServerBreach()
        {
            if (!IsServer || state == null) return 0;
            int lost = economy.Breach();
            ServerCommit();
            return lost;
        }

        // ------------------------------------------------------------------ expedition flow (server)

        /// <summary>Emergency tow fee (<see cref="EconomyService.ChargeTow"/>: a share of the funds, at least the minimum,
        /// never more than the crew has).</summary>
        public int ServerChargeTow()
        {
            if (!IsServer || state == null) return 0;
            int fee = economy.ChargeTow();
            if (fee > 0) LastTowFee = fee;
            ServerCommit();
            return fee;
        }

        /// <summary>The last tow's fee this session (server): a crew that blacked out is told it when they wake (milestone 3).</summary>
        public int LastTowFee { get; private set; }

        /// <summary>The clamps let go: the dive is under way and the cycle's quota is fixed. (Audit day never gets here:
        /// <see cref="SubmarineVessel.CanUndock"/> refuses the launch; only a forced debug launch can.)</summary>
        public void ServerBeginExpedition()
        {
            if (!IsServer) return;
            LastTowFee = 0;
            TransactionResult dive = economy.BeginDive();
            if (!dive.Success) Debug.LogWarning("[Quota] forced launch not counted: " + dive.Message);
            ServerCommit();
            ServerRollRuin(SelectedMap);
            // The ruin's stone figures: a few made live for this dive (milestone 4).
            if (ChapelCongregation.Instance != null) ChapelCongregation.Instance.ServerRoll(SelectedMap, Random);
        }

        /// <summary>The cradle has taken her and its winch is drawing her in (milestone 3, pass 2, R2-1): written to the save
        /// at once, so a session that closes in the next few seconds resumes as home instead of sailing the trip again.</summary>
        public void ServerCradleHasHer()
        {
            if (!IsServer || economy == null) return;
            economy.CradleHasHer();
            Save();
        }

        /// <summary>Back in the cradle, docked or towed home: the dive is used (the last one makes it audit day). The
        /// difficulty stays set until the audit (Pass 1, C-2).</summary>
        public void ServerEndExpedition()
        {
            if (!IsServer) return;
            TransactionResult dive = economy.EndDive();
            if (dive.Success) Debug.Log($"[Quota] {dive.Message} Cycle {state.cycle}: sold {state.soldThisCycle} of {state.quotaTarget}.");
            ServerClearSea();
            if (ChapelCongregation.Instance != null) ChapelCongregation.Instance.ServerReset();
            ServerCommit();
            if (dive.Success && state.auditDay) AuditDueRpc(state.cycle, state.quotaTarget, state.soldThisCycle);
        }

        // ------------------------------------------------------------------ ISessionProbe

        public ExpeditionState SnapshotState() => state?.Clone();

        public TransactionResult DebugBuyFuel(float liters)
        {
            if (!IsServer) return Fail(TransactionStatus.Invalid, "Server only.");
            TransactionResult r = economy.BuyFuel(liters);
            if (r.Success) ServerCommit();
            return r;
        }

        public TransactionResult DebugBuyAir(float cubicMetres)
        {
            if (!IsServer) return Fail(TransactionStatus.Invalid, "Server only.");
            TransactionResult r = economy.BuyAir(cubicMetres);
            if (r.Success) ServerCommit();
            return r;
        }

        public TransactionResult DebugBuyUpgrade(string upgradeId)
        {
            if (!IsServer) return Fail(TransactionStatus.Invalid, "Server only.");
            TransactionResult r = economy.BuyUpgrade(config.FindUpgrade(upgradeId));
            if (r.Success) ServerCommit();
            return r;
        }

        public TransactionResult DebugSellScrap(int count, int valueEach)
        {
            if (!IsServer) return Fail(TransactionStatus.Invalid, "Server only.");
            scrapScratch.Clear();
            for (int i = 0; i < count; i++) scrapScratch.Add(new ScrapRecord("test_scrap", valueEach));
            TransactionResult r = economy.SellScrap(scrapScratch);
            if (r.Success) ServerCommit();
            return r;
        }
    }
}
