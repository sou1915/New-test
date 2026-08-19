using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// The visual language: black, charcoal, white, gold.
    ///
    /// Sizes are expressed in density-independent points and scaled once at startup from the
    /// device's DPI, so a control that is comfortable on a 6" phone stays comfortable on a tablet.
    /// Everything touchable is at least <see cref="MinTouchTarget"/> tall — the single most
    /// important rule for a dense management interface on a phone.
    /// </summary>
    public static class Theme
    {
        // ---- palette
        public static readonly Color Black = new Color(0.043f, 0.047f, 0.055f);
        public static readonly Color Charcoal = new Color(0.086f, 0.094f, 0.110f);
        public static readonly Color CharcoalLight = new Color(0.129f, 0.141f, 0.165f);
        public static readonly Color CharcoalLighter = new Color(0.180f, 0.196f, 0.227f);
        public static readonly Color Line = new Color(0.243f, 0.263f, 0.298f);

        public static readonly Color White = new Color(0.949f, 0.957f, 0.969f);
        public static readonly Color Muted = new Color(0.612f, 0.639f, 0.686f);
        public static readonly Color Dim = new Color(0.416f, 0.439f, 0.478f);

        public static readonly Color Gold = new Color(0.831f, 0.686f, 0.322f);
        public static readonly Color GoldBright = new Color(0.929f, 0.796f, 0.435f);
        public static readonly Color GoldDim = new Color(0.443f, 0.361f, 0.157f);

        public static readonly Color Positive = new Color(0.353f, 0.729f, 0.451f);
        public static readonly Color Negative = new Color(0.812f, 0.353f, 0.353f);
        public static readonly Color Warning = new Color(0.878f, 0.639f, 0.290f);
        public static readonly Color Neutral = new Color(0.478f, 0.529f, 0.612f);

        // ---- metrics, in points before DPI scaling
        public const float MinTouchTarget = 44f;
        public const float RowHeight = 46f;
        public const float HeaderHeight = 52f;
        public const float NavWidth = 84f;
        public const float CardRadius = 6f;
        public const float Gutter = 10f;

        public const int FontTiny = 10;
        public const int FontSmall = 12;
        public const int FontBody = 14;
        public const int FontLarge = 18;
        public const int FontTitle = 22;
        public const int FontDisplay = 32;

        /// <summary>Scale applied to every size, derived from screen density at startup.</summary>
        public static float Scale = 1f;

        /// <summary>Insets for notches and rounded corners, in scaled points.</summary>
        public static float SafeLeft;
        public static float SafeRight;
        public static float SafeTop;
        public static float SafeBottom;

        public static float S(float points)
        {
            return points * Scale;
        }

        public static int F(int points)
        {
            return Mathf.RoundToInt(points * Scale);
        }

        /// <summary>
        /// Works out the UI scale and the safe area.
        ///
        /// Landscape phones put the notch on one of the short edges and the gesture bar on the
        /// bottom, so both need respecting or content ends up underneath the system UI. Unity's
        /// Screen.safeArea is in pixels with the origin bottom-left.
        /// </summary>
        public static void Configure()
        {
            float dpi = Screen.dpi > 1f ? Screen.dpi : 160f;
            float density = dpi / 160f;

            // Clamp: very high-DPI phones would otherwise produce enormous controls, and very low
            // ones unreadably small text.
            Scale = Mathf.Clamp(density * 0.62f, 0.85f, 2.2f);

            Rect safe = Screen.safeArea;
            SafeLeft = safe.xMin;
            SafeRight = Screen.width - safe.xMax;
            SafeBottom = safe.yMin;
            SafeTop = Screen.height - safe.yMax;
        }

        /// <summary>Applies the safe-area insets to the outermost container.</summary>
        public static void ApplySafeArea(VisualElement root)
        {
            root.style.paddingLeft = SafeLeft;
            root.style.paddingRight = SafeRight;
            root.style.paddingTop = SafeTop;
            root.style.paddingBottom = SafeBottom;
        }

        /// <summary>Colour for a form or morale value on the standard 0-100 scale.</summary>
        public static Color ValueColour(float zeroToHundred)
        {
            if (zeroToHundred >= 75f) return Positive;
            if (zeroToHundred >= 50f) return Gold;
            if (zeroToHundred >= 30f) return Warning;
            return Negative;
        }

        /// <summary>Colour for an attribute on the 1-20 scale.</summary>
        public static Color AttributeColour(int value)
        {
            if (value >= 16) return Positive;
            if (value >= 13) return Gold;
            if (value >= 9) return Muted;
            return Dim;
        }

        public static Color FormColour(char result)
        {
            switch (result)
            {
                case 'W': return Positive;
                case 'D': return Neutral;
                case 'L': return Negative;
                default: return Dim;
            }
        }
    }
}
