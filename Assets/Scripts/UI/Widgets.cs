using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// Reusable building blocks for the management interface.
    ///
    /// The UI is constructed in C# rather than from UXML assets. That is a deliberate trade: it
    /// costs some declarative clarity, and in exchange the entire interface is compiled code with
    /// no GUID references to break, no asset import step, and no way for a layout file to drift out
    /// of sync with the screen that drives it.
    /// </summary>
    public static class Widgets
    {
        public static VisualElement Row(float height = 0f)
        {
            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            if (height > 0f) row.style.height = Theme.S(height);
            return row;
        }

        public static VisualElement Column()
        {
            VisualElement column = new VisualElement();
            column.style.flexDirection = FlexDirection.Column;
            return column;
        }

        public static VisualElement Spacer()
        {
            VisualElement spacer = new VisualElement();
            spacer.style.flexGrow = 1f;
            return spacer;
        }

        public static VisualElement Gap(float points)
        {
            VisualElement gap = new VisualElement();
            gap.style.width = Theme.S(points);
            gap.style.height = Theme.S(points);
            return gap;
        }

        public static Label Text(string value, int size, Color colour, FontStyle style = FontStyle.Normal)
        {
            Label label = new Label(value);
            label.style.fontSize = Theme.F(size);
            label.style.color = colour;
            label.style.unityFontStyleAndWeight = style;
            label.style.paddingLeft = 0;
            label.style.paddingRight = 0;
            label.style.paddingTop = 0;
            label.style.paddingBottom = 0;
            label.style.marginLeft = 0;
            label.style.marginRight = 0;
            label.style.marginTop = 0;
            label.style.marginBottom = 0;
            return label;
        }

        public static Label Title(string value)
        {
            return Text(value, Theme.FontTitle, Theme.White, FontStyle.Bold);
        }

        /// <summary>A section heading: small, gold, letter-spaced by convention of the design.</summary>
        public static Label SectionHeading(string value)
        {
            Label label = Text(value.ToUpperInvariant(), Theme.FontSmall, Theme.Gold, FontStyle.Bold);
            label.style.marginBottom = Theme.S(6);
            return label;
        }

        /// <summary>
        /// A card. The whole interface is built from these — dark panel, hairline border, no
        /// gradients or shadows, because flat panels read better at a glance and cost less to draw.
        /// </summary>
        public static VisualElement Card(string heading = null)
        {
            VisualElement card = new VisualElement();
            card.style.backgroundColor = Theme.Charcoal;
            card.style.paddingLeft = Theme.S(12);
            card.style.paddingRight = Theme.S(12);
            card.style.paddingTop = Theme.S(10);
            card.style.paddingBottom = Theme.S(10);
            card.style.marginBottom = Theme.S(Theme.Gutter);

            SetBorderRadius(card, Theme.CardRadius);
            SetBorderWidth(card, 1f);
            SetBorderColor(card, Theme.Line);

            if (!string.IsNullOrEmpty(heading)) card.Add(SectionHeading(heading));
            return card;
        }

        public static void SetBorderRadius(VisualElement element, float points)
        {
            float r = Theme.S(points);
            element.style.borderTopLeftRadius = r;
            element.style.borderTopRightRadius = r;
            element.style.borderBottomLeftRadius = r;
            element.style.borderBottomRightRadius = r;
        }

        public static void SetBorderWidth(VisualElement element, float points)
        {
            float w = Theme.S(points);
            element.style.borderTopWidth = w;
            element.style.borderBottomWidth = w;
            element.style.borderLeftWidth = w;
            element.style.borderRightWidth = w;
        }

        public static void SetBorderColor(VisualElement element, Color colour)
        {
            element.style.borderTopColor = colour;
            element.style.borderBottomColor = colour;
            element.style.borderLeftColor = colour;
            element.style.borderRightColor = colour;
        }

        public static void SetPadding(VisualElement element, float points)
        {
            float p = Theme.S(points);
            element.style.paddingLeft = p;
            element.style.paddingRight = p;
            element.style.paddingTop = p;
            element.style.paddingBottom = p;
        }

        /// <summary>
        /// A primary action button. Height is pinned to the minimum touch target so no button in
        /// the game can ever be too small for a thumb.
        /// </summary>
        public static Button PrimaryButton(string label, Action onClick)
        {
            Button button = new Button(onClick);
            button.text = label;
            button.style.height = Theme.S(Theme.MinTouchTarget);
            button.style.minHeight = Theme.S(Theme.MinTouchTarget);
            button.style.fontSize = Theme.F(Theme.FontBody);
            button.style.backgroundColor = Theme.Gold;
            button.style.color = Theme.Black;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.style.marginLeft = 0;
            button.style.marginRight = 0;
            SetBorderRadius(button, 5f);
            SetBorderWidth(button, 0f);
            return button;
        }

        public static Button SecondaryButton(string label, Action onClick)
        {
            Button button = new Button(onClick);
            button.text = label;
            button.style.height = Theme.S(Theme.MinTouchTarget);
            button.style.minHeight = Theme.S(Theme.MinTouchTarget);
            button.style.fontSize = Theme.F(Theme.FontBody);
            button.style.backgroundColor = Theme.CharcoalLight;
            button.style.color = Theme.White;
            button.style.marginLeft = 0;
            button.style.marginRight = 0;
            SetBorderRadius(button, 5f);
            SetBorderWidth(button, 1f);
            SetBorderColor(button, Theme.Line);
            return button;
        }

        /// <summary>
        /// A tappable name. Every player name in the game is one of these — the spec requires that
        /// tapping any name anywhere opens that player's profile, and routing them all through one
        /// widget is what guarantees it rather than hoping each screen remembered.
        /// </summary>
        public static Label LinkLabel(string text, int size, Action onClick, Color? colour = null)
        {
            Label label = Text(text, size, colour ?? Theme.White);
            label.style.minHeight = Theme.S(Theme.MinTouchTarget * 0.72f);
            label.style.unityTextAlign = TextAnchor.MiddleLeft;

            if (onClick != null)
            {
                label.RegisterCallback<ClickEvent>(_ => onClick());
                label.RegisterCallback<PointerDownEvent>(_ => label.style.color = Theme.GoldBright);
                label.RegisterCallback<PointerUpEvent>(_ => label.style.color = colour ?? Theme.White);
                label.style.color = colour ?? Theme.White;
            }

            return label;
        }

        /// <summary>A horizontal bar, used for attributes, condition, morale and confidence.</summary>
        public static VisualElement Meter(float fraction, Color colour, float width, float height = 6f)
        {
            VisualElement track = new VisualElement();
            track.style.width = Theme.S(width);
            track.style.height = Theme.S(height);
            track.style.backgroundColor = Theme.CharcoalLighter;
            SetBorderRadius(track, height * 0.5f);

            VisualElement fill = new VisualElement();
            fill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f);
            fill.style.height = Length.Percent(100f);
            fill.style.backgroundColor = colour;
            SetBorderRadius(fill, height * 0.5f);

            track.Add(fill);
            return track;
        }

        /// <summary>A labelled statistic, the basic unit of the dashboard.</summary>
        public static VisualElement Stat(string caption, string value, Color? valueColour = null)
        {
            VisualElement column = Column();
            column.style.marginRight = Theme.S(16);

            Label valueLabel = Text(value, Theme.FontLarge, valueColour ?? Theme.White, FontStyle.Bold);
            Label captionLabel = Text(caption.ToUpperInvariant(), Theme.FontTiny, Theme.Dim);

            column.Add(valueLabel);
            column.Add(captionLabel);
            return column;
        }

        /// <summary>A W/D/L form string rendered as coloured pills.</summary>
        public static VisualElement FormStrip(string form)
        {
            VisualElement row = Row();
            if (string.IsNullOrEmpty(form)) return row;

            for (int i = 0; i < form.Length; i++)
            {
                VisualElement pill = new VisualElement();
                pill.style.width = Theme.S(18);
                pill.style.height = Theme.S(18);
                pill.style.marginRight = Theme.S(3);
                pill.style.backgroundColor = Theme.FormColour(form[i]);
                pill.style.alignItems = Align.Center;
                pill.style.justifyContent = Justify.Center;
                SetBorderRadius(pill, 3f);

                Label letter = Text(form[i].ToString(), Theme.FontTiny, Theme.Black, FontStyle.Bold);
                pill.Add(letter);
                row.Add(pill);
            }

            return row;
        }

        /// <summary>A tab bar. Returns the container; the caller wires up selection.</summary>
        public static VisualElement Tabs(string[] labels, int selected, Action<int> onSelect)
        {
            VisualElement bar = Row(Theme.MinTouchTarget);
            bar.style.marginBottom = Theme.S(Theme.Gutter);
            bar.style.borderBottomWidth = Theme.S(1);
            bar.style.borderBottomColor = Theme.Line;

            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                bool active = i == selected;

                Button tab = new Button(() => onSelect(index));
                tab.text = labels[i];
                tab.style.flexGrow = 1f;
                tab.style.height = Theme.S(Theme.MinTouchTarget);
                tab.style.fontSize = Theme.F(Theme.FontSmall);
                tab.style.backgroundColor = Color.clear;
                tab.style.color = active ? Theme.Gold : Theme.Muted;
                tab.style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
                tab.style.marginLeft = 0;
                tab.style.marginRight = 0;
                SetBorderWidth(tab, 0f);
                tab.style.borderBottomWidth = Theme.S(active ? 2f : 0f);
                tab.style.borderBottomColor = Theme.Gold;

                bar.Add(tab);
            }

            return bar;
        }

        /// <summary>
        /// A scroll view configured for touch. Vertical only, with the elastic bounce Unity
        /// defaults to on mobile and no visible scrollbar eating horizontal space.
        /// </summary>
        public static ScrollView Scroll()
        {
            ScrollView scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1f;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.mode = ScrollViewMode.Vertical;
            return scroll;
        }

        /// <summary>A horizontally scrolling strip, for wide tables on a narrow phone.</summary>
        public static ScrollView HorizontalScroll()
        {
            ScrollView scroll = new ScrollView(ScrollViewMode.Horizontal);
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            return scroll;
        }

        /// <summary>A list row with alternating background and a tap target across its full width.</summary>
        public static VisualElement ListRow(int index, Action onClick = null)
        {
            VisualElement row = Row(Theme.RowHeight);
            row.style.backgroundColor = (index & 1) == 0 ? Theme.Charcoal : Theme.CharcoalLight;
            row.style.paddingLeft = Theme.S(10);
            row.style.paddingRight = Theme.S(10);

            if (onClick != null)
            {
                row.RegisterCallback<ClickEvent>(_ => onClick());
                row.RegisterCallback<PointerDownEvent>(_ => row.style.backgroundColor = Theme.CharcoalLighter);
                row.RegisterCallback<PointerUpEvent>(_ =>
                    row.style.backgroundColor = (index & 1) == 0 ? Theme.Charcoal : Theme.CharcoalLight);
            }

            return row;
        }

        /// <summary>
        /// A stepper for a tactical setting: label, current value, and large minus/plus targets.
        /// Sliders are avoided deliberately — precise dragging on a phone is unpleasant, and every
        /// tactical option here has a small number of discrete steps anyway.
        /// </summary>
        public static VisualElement Stepper(string label, string valueText, bool canDecrease,
            bool canIncrease, Action onDecrease, Action onIncrease, Action onLabelTap = null)
        {
            VisualElement row = Row(Theme.MinTouchTarget + 6f);
            row.style.marginBottom = Theme.S(2);

            Label name = Text(label, Theme.FontBody, Theme.White);
            name.style.flexGrow = 1f;
            name.style.unityTextAlign = TextAnchor.MiddleLeft;
            if (onLabelTap != null) name.RegisterCallback<ClickEvent>(_ => onLabelTap());
            row.Add(name);

            Button minus = StepButton("−", canDecrease, onDecrease);
            row.Add(minus);

            Label value = Text(valueText, Theme.FontSmall, Theme.Gold, FontStyle.Bold);
            value.style.width = Theme.S(104);
            value.style.unityTextAlign = TextAnchor.MiddleCenter;
            row.Add(value);

            Button plus = StepButton("+", canIncrease, onIncrease);
            row.Add(plus);

            return row;
        }

        private static Button StepButton(string glyph, bool enabled, Action onClick)
        {
            Button button = new Button(enabled ? onClick : null);
            button.text = glyph;
            button.SetEnabled(enabled);
            button.style.width = Theme.S(Theme.MinTouchTarget);
            button.style.height = Theme.S(Theme.MinTouchTarget);
            button.style.fontSize = Theme.F(Theme.FontLarge);
            button.style.backgroundColor = enabled ? Theme.CharcoalLighter : Theme.Charcoal;
            button.style.color = enabled ? Theme.Gold : Theme.Dim;
            button.style.marginLeft = Theme.S(2);
            button.style.marginRight = Theme.S(2);
            SetBorderRadius(button, 4f);
            SetBorderWidth(button, 0f);
            return button;
        }

        /// <summary>A single attribute line: name, bar, number.</summary>
        public static VisualElement AttributeRow(string name, int value)
        {
            VisualElement row = Row(22f);

            Label label = Text(name, Theme.FontSmall, Theme.Muted);
            label.style.width = Theme.S(112);
            row.Add(label);

            row.Add(Meter(value / 20f, Theme.AttributeColour(value), 70f, 5f));
            row.Add(Gap(6f));

            Label number = Text(value.ToString(), Theme.FontSmall, Theme.AttributeColour(value),
                FontStyle.Bold);
            number.style.width = Theme.S(20);
            number.style.unityTextAlign = TextAnchor.MiddleRight;
            row.Add(number);

            return row;
        }

        /// <summary>Full-width divider.</summary>
        public static VisualElement Divider()
        {
            VisualElement line = new VisualElement();
            line.style.height = Theme.S(1);
            line.style.backgroundColor = Theme.Line;
            line.style.marginTop = Theme.S(6);
            line.style.marginBottom = Theme.S(6);
            return line;
        }

        /// <summary>A small coloured badge, for positions, injuries and status.</summary>
        public static VisualElement Badge(string text, Color background, Color foreground)
        {
            VisualElement badge = new VisualElement();
            badge.style.backgroundColor = background;
            badge.style.paddingLeft = Theme.S(5);
            badge.style.paddingRight = Theme.S(5);
            badge.style.height = Theme.S(18);
            badge.style.justifyContent = Justify.Center;
            badge.style.alignItems = Align.Center;
            SetBorderRadius(badge, 3f);

            badge.Add(Text(text, Theme.FontTiny, foreground, FontStyle.Bold));
            return badge;
        }
    }
}
