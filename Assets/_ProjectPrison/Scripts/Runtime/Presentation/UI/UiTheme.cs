using UnityEngine;

namespace ProjectPrison.Presentation.UI
{
    /// <summary>
    /// The game's look for all IMGUI screens: dark translucent panels, amber accent (prison warning colour), flat
    /// buttons with hover/press states and the OS font Bahnschrift where available (never shipped with the game).
    /// <see cref="Apply"/> swaps in the themed skin at the start of OnGUI, so every existing GUILayout control picks it up.
    /// </summary>
    public static class UiTheme
    {
        public static readonly Color Accent = new Color(1f, 0.72f, 0.25f);
        public static readonly Color AccentDark = new Color(0.55f, 0.36f, 0.08f);
        public static readonly Color Text = new Color(0.9f, 0.92f, 0.95f);
        public static readonly Color TextDim = new Color(0.62f, 0.66f, 0.72f);
        public static readonly Color Good = new Color(0.48f, 0.89f, 0.55f);
        public static readonly Color Bad = new Color(1f, 0.38f, 0.32f);
        public static readonly Color PanelColor = new Color(0.055f, 0.06f, 0.075f, 0.9f);

        private static GUISkin s_skin;
        private static Font s_font;

        public static GUIStyle Title { get; private set; }
        public static GUIStyle Subtitle { get; private set; }
        public static GUIStyle Header { get; private set; }
        public static GUIStyle Hint { get; private set; }
        public static GUIStyle MenuButton { get; private set; }
        /// <summary>Main call to action (start, continue): amber fill.</summary>
        public static GUIStyle PrimaryButton { get; private set; }
        public static GUIStyle Panel { get; private set; }
        public static GUIStyle PanelLight { get; private set; }
        public static GUIStyle Badge { get; private set; }
        public static GUIStyle Rich { get; private set; }
        public static GUIStyle Center { get; private set; }
        public static Font Font => s_font;

        /// <summary>Call first thing in OnGUI.</summary>
        public static void Apply()
        {
            // Rebuilt when the OS font or skin went away (scene/domain changes in the editor).
            if (s_skin == null || s_font == null || (s_skin.font == null && s_font != null)) Build(GUI.skin);
            GUI.skin = s_skin;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_skin = null;
            s_font = null;
            s_gradient = null;
        }

