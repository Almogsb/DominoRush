namespace DominoRush.Core.Accessibility
{
    public static class AccessibilitySettings
    {
        public static bool ReducedMotion { get; set; }
        public static bool HighContrast { get; set; }
        public static bool HapticsEnabled { get; set; } = true;
        public static bool AudioEnabled { get; set; } = true;
        public static bool AutoFast { get; set; }
        public static bool AnalyticsConsent { get; set; }
        public static float MasterVolume { get; set; } = 1f;
        public static float MusicVolume { get; set; } = 1f;
        public static float SfxVolume { get; set; } = 1f;
        public static float UiVolume { get; set; } = 1f;
        public static int TextSizeStep { get; set; } = 1;
        public static int DailySpendCapGems { get; set; } = 500;

        public static void Reset()
        {
            ReducedMotion = false;
            HighContrast = false;
            HapticsEnabled = true;
            AudioEnabled = true;
            AutoFast = false;
            AnalyticsConsent = false;
            MasterVolume = 1f;
            MusicVolume = 1f;
            SfxVolume = 1f;
            UiVolume = 1f;
            TextSizeStep = 1;
            DailySpendCapGems = 500;
        }
    }
}
