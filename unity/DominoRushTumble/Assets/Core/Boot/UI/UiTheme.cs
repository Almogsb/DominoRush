using DominoRush.Core.Accessibility;
using UnityEngine;

namespace DominoRush.Core.UI
{
    public struct UiRamp
    {
        public Color Hi;
        public Color Base;
        public Color Lo;
        public Color Edge;

        public UiRamp(Color hi, Color baseColor, Color lo, Color edge)
        {
            Hi = hi;
            Base = baseColor;
            Lo = lo;
            Edge = edge;
        }

        public Color Tinted(float alpha)
        {
            var c = Base;
            c.a = alpha;
            return c;
        }
    }

    // "Royal Blue" design tokens: the interface is a set of blue dominoes. Deep blue tiles with a fine lit rim, white
    // text and pips, white for the selected tile, one sunny domino that starts the topple, green for other actions.
    // Rules and usage: docs/g0/ui-ux-design-system.md
    public static class UiTheme
    {
        private static Color Hex(int rgb, float alpha = 1f)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
        }

        // ---- Surfaces and text ----
        public static readonly Color Navy = Hex(0x111D5E);
        public static readonly Color Tile = Hex(0x1B2C80);
        public static readonly Color Inset = Hex(0x263A9A);     // small tiles that sit on a card
        public static readonly Color Rim = Hex(0x3248B0);       // hairline that keeps blue on blue readable
        public static readonly Color Cobalt = Hex(0x344EBB);
        public static readonly Color Fog = Hex(0xB9C6FF);
        public static readonly Color White = Hex(0xFFFFFF);
        public static readonly Color Ink = Hex(0x101A4A);
        public static readonly Color InkMuted = Hex(0x4A5583);
        public static readonly Color Well = Hex(0x2F46AE);      // tracks, quiet buttons, empty slots
        public static readonly Color WellLip = Hex(0x4C69DE);
        private static readonly Color WhiteLip = Hex(0xB3C0F2);
        public static readonly Color OnInkMuted = Hex(0xCBD5FF);

        // ---- Accents. Sun is only PUSH and TOPPLE, Leaf every other call to action; the others only name a system. ----
        public static readonly Color Sun = Hex(0xFFC21F);
        public static readonly Color Leaf = Hex(0x18A349);
        public static readonly Color Coral = Hex(0xF5421F);     // counts and raids, never a button
        public static readonly Color Gold = Hex(0xFFB81F);
        public static readonly Color Violet = Hex(0x6A3DF0);
        public static readonly Color Mint = Hex(0x0A8F66);
        public static readonly Color Blue = Hex(0x2468F2);
        public static readonly Color Pink = Hex(0xDB2A7A);

        private static bool HighContrast => AccessibilitySettings.HighContrast;
        private static readonly Color HcYellow = new Color(1f, 0.95f, 0.2f, 1f);
        private static Color Grey(float v) { return new Color(v, v, v, 1f); }

