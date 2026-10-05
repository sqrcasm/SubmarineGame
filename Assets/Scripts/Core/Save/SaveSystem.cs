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
    }

    public sealed class MemorySaveStorage : ISaveStorage
    {
        private readonly Dictionary<string, string> data = new Dictionary<string, string>();
        public bool Exists(string slot) => data.ContainsKey(slot);
        public string Read(string slot) => data[slot];
        public void Write(string slot, string contents) => data[slot] = contents;
        public void Delete(string slot) => data.Remove(slot);
    }

    /// <summary>Serializes <see cref="ExpeditionState"/> and upgrades old versions when the format changes.</summary>
    public sealed class SaveSystem
    {
        public const string DefaultSlot = "expedition";
        private readonly ISaveStorage storage;

        public SaveSystem(ISaveStorage storage)
        {
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public bool HasSave(string slot = DefaultSlot) => storage.Exists(slot);

        public void Save(ExpeditionState state, string slot = DefaultSlot)
        {
            state.version = ExpeditionState.CurrentVersion;
            storage.Write(slot, JsonUtility.ToJson(state, true));
        }

        public bool TryLoad(out ExpeditionState state, string slot = DefaultSlot)
        {
            state = null;
            if (!storage.Exists(slot)) return false;
            try
            {
                state = JsonUtility.FromJson<ExpeditionState>(storage.Read(slot));
            }
            catch (ArgumentException)
            {
                return false; // corrupt file: caller starts a fresh expedition
            }

            if (state == null || state.version > ExpeditionState.CurrentVersion) return false;
            // Future migrations: if (state.version < 2) { ... }
            state.version = ExpeditionState.CurrentVersion;
            return true;
        }

        public void Delete(string slot = DefaultSlot) => storage.Delete(slot);
    }
}
