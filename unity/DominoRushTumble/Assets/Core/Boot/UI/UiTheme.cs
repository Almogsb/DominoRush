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

    // "Royal Storybook" design tokens (v3). Old colour names stay as aliases for existing call sites.
    public static class UiTheme
    {
        private static Color Hex(int rgb, float alpha = 1f)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
        }

        // ---- Ink / neutrals ----
        public static readonly Color InkV3 = Hex(0x2A1430);
        public static readonly Color InkSoft = Hex(0x4B2B55);
        public static readonly Color CreamHi = Hex(0xFFFDF6);
        public static readonly Color CreamV3 = Hex(0xFFF6E5);
        public static readonly Color CreamLo = Hex(0xF3DFBD);
        public static readonly Color PaperLine = Hex(0xD9BC8C);
        public static readonly Color VelvetHi = Hex(0x3F2480);
        public static readonly Color VelvetV3 = Hex(0x2A1554);
        public static readonly Color VelvetLo = Hex(0x190B36);
        public static readonly Color Scrim = new Color(0x14 / 255f, 0x0A / 255f, 0x2A / 255f, 0.70f);

        // ---- Gold metal ramp ----
        public static readonly Color GoldHiV3 = Hex(0xFFEDB0);
        public static readonly Color GoldV3 = Hex(0xFFC53D);
        public static readonly Color GoldLoV3 = Hex(0xE08F12);
        public static readonly Color GoldDeepV3 = Hex(0x9C5A0A);
        public static readonly Color GoldEdge = Hex(0x5C3206);
        public static readonly UiRamp GoldRamp = new UiRamp(GoldHiV3, GoldV3, GoldLoV3, GoldEdge);

        // ---- Primary action (PUSH) ----
        public static readonly Color GreenHiV3 = Hex(0x86F2A6);
        public static readonly Color GreenV3 = Hex(0x29C666);
        public static readonly Color GreenLoV3 = Hex(0x169A4A);
        public static readonly Color GreenEdge = Hex(0x0B5B2B);
        public static readonly UiRamp GreenRamp = new UiRamp(GreenHiV3, GreenV3, GreenLoV3, GreenEdge);

        // ---- Secondary actions ----
        public static readonly Color BlueHiV3 = Hex(0x8FB4FF);
        public static readonly Color BlueV3 = Hex(0x3B7BFF);
        public static readonly Color BlueLoV3 = Hex(0x2449B8);
        public static readonly Color BlueEdge = Hex(0x162B70);
        public static readonly UiRamp BlueRamp = new UiRamp(BlueHiV3, BlueV3, BlueLoV3, BlueEdge);

        public static readonly Color RoseHi = Hex(0xFF9CC8);
        public static readonly Color RoseV3 = Hex(0xF0509E);
        public static readonly Color RoseLo = Hex(0xB3286B);
        public static readonly UiRamp RoseRamp = new UiRamp(RoseHi, RoseV3, RoseLo, Hex(0x6E1440));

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

        public static readonly Color CoralHi = Hex(0xFFB59B);
        public static readonly Color CoralV3 = Hex(0xFF6D4A);
        public static readonly Color CoralLo = Hex(0xC43E22);
        public static readonly UiRamp CoralRamp = new UiRamp(CoralHi, CoralV3, CoralLo, Hex(0x762313));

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

        public static readonly Color PlumHi = Hex(0xD3A6FF);
        public static readonly Color PlumV3 = Hex(0xA35BE8);
        public static readonly Color PlumLo = Hex(0x6A34A8);
        public static readonly UiRamp PlumRamp = new UiRamp(PlumHi, PlumV3, PlumLo, Hex(0x3E1E66));

        public static readonly UiRamp ParchmentRamp = new UiRamp(CreamHi, CreamV3, CreamLo, PaperLine);
        public static readonly UiRamp VelvetRamp = new UiRamp(VelvetHi, VelvetV3, VelvetLo, Hex(0x0D0520));
        public static readonly UiRamp InkRamp = new UiRamp(InkSoft, InkV3, Hex(0x170A1B), Hex(0x0E0612));

        // ---- Legacy colour aliases (kept during migration) ----
        public static readonly Color Ink = InkV3;
        public static readonly Color Brown = Hex(0x5A3418);
        public static readonly Color Plum = Hex(0x5A2C8C);
        public static readonly Color Indigo = VelvetV3;
        public static readonly Color InkDeep = Hex(0x1A1233);
        public static readonly Color RoyalBlue = BlueV3;
        public static readonly Color Sky = Hex(0x4FC3F7);
        public static readonly Color Teal = Jade;
        public static readonly Color Green = GreenV3;
        public static readonly Color GreenDark = GreenLoV3;
        public static readonly Color Lime = Hex(0xA8E63B);
        public static readonly Color Gold = GoldV3;
        public static readonly Color GoldLight = GoldHiV3;
        public static readonly Color GoldDeep = Hex(0xD99022);
        public static readonly Color Orange = OrangeV3;
        public static readonly Color Coral = CoralV3;
        public static readonly Color Pink = RoseV3;
        public static readonly Color Rose = RoseV3;
        public static readonly Color Purple = Amethyst;
        public static readonly Color Cream = CreamV3;
        public static readonly Color CreamWarm = CreamLo;
        public static readonly Color Red = RedV3;
        public static readonly Color Magenta = GemLo;

        public static readonly Color CtaTop = Hex(0x4BD27E);
        public static readonly Color CtaBottom = Hex(0x22C15C);
        public static readonly Color CtaEdge = GreenEdge;
        public static readonly Color BlueDeep = BlueLoV3;

        public static readonly Color Glass = new Color(0x2A / 255f, 0x15 / 255f, 0x54 / 255f, 0.92f);
        public static readonly Color GlassSoft = new Color(0x2A / 255f, 0x15 / 255f, 0x54 / 255f, 0.88f);
        public static readonly Color GlassStroke = new Color(1f, 0.84f, 0.47f, 0.55f);
        public static readonly Color GlassStrokeSoft = new Color(1f, 1f, 1f, 0.22f);
        public static readonly Color Ember = Hex(0xE2591E);
        public static readonly Color TextOnDark = Hex(0xFFF5E1);
        public static readonly Color MutedOnDark = new Color(1f, 0.94f, 0.84f, 0.78f);

        public static readonly Color Paper = CreamV3;
        public static readonly Color Success = GreenV3;
        public static readonly Color Danger = RedV3;
        public static readonly Color Blue = BlueV3;
        public static readonly Color Chip = Hex(0xFFFDF7);
        public static readonly Color Dim = new Color(0x14 / 255f, 0x0A / 255f, 0x2A / 255f, 0.62f);
        public static readonly Color CardWhite = Hex(0xFFFDF6);

        private static bool HighContrast => AccessibilitySettings.HighContrast;

        public static Color Panel => HighContrast ? new Color(0f, 0f, 0f, 0.98f) : new Color(1f, 0.988f, 0.949f, 0.99f);
        public static Color PanelAlt => HighContrast ? new Color(0.06f, 0.06f, 0.06f, 0.98f) : new Color(0.953f, 0.875f, 0.741f, 0.99f);
        public static Color PanelFrame => HighContrast ? new Color(1f, 0.95f, 0.2f, 1f) : GoldV3;
        public static Color PanelFrameSoft => HighContrast ? new Color(0.55f, 0.55f, 0.55f, 1f) : PaperLine;
        public static Color TopBarFill => HighContrast ? new Color(0.05f, 0.05f, 0.05f, 0.97f) : VelvetV3;
        // Set while a menu sheet body is being built: rows become royal-blue cards with gold rims and white text
        // (the arcade-menu convention) instead of cream paper. High contrast ignores it.
        public static bool OnDark;
        private static bool Dark => OnDark && !HighContrast;
        public static Color Card => HighContrast ? new Color(0.06f, 0.06f, 0.06f, 0.98f) : (Dark ? new Color(0.16f, 0.33f, 0.80f, 1f) : new Color(1f, 0.988f, 0.957f, 0.99f));
        public static Color CardBorder => HighContrast ? new Color(0.32f, 0.32f, 0.32f, 1f) : (Dark ? GoldV3 : PaperLine);
        public static Color InfoFill => HighContrast ? new Color(0.09f, 0.09f, 0.09f, 0.98f) : new Color(0.996f, 0.965f, 0.898f, 0.99f);
        public static Color InfoBorder => HighContrast ? new Color(0.34f, 0.34f, 0.34f, 1f) : PaperLine;
        public static Color Text => HighContrast || Dark ? Color.white : InkV3;
        public static Color Muted => HighContrast ? new Color(0.85f, 0.85f, 0.85f) : (Dark ? new Color(1f, 1f, 1f, 0.90f) : Hex(0x6B4F5C));
        public static Color Accent => HighContrast ? new Color(1f, 0.95f, 0.2f) : GoldV3;
        public static Color AccentText => HighContrast ? Color.black : InkV3;
        public static Color Button => HighContrast ? new Color(0.12f, 0.12f, 0.12f) : BlueV3;
        public static Color ButtonPrimary => HighContrast ? new Color(1f, 0.95f, 0.2f) : GreenV3;
        public static Color ButtonText => Color.white;
        public static Color PrimaryText => HighContrast ? Color.black : Hex(0xFFFFFF);
        public static Color Disabled => HighContrast ? new Color(0.2f, 0.2f, 0.2f, 1f) : new Color(0.804f, 0.749f, 0.667f, 1f);
        public static Color DisabledText => HighContrast ? new Color(0.8f, 0.8f, 0.8f, 1f) : Hex(0x5E4C57);
        public static Color Backdrop => new Color(0x14 / 255f, 0x0A / 255f, 0x2A / 255f, HighContrast ? 0.90f : 0.70f);
        public static Color Hairline => new Color(0x4B / 255f, 0x2B / 255f, 0x3A / 255f, 0.18f);
        public static Color Gloss => HighContrast ? new Color(1f, 1f, 1f, 0f) : new Color(1f, 1f, 1f, 0.34f);
        public static Color Outline => HighContrast ? new Color(1f, 0.95f, 0.2f, 1f) : Hex(0x2A1430);
        public static Color Shadow => new Color(0x14 / 255f, 0x0A / 255f, 0x2A / 255f, 0.45f);

        // ---- Typography scale (ref px @1080x1920) ----
        public const int Display1 = 60;
        public const int Display2 = 44;
        public const int Display3 = 34;
        public const int Display4 = 28;
        public const int Display5 = 22;
        public const int Body1 = 28;
        public const int Body2 = 24;
        public const int Body3 = 20;
        public const int Body4 = 17;

        public static int Font(int baseSize)
        {
            var step = Mathf.Clamp(AccessibilitySettings.TextSizeStep, 0, 2);
            return Mathf.RoundToInt(baseSize * (step == 0 ? 0.88f : step == 2 ? 1.18f : 1f));
        }

        public static readonly Vector2 RefResolution = new Vector2(1080f, 1920f);
    }
}
