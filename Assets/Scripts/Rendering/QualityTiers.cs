using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Graphics tier selection (Quality levels wired to the URP Low/Medium/High pipeline assets). Remembers the player's
    /// choice; first launch picks a tier from the GPU (integrated graphics start on Low).
    /// </summary>
    public static class QualityTiers
    {
        private const string PrefKey = "subgame.quality";

        public static void Apply(int level)
        {
            level = Mathf.Clamp(level, 0, QualitySettings.names.Length - 1);
            QualitySettings.SetQualityLevel(level, true);
            PlayerPrefs.SetInt(PrefKey, level);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Restore()
        {
            if (Application.isEditor && !PlayerPrefs.HasKey(PrefKey)) return;   // keep the editor's choice until set in-game
            int level = PlayerPrefs.HasKey(PrefKey) ? PlayerPrefs.GetInt(PrefKey) : Recommend();
            level = Mathf.Clamp(level, 0, QualitySettings.names.Length - 1);
            if (level != QualitySettings.GetQualityLevel()) QualitySettings.SetQualityLevel(level, true);
        }

        /// <summary>0 = Low for integrated GPUs or little VRAM, 1 = Medium for entry discrete cards, 2 = High otherwise.</summary>
        public static int Recommend()
        {
            int vram = SystemInfo.graphicsMemorySize;
            string name = SystemInfo.graphicsDeviceName ?? string.Empty;
            // Intel Arc is discrete (8-16 GB), not integrated (CR-33).
            bool arc = name.Contains("Arc");
            bool integrated = (!arc && (name.Contains("Intel") || name.Contains("UHD") || name.Contains("Iris"))) || name.Contains("Radeon(TM) Graphics") || vram < 2500;
            if (integrated) return 0;
            return vram < 6000 ? 1 : 2;
        }
    }
}