        public static Color Panel => HighContrast ? Color.black : Navy;
        public static Color Card => HighContrast ? Grey(0.06f) : Tile;
        public static Color CardBorder => HighContrast ? Grey(0.42f) : Rim;
        public static Color InfoFill => HighContrast ? Grey(0.09f) : Inset;
        public static Color Text => HighContrast ? Color.white : White;
        public static Color Muted => HighContrast ? Grey(0.85f) : Fog;
        public static Color TextOnDark => Color.white;
        public static Color MutedOnDark => HighContrast ? Grey(0.85f) : OnInkMuted;
        public static Color Accent => HighContrast ? HcYellow : GoldV3;
        public static Color AccentText => HighContrast ? Color.black : Ink;
        public static Color ButtonPrimary => HighContrast ? HcYellow : Leaf;
        public static Color Alert => HighContrast ? HcYellow : Coral;
        public static Color ButtonGo => HighContrast ? HcYellow : Sun;
        public static Color PrimaryText => HighContrast ? Color.black : Color.white;
        // The one item that is "current" in a set: today's streak day, your league row, a reached tier.
        public static Color Selected => HighContrast ? Accent : White;
        public static Color SelectedText => HighContrast ? AccentText : Ink;
        public static Color SelectedMuted => HighContrast ? AccentText : InkMuted;
        public static Color ButtonDark => HighContrast ? Grey(0.14f) : Cobalt;
        public static Color ButtonQuiet => HighContrast ? Grey(0.14f) : Well;
        public static Color QuietText => Color.white;
        public static Color Disabled => HighContrast ? Grey(0.2f) : Hex(0x233591);
        public static Color DisabledText => HighContrast ? Grey(0.8f) : Hex(0xA3B1EE);
        public static Color Track => HighContrast ? Grey(0.28f) : Navy; // on a card
        public static Color Backdrop => HighContrast ? new Color(0f, 0f, 0f, 0.92f) : new Color(0.02f, 0.04f, 0.17f, 0.68f);
        public static Color Frame => HcYellow; // high contrast outline

        // The edge under a tile: what makes buttons read as something to press. Blue tiles get a lighter, lit edge.
        public static Color Lip(Color c)
        {
            if (c == Sun) return Hex(0xE07B00);
            if (c == Well) return WellLip;
            if (c == Tile) return Cobalt;
            if (c == Cobalt) return Hex(0x6A86F2);
            if (c.r > 0.93f && c.g > 0.93f) return WhiteLip;
            return new Color(c.r * 0.66f, c.g * 0.66f, c.b * 0.66f, 1f);
        }

        // A deep tint of an accent, for the plate behind an icon.
        public static Color Tint(Color c)
        {
            return HighContrast ? Grey(0.16f) : Color.Lerp(c, Tile, 0.72f);
        }

        // Text in the same accent, bright enough to read on its tint.
        public static Color OnTint(Color c)
        {
            return HighContrast ? Text : Color.Lerp(c, White, 0.55f);
        }

        // ---- Typography scale (ref px @1080x1920) ----
        // Nothing on a phone goes below Tiny (26 ref px is about 9 dp at the smallest supported width).
        public const int Display = 56;
        public const int Title = 42;
        public const int Heading = 34;
        public const int Body = 30;
        public const int Caption = 27;
        public const int Tiny = 25;

        public static int Font(int baseSize)
        {
            var step = Mathf.Clamp(AccessibilitySettings.TextSizeStep, 0, 2);
            return Mathf.RoundToInt(baseSize * (step == 0 ? 0.88f : step == 2 ? 1.18f : 1f));
        }

        public static readonly Vector2 RefResolution = new Vector2(1080f, 1920f);

        // ---- Previous "Royal Storybook" palette: compiled only by Assets/Editor/UiSkinBaker. Do not use in new UI. ----
        public static readonly Color InkV3 = Hex(0x2A1430);
        public static readonly Color CreamHi = Hex(0xFFFDF6);
        public static readonly Color CreamV3 = Hex(0xFFF6E5);
        public static readonly Color CreamLo = Hex(0xF3DFBD);
        public static readonly Color PaperLine = Hex(0xD9BC8C);
        public static readonly Color VelvetHi = Hex(0x3F2480);
        public static readonly Color VelvetV3 = Hex(0x2A1554);
        public static readonly Color VelvetLo = Hex(0x190B36);

        // ---- Gold metal ramp ----
        public static readonly Color GoldHiV3 = Hex(0xFFEDB0);
        public static readonly Color GoldV3 = Hex(0xFFC53D);
        public static readonly Color GoldLoV3 = Hex(0xE08F12);
        public static readonly Color GoldEdge = Hex(0x5C3206);
        public static readonly UiRamp GoldRamp = new UiRamp(GoldHiV3, GoldV3, GoldLoV3, GoldEdge);

