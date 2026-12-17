using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>
    /// Networked door. Visible, physical and authoritative state stay in sync because only the host writes it (MAP-02).
    /// With <see cref="leaves"/> set, the door leaves swing around their hinge (each by its signed angle) instead of
    /// the renderers being hidden; the blocker collider still decides whether the opening is passable.
    /// </summary>
    public sealed class DoorNet : NetworkBehaviour
    {
        private static readonly Dictionary<string, DoorNet> s_byId = new Dictionary<string, DoorNet>();
        public static bool TryGet(string id, out DoorNet door) => s_byId.TryGetValue(id ?? string.Empty, out door);

        [SerializeField] private string doorId;
        [SerializeField] private Collider blocker;
        [SerializeField] private Renderer[] renderers = System.Array.Empty<Renderer>();
        [SerializeField] private bool startOpen;
        [Tooltip("Hinged door leaves (pivot on the hinge). Empty: the renderers are hidden when open.")]
        [SerializeField] private Transform[] leaves = System.Array.Empty<Transform>();
        [Tooltip("Open angle per leaf, signed so double doors swing the same way.")]
        [SerializeField] private float[] leafAngles = System.Array.Empty<float>();
        [SerializeField] private float swingSpeed = 1.2f;

        private readonly NetworkVariable<bool> _open = new NetworkVariable<bool>();
        private Quaternion[] _closedRotations;
        private float _swing;
        private float _swingTarget;

        public string DoorId => doorId;
        public bool IsOpen => _open.Value;
        public IReadOnlyList<Transform> Leaves => leaves;

        private void Awake()
        {
            _closedRotations = new Quaternion[leaves.Length];
            for (var i = 0; i < leaves.Length; i++)
                if (leaves[i] != null) _closedRotations[i] = leaves[i].localRotation;
        }

        private void Update()
        {
            if (leaves.Length == 0 || Mathf.Approximately(_swing, _swingTarget)) return;
            _swing = Mathf.MoveTowards(_swing, _swingTarget, swingSpeed * Time.deltaTime);
            var eased = Mathf.SmoothStep(0f, 1f, _swing);
            for (var i = 0; i < leaves.Length; i++)
            {
                if (leaves[i] == null) continue;
                var angle = i < leafAngles.Length ? leafAngles[i] : 90f;
                leaves[i].localRotation = _closedRotations[i] * Quaternion.Euler(0f, angle * eased, 0f);
            }
        }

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
            _swingTarget = open ? 1f : 0f;
            if (leaves.Length > 0) return;
            foreach (var r in renderers) if (r) r.enabled = !open;
        }
    }
}
