using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.World
{
    public enum NpcSpotKind : byte
    {
        RollCall = 0,
        Canteen = 1,
        Yard = 2,
        Hall = 3,
        Showers = 4,
        Workshop = 5,
    }

    /// <summary>Places NPCs walk to between tasks. Humans use the same rooms; spots are just navigation targets.</summary>
    public sealed class NpcSpot : MonoBehaviour
    {
        private static readonly List<NpcSpot> s_all = new List<NpcSpot>();
        public static IReadOnlyList<NpcSpot> All => s_all;

        public NpcSpotKind kind;

        private void OnEnable() => s_all.Add(this);
        private void OnDisable() => s_all.Remove(this);
    }
}
