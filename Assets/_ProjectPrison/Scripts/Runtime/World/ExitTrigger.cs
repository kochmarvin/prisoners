using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>Exit trigger of an escape route. The host validates the escape (ESC-01); entering the volume alone proves nothing.</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ExitTrigger : MonoBehaviour
    {
        private static readonly List<ExitTrigger> s_all = new List<ExitTrigger>();
        public static IReadOnlyList<ExitTrigger> All => s_all;

        public RouteId route = RouteId.Vent;
        private BoxCollider _box;

        private void OnEnable()
        {
            _box = GetComponent<BoxCollider>();
            _box.isTrigger = true;
            s_all.Add(this);
        }

        private void OnDisable() => s_all.Remove(this);

        public bool Contains(Vector3 position) => _box.bounds.Contains(position + Vector3.up * 0.5f);
        public Vector3 Center => _box.bounds.center;
    }
}
