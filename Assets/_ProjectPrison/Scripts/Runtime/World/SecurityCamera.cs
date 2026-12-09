using System.Collections.Generic;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>
    /// Fixed security camera (GRD-02). Limited coverage on purpose: no full surveillance from one terminal (MAP-02).
    /// The host uses position and field of view for camera observations; the guard's client renders the view locally.
    /// </summary>
    public sealed class SecurityCamera : MonoBehaviour
    {
        private static readonly List<SecurityCamera> s_all = new List<SecurityCamera>();

        public int index;
        public string label = "Kamera";
        public float fieldOfView = 70f;
        public float range = 24f;

        public static IReadOnlyList<SecurityCamera> All => s_all;

        public static SecurityCamera ByIndex(int index)
        {
            foreach (var c in s_all) if (c.index == index) return c;
            return null;
        }

        private void OnEnable() => s_all.Add(this);
        private void OnDisable() => s_all.Remove(this);
    }
}
