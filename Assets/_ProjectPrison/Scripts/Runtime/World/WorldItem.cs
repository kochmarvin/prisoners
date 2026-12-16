using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>Public world item (ITM-01). Exists only while the item lies in the world; inventories are private host data.</summary>
    public sealed class WorldItem : NetworkBehaviour
    {
        private static readonly Dictionary<ushort, WorldItem> s_byItemId = new Dictionary<ushort, WorldItem>();
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public static IReadOnlyDictionary<ushort, WorldItem> All => s_byItemId;

        [SerializeField] private Renderer body;

        private readonly NetworkVariable<ushort> _itemId = new NetworkVariable<ushort>();
        private readonly NetworkVariable<byte> _kind = new NetworkVariable<byte>();
        private ushort _pendingId;
        private ItemKind _pendingKind;
        private ushort _registered;

        public ushort ItemId => _itemId.Value;
        public ItemKind Kind => (ItemKind)_kind.Value;

        public void ServerPrepare(ushort itemId, ItemKind kind)
        {
            _pendingId = itemId;
            _pendingKind = kind;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                _itemId.Value = _pendingId;
                _kind.Value = (byte)_pendingKind;
            }
            _kind.OnValueChanged += OnKindChanged;
            _itemId.OnValueChanged += OnIdChanged;
            Register(_itemId.Value);
            ApplyLook();
        }

        public override void OnNetworkDespawn()
        {
            _kind.OnValueChanged -= OnKindChanged;
            _itemId.OnValueChanged -= OnIdChanged;
            if (_registered != 0 && s_byItemId.TryGetValue(_registered, out var w) && w == this) s_byItemId.Remove(_registered);
            _registered = 0;
        }

        private void OnKindChanged(byte p, byte n) => ApplyLook();
        private void OnIdChanged(ushort p, ushort n) => Register(n);

        private void Register(ushort id)
        {
            if (id == 0) return;
            if (_registered != 0) s_byItemId.Remove(_registered);
            _registered = id;
            s_byItemId[id] = this;
        }

        private void ApplyLook()
        {
            if (!body) return;
            var block = new MaterialPropertyBlock();
            body.GetPropertyBlock(block);
            block.SetColor(BaseColorId, ColorOf(Kind));
            body.SetPropertyBlock(block);
            var scale = Kind == ItemKind.Broom ? new Vector3(0.12f, 0.12f, 1.2f) : Kind == ItemKind.Tray ? new Vector3(0.45f, 0.05f, 0.32f) : new Vector3(0.22f, 0.22f, 0.22f);
            body.transform.localScale = scale;
            // The item position is its resting point: lift the body so it sits on the floor instead of half inside it.
            body.transform.localPosition = new Vector3(0f, scale.y * 0.5f + 0.04f, 0f);
        }

        public static Color ColorOf(ItemKind kind)
        {
            switch (kind)
            {
                case ItemKind.VentToken: return new Color(0.15f, 0.45f, 1f);
                case ItemKind.MaintToken: return new Color(1f, 0.15f, 0.1f);
                case ItemKind.Broom: return new Color(0.55f, 0.38f, 0.2f);
                case ItemKind.Tray: return new Color(0.75f, 0.75f, 0.78f);
                default: return Color.white;
            }
        }
    }
}
