using System.Collections.Generic;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>
    /// Fixed sign in the world (room name or object label). Pure orientation aid: it carries no round data and is the
    /// same for every player and role. The HUD draws it when it is in view and not hidden behind a wall.
    /// </summary>
    public sealed class RoomSign : MonoBehaviour
    {
        private static readonly List<RoomSign> s_all = new List<RoomSign>();

        public static IReadOnlyList<RoomSign> All => s_all;

        public string text;
        public Color color = Color.white;
        public float range = 30f;
        public bool large = true;

        private void OnEnable() => s_all.Add(this);
        private void OnDisable() => s_all.Remove(this);
    }
}