        // ---- Primary action (PUSH) ----
        public static readonly Color GreenHiV3 = Hex(0x86F2A6);
        public static readonly Color GreenV3 = Hex(0x29C666);
        public static readonly Color GreenLoV3 = Hex(0x169A4A);
        public static readonly Color GreenEdge = Hex(0x0B5B2B);

        // ---- Secondary actions ----
        public static readonly Color BlueHiV3 = Hex(0x8FB4FF);
        public static readonly Color BlueV3 = Hex(0x3B7BFF);
        public static readonly Color BlueLoV3 = Hex(0x2449B8);
        public static readonly Color BlueEdge = Hex(0x162B70);

        public static readonly Color RoseHi = Hex(0xFF9CC8);
        public static readonly Color RoseV3 = Hex(0xF0509E);
        public static readonly Color RoseLo = Hex(0xB3286B);

        public static readonly Color RedHi = Hex(0xFF8F8F);
        public static readonly Color RedV3 = Hex(0xE5484D);
        public static readonly Color RedLo = Hex(0xA32630);
        public static readonly UiRamp RedRamp = new UiRamp(RedHi, RedV3, RedLo, Hex(0x62131A));

        public static readonly Color GemHi = Hex(0xFFB3D9);
        public static readonly Color GemV3 = Hex(0xF0509E);
        public static readonly Color GemLo = Hex(0xA8286C);
        public static readonly UiRamp GemRamp = new UiRamp(GemHi, GemV3, GemLo, Hex(0x63163F));

        public static readonly Color OrangeHi = Hex(0xFFB36B);
        public static readonly Color OrangeV3 = Hex(0xFF8A2B);
        public static readonly Color OrangeLo = Hex(0xC65A12);
        public static readonly UiRamp OrangeRamp = new UiRamp(OrangeHi, OrangeV3, OrangeLo, Hex(0x773308));

        public static readonly Color AzureHi = Hex(0x9AD0FF);
        public static readonly Color Azure = Hex(0x2E9BF0);
        public static readonly Color AzureLo = Hex(0x1B5FB0);
        public static readonly UiRamp AzureRamp = new UiRamp(AzureHi, Azure, AzureLo, Hex(0x0F376B));

        public static readonly Color AmethystHi = Hex(0xC7A9FF);
        public static readonly Color Amethyst = Hex(0x8A5CF6);
        public static readonly Color AmethystLo = Hex(0x5A34B8);
        public static readonly UiRamp AmethystRamp = new UiRamp(AmethystHi, Amethyst, AmethystLo, Hex(0x351B72));

        public static readonly Color JadeHi = Hex(0x74EBD2);
        public static readonly Color Jade = Hex(0x19B994);
        public static readonly Color JadeLo = Hex(0x0E7A62);
        public static readonly UiRamp JadeRamp = new UiRamp(JadeHi, Jade, JadeLo, Hex(0x084A3C));

        public static readonly Color AmberHi = Hex(0xFFD98A);
        public static readonly Color Amber = Hex(0xFFA928);
        public static readonly Color AmberLo = Hex(0xBF6F12);
        public static readonly UiRamp AmberRamp = new UiRamp(AmberHi, Amber, AmberLo, Hex(0x733F06));

        public static readonly Color RoyalHi = Hex(0x8F9CFF);
        public static readonly Color Royal = Hex(0x4C63F0);
        public static readonly Color RoyalLo = Hex(0x2A3BB0);
        public static readonly UiRamp RoyalRamp = new UiRamp(RoyalHi, Royal, RoyalLo, Hex(0x19216B));

        public static readonly Color SlateHi = Hex(0xA9AFD8);
        public static readonly Color Slate = Hex(0x7C82B8);
        public static readonly Color SlateLo = Hex(0x4A507E);
        public static readonly UiRamp SlateRamp = new UiRamp(SlateHi, Slate, SlateLo, Hex(0x2B2F4F));
    }
}
