using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// The two type families (playtest pass C): Barlow Condensed for what people made (tags, plates, placards) and VT323
    /// for what Company machines display or print (CRTs, receipts). SDF font assets live in Resources/Fonts (built by
    /// FontBuilder from the OFL files in Assets/UI/Fonts).
    /// </summary>
    public static class UiFonts
    {
        private static FontAsset medium, semiBold, bold, terminal;

        public static FontAsset Medium => medium != null ? medium : medium = Resources.Load<FontAsset>("Fonts/BarlowCondensed-Medium SDF");
        public static FontAsset SemiBold => semiBold != null ? semiBold : semiBold = Resources.Load<FontAsset>("Fonts/BarlowCondensed-SemiBold SDF");
        public static FontAsset Bold => bold != null ? bold : bold = Resources.Load<FontAsset>("Fonts/BarlowCondensed-Bold SDF");
        public static FontAsset Terminal => terminal != null ? terminal : terminal = Resources.Load<FontAsset>("Fonts/VT323 SDF");

        public static void Use(VisualElement e, FontAsset font)
        {
            if (font != null) e.style.unityFontDefinition = new StyleFontDefinition(font);
        }
    }
}
