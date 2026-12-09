using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>
    /// Map zone (MAP-01). Plain trigger volume, evaluated by the host only. Nested volumes (a cell inside the cell block,
    /// the roll-call area inside the yard) win because the smallest containing volume is used.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ZoneVolume : MonoBehaviour
    {
        private static readonly List<ZoneVolume> s_all = new List<ZoneVolume>();

        public ZoneKind kind = ZoneKind.Hall;
        public int cellIndex = -1;

        private BoxCollider _box;
        private float _volume;

        public static IReadOnlyList<ZoneVolume> All => s_all;
        public Bounds Bounds => _box.bounds;

        private void OnEnable()
        {
            _box = GetComponent<BoxCollider>();
            _box.isTrigger = true;
            var size = _box.bounds.size;
            _volume = size.x * size.y * size.z;
            s_all.Add(this);
        }

        private void OnDisable() => s_all.Remove(this);

        public static ZoneKind Resolve(Vector3 position, out int cell)
        {
            ZoneVolume best = null;
            var probe = position + Vector3.up * 0.5f;
            foreach (var zone in s_all)
            {
                if (!zone._box.bounds.Contains(probe)) continue;
                if (best == null || zone._volume < best._volume) best = zone;
            }
            cell = best != null ? best.cellIndex : -1;
            return best != null ? best.kind : ZoneKind.None;
        }

        public Vector3 RandomPointInside(System.Random rng, float margin = 0.8f)
        {
            var b = _box.bounds;
            var x = Mathf.Lerp(b.min.x + margin, b.max.x - margin, (float)rng.NextDouble());
            var z = Mathf.Lerp(b.min.z + margin, b.max.z - margin, (float)rng.NextDouble());
            return new Vector3(x, b.min.y, z);
        }
    }
}
