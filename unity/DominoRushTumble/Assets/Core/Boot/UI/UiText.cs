using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using Text = DominoRush.Core.UI.UiLabel;

namespace DominoRush.Core.UI
{
    public static class UiText
    {
        public static string FormatNumber(int value)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        public static string FormatCompact(int value)
        {
            if (value >= 1000000) return (value / 1000000f).ToString("0.#", CultureInfo.InvariantCulture) + "M";
            if (value >= 10000) return (value / 1000f).ToString("0.#", CultureInfo.InvariantCulture) + "K";
            return FormatNumber(value);
        }

        // Shrinks a label's font size until the text fits its rect width. Restores the base size when it fits.
        public static void AutoFit(Text label, int baseSize = -1, float minSize = 12f)
        {
            if (label == null) return;
            if (baseSize < 0) baseSize = (int)label.fontSize;
            var limit = Mathf.Max(minSize, label.rectTransform.rect.width - 4f);
            if (limit <= 1f)
            {
                label.fontSize = UiTheme.Font(baseSize);
                return;
            }

            var text = label.text ?? string.Empty;
            var size = baseSize;
            while (size > minSize)
            {
                var px = UiTheme.Font(size);
                var width = EstimateWidth(text, px, true);
                if (width <= limit) break;
                size -= 1;
            }

            label.fontSize = UiTheme.Font((int)Mathf.Max(minSize, size));
        }

        public static float EstimateWidth(string text, int fontSize, bool bold)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            var factor = bold ? 0.60f : 0.55f;
            var total = 0f;
            for (var i = 0; i < text.Length; i++)
            {
                var ch = text[i];
                if (ch == ' ' || ch == '.' || ch == ',' || ch == ':' || ch == '!') total += 0.30f * fontSize;
                else if (ch == 'i' || ch == 'l' || ch == 'I' || ch == '\'') total += 0.28f * fontSize;
                else if (char.IsUpper(ch) || ch == 'W' || ch == 'M' || ch == 'm') total += 0.68f * fontSize;
                else total += factor * fontSize;
            }

            return total;
        }

        public static string Signed(int value)
        {
            return value >= 0 ? "+" + FormatNumber(value) : "-" + FormatNumber(-value);
        }
    }
}
