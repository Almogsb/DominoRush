using TMPro;
using UnityEngine;

namespace DominoRush.Core.UI
{
    // A TextMeshPro label that keeps the two uGUI Text overflow properties this code base sets,
    // so the UI code reads the same while the text renders as crisp SDF at any size.
    public sealed class UiLabel : TextMeshProUGUI
    {
        public HorizontalWrapMode horizontalOverflow
        {
            get { return textWrappingMode == TextWrappingModes.NoWrap ? HorizontalWrapMode.Overflow : HorizontalWrapMode.Wrap; }
            set { textWrappingMode = value == HorizontalWrapMode.Wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap; }
        }

        public VerticalWrapMode verticalOverflow
        {
            get { return overflowMode == TextOverflowModes.Truncate ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow; }
            set { overflowMode = value == VerticalWrapMode.Truncate ? TextOverflowModes.Truncate : TextOverflowModes.Overflow; }
        }

        // Drop shadow (and ink outline on display type) live in the font material, not in mesh effects.
        public void SetShadow(bool shadow, bool outline)
        {
            fontSharedMaterial = UiFonts.LabelMaterial(font, shadow, outline);
        }
    }
}
