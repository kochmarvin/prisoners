using UnityEngine;

namespace ProjectPrison.Presentation
{
    /// <summary>Local accessibility option (PEN-03 "reduzierte Effekte"): no flicker, no flash, quieter execution sound.</summary>
    public static class EffectSettings
    {
        private const string Key = "pp_reduced_effects";
        private static bool? s_reduced;

        public static bool Reduced
        {
            get
            {
                if (!s_reduced.HasValue) s_reduced = PlayerPrefs.GetInt(Key, 0) == 1;
                return s_reduced.Value;
            }
            set
            {
                s_reduced = value;
                PlayerPrefs.SetInt(Key, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }
    }
}
