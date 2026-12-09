using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>Networked door. Visible, physical and authoritative state stay in sync because only the host writes it (MAP-02).</summary>
    public sealed class DoorNet : NetworkBehaviour
    {
        private static readonly Dictionary<string, DoorNet> s_byId = new Dictionary<string, DoorNet>();
        public static bool TryGet(string id, out DoorNet door) => s_byId.TryGetValue(id ?? string.Empty, out door);

        [SerializeField] private string doorId;
        [SerializeField] private Collider blocker;
        [SerializeField] private Renderer[] renderers = System.Array.Empty<Renderer>();
        [SerializeField] private bool startOpen;

        private readonly NetworkVariable<bool> _open = new NetworkVariable<bool>();

        public string DoorId => doorId;
        public bool IsOpen => _open.Value;

        private void OnEnable()
        {
            if (!string.IsNullOrEmpty(doorId)) s_byId[doorId] = this;
        }

        private void OnDisable()
        {
            if (!string.IsNullOrEmpty(doorId) && s_byId.TryGetValue(doorId, out var d) && d == this) s_byId.Remove(doorId);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) _open.Value = startOpen;
            _open.OnValueChanged += OnOpenChanged;
            Apply(_open.Value);
        }

        public override void OnNetworkDespawn() => _open.OnValueChanged -= OnOpenChanged;

        public void ServerSetOpen(bool open)
        {
            if (IsServer && _open.Value != open) _open.Value = open;
        }

        private void OnOpenChanged(bool previous, bool next) => Apply(next);

        private void Apply(bool open)
        {
            if (blocker) blocker.enabled = !open;
            foreach (var r in renderers) if (r) r.enabled = !open;
        }
    }
}
