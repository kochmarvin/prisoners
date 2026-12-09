using System.Collections.Generic;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>Red warning light (GRD-03). Presentation only; switched by the public alarm state.</summary>
    [RequireComponent(typeof(Light))]
    public sealed class AlarmLight : MonoBehaviour
    {
        private static readonly List<AlarmLight> s_all = new List<AlarmLight>();
        public static IReadOnlyList<AlarmLight> All => s_all;

        public Light Light { get; private set; }

        private void OnEnable()
        {
            Light = GetComponent<Light>();
            Light.enabled = false;
            s_all.Add(this);
        }

        private void OnDisable() => s_all.Remove(this);
    }
}
