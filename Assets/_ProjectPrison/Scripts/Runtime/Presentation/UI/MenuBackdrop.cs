using System.Linq;
using UnityEngine;

namespace ProjectPrison.Presentation.UI
{
    /// <summary>
    /// Cinematic menu background: the shots of the real prison (Resources/MenuShots, captured by the editor tool
    /// MenuShotCapture) cross-fade with a slow zoom and pan, captioned with the place they show.
    /// </summary>
    public static class MenuBackdrop
    {
        private const float ShotSeconds = 8f;
        private const float FadeSeconds = 1.6f;

        private static Texture2D[] s_shots;
        private static string[] s_captions;

        public static bool HasShots
        {
            get
            {
                Load();
                return s_shots.Length > 0;
            }
        }

        private static void Load()
        {
            if (s_shots != null) return;
            s_shots = Resources.LoadAll<Texture2D>("MenuShots").OrderBy(t => t.name).ToArray();
            s_captions = s_shots.Select(t => Caption(t.name)).ToArray();
        }

        private static string Caption(string file)
        {
            var name = file.Contains("_") ? file.Substring(file.IndexOf('_') + 1) : file;
            return name.Replace("_", " ").Replace("ue", "ü").Replace("ae", "ä").Replace("oe", "ö");
        }

        /// <summary>Draws the slideshow over <paramref name="screen"/>, darkened by <paramref name="darken"/>.</summary>
        public static void Draw(Rect screen, float darken = 0.3f, bool caption = true, int fixedShot = -1)
        {
            Load();
            UiTheme.Fill(screen, Color.black);
            if (s_shots.Length == 0) return;

            var t = Time.unscaledTime;
            var index = fixedShot >= 0 ? fixedShot % s_shots.Length : (int)(t / ShotSeconds) % s_shots.Length;
            var local = fixedShot >= 0 ? t % 30f : t % ShotSeconds;
            DrawShot(screen, index, local / ShotSeconds, 1f);
            if (fixedShot < 0 && local > ShotSeconds - FadeSeconds)
            {
                var next = (index + 1) % s_shots.Length;
                DrawShot(screen, next, 0f, (local - (ShotSeconds - FadeSeconds)) / FadeSeconds);
            }
            if (darken > 0f) UiTheme.Fill(screen, new Color(0f, 0f, 0f, darken));

            if (!caption || UiTheme.Hint == null) return;
            var style = new GUIStyle(UiTheme.Hint) { alignment = TextAnchor.LowerRight, fontSize = 14, wordWrap = false };
            GUI.Label(new Rect(screen.xMax - 420, screen.yMax - 62, 400, 24), "◆  " + s_captions[index].ToUpperInvariant(), style);
        }

        private static void DrawShot(Rect screen, int index, float progress, float alpha)
        {
            var tex = s_shots[index];
            var aspect = tex.width / (float)tex.height;
            var zoom = 1.06f + 0.08f * Mathf.SmoothStep(0f, 1f, progress);
            var w = Mathf.Max(screen.width, screen.height * aspect) * zoom;
            var h = w / aspect;
            if (h < screen.height * zoom)
            {
                h = screen.height * zoom;
                w = h * aspect;
            }
            // Each shot pans in its own direction.
            var dir = new Vector2((index % 2 == 0 ? 1f : -1f), (index % 3 == 0 ? -0.5f : 0.5f));
            var slack = new Vector2(w - screen.width, h - screen.height);
            var offset = Vector2.Scale(slack * 0.5f, Vector2.one + dir * (progress - 0.5f));
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(new Rect(screen.x - offset.x, screen.y - offset.y, w, h), tex, ScaleMode.StretchToFill);
            GUI.color = old;
        }
    }

    /// <summary>Pause menu state shared by the HUD and the local player controller (Esc).</summary>
    public static class PauseState
    {
        public static bool Open { get; set; }
    }
}
