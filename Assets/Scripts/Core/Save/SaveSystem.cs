using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SubGame.Core
{
    public interface ISaveStorage
    {
        bool Exists(string slot);
        string Read(string slot);
        void Write(string slot, string contents);
        void Delete(string slot);
        /// <summary>Moves the slot's contents to a new slot name (keeps a save we can't read out of harm's way).</summary>
        void Rename(string slot, string newSlot);
    }

    /// <summary>JSON files under Application.persistentDataPath/saves. Writes go to a temp file first so a crash never leaves half a save.</summary>
    public sealed class FileSaveStorage : ISaveStorage
    {
        private readonly string directory;

        public FileSaveStorage(string directory = null)
        {
            this.directory = directory ?? Path.Combine(Application.persistentDataPath, "saves");
        }

        private string PathFor(string slot) => Path.Combine(directory, slot + ".json");

        public bool Exists(string slot) => File.Exists(PathFor(slot));
        public string Read(string slot) => File.ReadAllText(PathFor(slot));

        public void Write(string slot, string contents)
        {
            Directory.CreateDirectory(directory);
            string target = PathFor(slot);
            string tmp = target + ".tmp";
            File.WriteAllText(tmp, contents);
            // Replace is atomic on NTFS. Deleting and then moving left a moment with no save on disk, so a crash
            // there lost the game.
            if (File.Exists(target)) File.Replace(tmp, target, null);
            else File.Move(tmp, target);
        }

        public void Delete(string slot)
        {
            if (File.Exists(PathFor(slot))) File.Delete(PathFor(slot));
        }

        public void Rename(string slot, string newSlot)
        {
            if (File.Exists(PathFor(slot))) File.Move(PathFor(slot), PathFor(newSlot));
        }
    }

    public sealed class MemorySaveStorage : ISaveStorage
    {
        private readonly Dictionary<string, string> data = new Dictionary<string, string>();
        public bool Exists(string slot) => data.ContainsKey(slot);
        public string Read(string slot) => data[slot];
        public void Write(string slot, string contents) => data[slot] = contents;
        public void Delete(string slot) => data.Remove(slot);

        public void Rename(string slot, string newSlot)
        {
            if (!data.TryGetValue(slot, out string contents)) return;
            data.Remove(slot);
            data[newSlot] = contents;
        }
    }

    public enum LoadResult
    {
        Loaded,
        NoSave,
        Corrupt,
        NewerVersion,
    }

    /// <summary>Serializes <see cref="ExpeditionState"/> and upgrades old versions when the format changes. A save this
    /// build can't read (corrupt, or written by a newer version) is never overwritten: <see cref="SetAside"/> moves it to
    /// a dated backup slot before a fresh expedition is saved over the default one (playtest CR-16).</summary>
    public sealed class SaveSystem
    {
        public const string DefaultSlot = "expedition";
        private readonly ISaveStorage storage;

        public SaveSystem(ISaveStorage storage)
        {
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public bool HasSave(string slot = DefaultSlot) => storage.Exists(slot);

        public void Save(ExpeditionState state, string slot = DefaultSlot) => Write(Serialize(state), slot);

        /// <summary>The state as the save file holds it, stamped with the current version (main thread: the state is the
        /// game's).</summary>
        public string Serialize(ExpeditionState state)
        {
            state.version = ExpeditionState.CurrentVersion;
            return JsonUtility.ToJson(state, true);
        }

        /// <summary>Writes a serialized save. Safe on a worker thread: it touches only the storage, whose file write is
        /// atomic.</summary>
        public void Write(string json, string slot = DefaultSlot) => storage.Write(slot, json);

        public bool TryLoad(out ExpeditionState state, string slot = DefaultSlot) => Load(out state, slot) == LoadResult.Loaded;

        public LoadResult Load(out ExpeditionState state, string slot = DefaultSlot)
        {
            state = null;
            if (!storage.Exists(slot)) return LoadResult.NoSave;
            try
            {
                state = JsonUtility.FromJson<ExpeditionState>(storage.Read(slot));
            }
            catch (ArgumentException)
            {
                state = null;
                return LoadResult.Corrupt;
            }

            if (state == null) return LoadResult.Corrupt;
            if (state.version > ExpeditionState.CurrentVersion)
            {
                state = null;
                return LoadResult.NewerVersion;
            }

            if (state.version < 2) MigrateToContract(state);
            if (state.version < 3) MigrateToAir(state);
            state.version = ExpeditionState.CurrentVersion;
            return LoadResult.Loaded;
        }

        /// <summary>Version 3 added the air banks (milestone 3). A save from before them has no charge recorded, so it is
        /// marked unknown and <see cref="EconomyService.Resume"/> charges the banks full once the session knows their
        /// capacity: the Company sent the boat out with charged banks before there were any to buy.</summary>
        private static void MigrateToAir(ExpeditionState state)
        {
            state.subAir = ExpeditionState.AirUnknown;
            state.airCostCarry = 0f;
        }

        /// <summary>
        /// Version 2 added the contract (the quota cycle). A save from before it starts at cycle 1 with a fresh quota:
        /// the contract fields are cleared to "no contract yet" and <see cref="EconomyService.OpenContract"/> opens cycle
        /// 1 once the session knows the data and the crew. A dive that was under way when it was saved predates the
        /// contract, so it doesn't count against the first cycle (the sub is back in the cradle on load either way).
        /// Money, fuel, hull, upgrades, stores and hold carry over.
        /// </summary>
        private static void MigrateToContract(ExpeditionState state)
        {
            state.cycle = 0;
            state.quotaTarget = 0;
            state.quotaCrew = 0;
            state.quotaFixed = false;
            state.difficultyFixed = false;
            state.soldThisCycle = 0;
            state.divesLeft = 0;
            state.auditDay = false;
            state.expeditionStarted = false;
        }

        /// <summary>Moves an unreadable save to "slot.unreadable-yyyyMMdd-HHmmss" and returns that slot name.</summary>
        public string SetAside(string slot = DefaultSlot)
        {
            string backup = slot + ".unreadable-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            storage.Rename(slot, backup);
            return backup;
        }

        public void Delete(string slot = DefaultSlot) => storage.Delete(slot);
    }
}
