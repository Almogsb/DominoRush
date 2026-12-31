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

    }
}