        private static void Build(GUISkin source)
        {
            s_font = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Segoe UI", "Arial" }, 16);
            if (s_font != null) s_font.hideFlags = HideFlags.HideAndDontSave;
            s_skin = Object.Instantiate(source);
            s_skin.name = "ProjectPrisonSkin";
            s_skin.hideFlags = HideFlags.HideAndDontSave;
            if (s_font != null) s_skin.font = s_font;

            var panel = Tex(PanelColor, new Color(1f, 1f, 1f, 0.08f));
            var buttonNormal = Tex(new Color(0.14f, 0.15f, 0.18f, 0.95f), new Color(1f, 1f, 1f, 0.1f));
            var buttonHover = Tex(new Color(0.2f, 0.21f, 0.26f, 0.98f), Accent * new Color(1f, 1f, 1f, 0.7f));
            var buttonActive = Tex(AccentDark, Accent);
            var buttonOn = Tex(new Color(0.42f, 0.28f, 0.07f, 0.98f), Accent);
            var field = Tex(new Color(0.07f, 0.08f, 0.1f, 1f), new Color(1f, 1f, 1f, 0.16f));
            var fieldFocus = Tex(new Color(0.07f, 0.08f, 0.1f, 1f), Accent);

            s_skin.box = new GUIStyle(source.box) { border = new RectOffset(1, 1, 1, 1), padding = new RectOffset(12, 12, 10, 10) };
            SetAll(s_skin.box, panel, Text);
            s_skin.window = new GUIStyle(s_skin.box);

            s_skin.label = new GUIStyle(source.label) { fontSize = 15, richText = true, padding = new RectOffset(2, 2, 3, 3) };
            s_skin.label.normal.textColor = Text;

            s_skin.button = new GUIStyle(source.button)
            {
                fontSize = 15,
                border = new RectOffset(1, 1, 1, 1),
                padding = new RectOffset(12, 12, 7, 7),
                margin = new RectOffset(3, 3, 3, 3),
                alignment = TextAnchor.MiddleCenter,
                richText = true,
            };
            SetStates(s_skin.button, buttonNormal, buttonHover, buttonActive, buttonOn);

            s_skin.toggle = new GUIStyle(source.toggle) { fontSize = 15 };
            s_skin.toggle.normal.textColor = Text;
            s_skin.toggle.onNormal.textColor = Accent;
            s_skin.toggle.hover.textColor = Color.white;
            s_skin.toggle.onHover.textColor = Accent;

            s_skin.textField = new GUIStyle(source.textField) { fontSize = 15, border = new RectOffset(1, 1, 1, 1), padding = new RectOffset(8, 8, 6, 6) };
            SetAll(s_skin.textField, field, Color.white);
            s_skin.textField.focused.background = fieldFocus;
            s_skin.textField.hover.background = fieldFocus;
            s_skin.textArea = new GUIStyle(s_skin.textField);

            s_skin.horizontalSlider = new GUIStyle(source.horizontalSlider) { fixedHeight = 6, border = new RectOffset(1, 1, 1, 1), margin = new RectOffset(4, 4, 10, 10) };
            SetAll(s_skin.horizontalSlider, Tex(new Color(0.22f, 0.23f, 0.27f, 1f), new Color(0.22f, 0.23f, 0.27f, 1f)), Text);
            s_skin.horizontalSliderThumb = new GUIStyle(source.horizontalSliderThumb) { fixedWidth = 14, fixedHeight = 18, border = new RectOffset(1, 1, 1, 1) };
            SetStates(s_skin.horizontalSliderThumb, Tex(Accent, Accent), Tex(Color.white, Color.white), Tex(AccentDark, Accent), Tex(Accent, Accent));

            s_skin.scrollView = new GUIStyle(source.scrollView);
            s_skin.verticalScrollbar = new GUIStyle(source.verticalScrollbar) { fixedWidth = 8, border = new RectOffset(1, 1, 1, 1) };
            SetAll(s_skin.verticalScrollbar, Tex(new Color(0.1f, 0.11f, 0.13f, 0.8f), new Color(0.1f, 0.11f, 0.13f, 0.8f)), Text);
            s_skin.verticalScrollbarThumb = new GUIStyle(source.verticalScrollbarThumb) { fixedWidth = 8, border = new RectOffset(1, 1, 1, 1) };
            SetAll(s_skin.verticalScrollbarThumb, Tex(new Color(0.35f, 0.36f, 0.4f, 1f), new Color(0.35f, 0.36f, 0.4f, 1f)), Text);
            s_skin.settings.cursorColor = Accent;
            s_skin.settings.selectionColor = Accent * new Color(1f, 1f, 1f, 0.4f);

            Title = new GUIStyle(s_skin.label) { fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
            Title.normal.textColor = Color.white;
            Subtitle = new GUIStyle(s_skin.label) { fontSize = 18, alignment = TextAnchor.UpperLeft };
            Subtitle.normal.textColor = Accent;
            Header = new GUIStyle(s_skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
            Header.normal.textColor = Accent;
            Hint = new GUIStyle(s_skin.label) { fontSize = 13, wordWrap = true };
            Hint.normal.textColor = TextDim;
            Rich = new GUIStyle(s_skin.label) { richText = true, wordWrap = true };
            Center = new GUIStyle(s_skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16 };

            MenuButton = new GUIStyle(s_skin.button) { fontSize = 22, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(22, 12, 10, 10), fixedHeight = 52 };
            SetStates(MenuButton,
                Tex(new Color(0.06f, 0.065f, 0.08f, 0.72f), new Color(1f, 1f, 1f, 0.06f)),
                Tex(new Color(0.16f, 0.13f, 0.08f, 0.9f), Accent),
                Tex(AccentDark, Accent),
                Tex(new Color(0.3f, 0.2f, 0.06f, 0.92f), Accent));
            MenuButton.hover.textColor = Accent;
            MenuButton.onNormal.textColor = Accent;
            MenuButton.onHover.textColor = Accent;

            PrimaryButton = new GUIStyle(s_skin.button) { fontSize = 19, fontStyle = FontStyle.Bold };
            SetStates(PrimaryButton, Tex(new Color(0.85f, 0.58f, 0.16f, 1f), Accent), Tex(Accent, Color.white), Tex(AccentDark, Accent), Tex(Accent, Accent));
            foreach (var st in new[] { PrimaryButton.normal, PrimaryButton.hover, PrimaryButton.active, PrimaryButton.onNormal, PrimaryButton.onHover })
                st.textColor = new Color(0.08f, 0.06f, 0.03f);

            Panel = new GUIStyle(s_skin.box) { padding = new RectOffset(22, 22, 18, 18) };
            PanelLight = new GUIStyle(s_skin.box);
            SetAll(PanelLight, Tex(new Color(1f, 1f, 1f, 0.05f), new Color(1f, 1f, 1f, 0.05f)), Text);
            Badge = new GUIStyle(s_skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(6, 6, 2, 2) };
            Badge.normal.background = Tex(AccentDark, Accent);
            Badge.normal.textColor = Color.white;
            Badge.border = new RectOffset(1, 1, 1, 1);
        }

        /// <summary>Full-screen tint (vignettes, fades).</summary>
        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>Horizontal gradient from <paramref name="left"/> to <paramref name="right"/> colour.</summary>
        public static void Gradient(Rect r, Color left, Color right)
        {
            if (s_gradient == null)
            {
                s_gradient = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (var x = 0; x < 64; x++) s_gradient.SetPixel(x, 0, new Color(1f, 1f, 1f, 1f - x / 63f));
                s_gradient.Apply();
            }
            Fill(r, right);
            var old = GUI.color;
            GUI.color = left;
            GUI.DrawTexture(r, s_gradient);
            GUI.color = old;
        }

        private static Texture2D s_gradient;

        private static void SetAll(GUIStyle style, Texture2D background, Color text)
        {
            foreach (var state in new[] { style.normal, style.hover, style.active, style.focused, style.onNormal, style.onHover, style.onActive, style.onFocused })
            {
                state.background = background;
                state.textColor = text;
            }
        }

        private static void SetStates(GUIStyle style, Texture2D normal, Texture2D hover, Texture2D active, Texture2D on)
        {
            style.normal.background = normal;
            style.normal.textColor = Text;
            style.hover.background = hover;
            style.hover.textColor = Color.white;
            style.active.background = active;
            style.active.textColor = Color.white;
            style.focused.background = normal;
            style.focused.textColor = Text;
            style.onNormal.background = on;
            style.onNormal.textColor = Color.white;
            style.onHover.background = on;
            style.onHover.textColor = Color.white;
            style.onActive.background = active;
            style.onActive.textColor = Color.white;
            style.onFocused.background = on;
            style.onFocused.textColor = Color.white;
        }

        /// <summary>4x4 texture with a 1 px border (9-sliced via the style border).</summary>
        private static Texture2D Tex(Color fill, Color border)
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
            for (var y = 0; y < 4; y++)
                for (var x = 0; x < 4; x++)
                    t.SetPixel(x, y, x == 0 || y == 0 || x == 3 || y == 3 ? border : fill);
            t.Apply();
            return t;
        }
    }
}
