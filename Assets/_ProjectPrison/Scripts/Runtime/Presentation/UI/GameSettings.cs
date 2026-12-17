using UnityEngine;

namespace ProjectPrison.Presentation.UI
{
    /// <summary>
    /// Player options (settings screen). Stored in PlayerPrefs, applied on load and whenever they change.
    /// Purely local presentation: nothing here is sent to the host.
    /// </summary>
    public static class GameSettings
    {
        private const string Prefix = "pp_set_";

        public static float MouseSensitivity { get; private set; } = 0.12f;
        public static bool InvertY { get; private set; }
        public static float FieldOfView { get; private set; } = 75f;
        public static float MasterVolume { get; private set; } = 0.9f;
        public static int Quality { get; private set; } = -1;
        public static bool Fullscreen { get; private set; } = true;
        public static bool VSync { get; private set; } = true;
        public static bool ShowFps { get; private set; }

        public const float MinSensitivity = 0.03f;
        public const float MaxSensitivity = 0.4f;
        public const float MinFov = 60f;
        public const float MaxFov = 100f;

        private static bool s_loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void LoadOnStart() => EnsureLoaded();

        public static void EnsureLoaded()
        {
            if (s_loaded) return;
            s_loaded = true;
            try
            {
                MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "sens", MouseSensitivity), MinSensitivity, MaxSensitivity);
                InvertY = PlayerPrefs.GetInt(Prefix + "invert", 0) == 1;
                FieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "fov", FieldOfView), MinFov, MaxFov);
                MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "volume", MasterVolume));
                Quality = PlayerPrefs.GetInt(Prefix + "quality", QualitySettings.GetQualityLevel());
                Fullscreen = PlayerPrefs.GetInt(Prefix + "fullscreen", Screen.fullScreen ? 1 : 0) == 1;
                VSync = PlayerPrefs.GetInt(Prefix + "vsync", 1) == 1;
                ShowFps = PlayerPrefs.GetInt(Prefix + "fps", 0) == 1;
            }
            catch
            {
                // Preferences are optional; defaults stay.
            }
            Apply();
        }

        public static void SetMouseSensitivity(float v) { MouseSensitivity = Mathf.Clamp(v, MinSensitivity, MaxSensitivity); Save(); }
        public static void SetInvertY(bool v) { InvertY = v; Save(); }
        public static void SetFieldOfView(float v) { FieldOfView = Mathf.Clamp(Mathf.Round(v), MinFov, MaxFov); Save(); }
        public static void SetMasterVolume(float v) { MasterVolume = Mathf.Clamp01(v); Save(); Apply(); }
        public static void SetQuality(int v) { Quality = Mathf.Clamp(v, 0, QualitySettings.names.Length - 1); Save(); Apply(); }
        public static void SetFullscreen(bool v) { Fullscreen = v; Save(); Apply(); }
        public static void SetVSync(bool v) { VSync = v; Save(); Apply(); }
        public static void SetShowFps(bool v) { ShowFps = v; Save(); }

        public static void ResetToDefaults()
        {
            MouseSensitivity = 0.12f;
            InvertY = false;
            FieldOfView = 75f;
            MasterVolume = 0.9f;
            Quality = QualitySettings.names.Length - 1;
            VSync = true;
            ShowFps = false;
            Save();
            Apply();
        }

        private static void Apply()
        {
            AudioListener.volume = MasterVolume;
            if (Quality >= 0 && Quality < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != Quality)
                QualitySettings.SetQualityLevel(Quality, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            if (!Application.isEditor && Screen.fullScreen != Fullscreen)
                Screen.fullScreenMode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }

        private static void Save()
        {
            try
            {
                PlayerPrefs.SetFloat(Prefix + "sens", MouseSensitivity);
                PlayerPrefs.SetInt(Prefix + "invert", InvertY ? 1 : 0);
                PlayerPrefs.SetFloat(Prefix + "fov", FieldOfView);
                PlayerPrefs.SetFloat(Prefix + "volume", MasterVolume);
                PlayerPrefs.SetInt(Prefix + "quality", Quality);
                PlayerPrefs.SetInt(Prefix + "fullscreen", Fullscreen ? 1 : 0);
                PlayerPrefs.SetInt(Prefix + "vsync", VSync ? 1 : 0);
                PlayerPrefs.SetInt(Prefix + "fps", ShowFps ? 1 : 0);
                PlayerPrefs.Save();
            }
            catch
            {
                // Preferences are optional.
            }
        }
    }
}
