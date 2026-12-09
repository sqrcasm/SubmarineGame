using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;

namespace SubGame
{
    /// <summary>
    /// The in-game manual's art and type (Resources/ManualAssets, filled by ManualBuilder): the open book drawn from
    /// above by make_manual.py, the two clean leaves the turning page is made of, the dark surround, the ornamental rule,
    /// the sepia plates (build_manual_plates.py), EB Garamond, and the controls asset the book names keys from when no
    /// diver is spawned yet.
    /// </summary>
    public sealed class ManualAssets : ScriptableObject
    {
        public Texture2D book, leafLeft, leafRight, vignette, divider;
        public Texture2D[] plates;
        /// <summary>Size of the book texture in pixels; the page rectangles below are in its pixels, y down.</summary>
        public Vector2 canvas;
        public Rect pageLeft, pageRight;
        public FontAsset serif, serifBold;
        public InputActionAsset controls;

        private static ManualAssets instance;

        public static ManualAssets Get()
        {
            if (instance == null) instance = Resources.Load<ManualAssets>("ManualAssets");
            return instance;
        }

        /// <summary>The plate numbered <paramref name="number"/> ("03" finds T_Manual_Plate_03_*), or null.</summary>
        public Texture2D Plate(string number)
        {
            if (plates == null || string.IsNullOrEmpty(number)) return null;
            string prefix = "T_Manual_Plate_" + number + "_";
            foreach (Texture2D t in plates)
            {
                if (t != null && t.name.StartsWith(prefix, System.StringComparison.Ordinal)) return t;
            }

            return null;
        }
    }
}
