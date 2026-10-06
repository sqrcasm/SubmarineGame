using UnityEngine;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>Assets the runtime UI needs outside the main UIDocument (playtest pass C): the UI theme for the CRT and
    /// receipt panels, and the material templates. Lives in Resources so builds keep the CRT shader.</summary>
    public sealed class UiRuntimeAssets : ScriptableObject
    {
        public ThemeStyleSheet theme;
        public Material crtMaterial;
        public Material receiptMaterial;

        private static UiRuntimeAssets instance;

        public static UiRuntimeAssets Get()
        {
            if (instance == null) instance = Resources.Load<UiRuntimeAssets>("UiRuntimeAssets");
            return instance;
        }
    }
}
