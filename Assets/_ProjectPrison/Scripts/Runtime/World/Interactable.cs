using System.Collections.Generic;
using ProjectPrison.Domain.Lobby;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>What an interaction point is for. The host decides the concrete action from kind, role and state.</summary>
    public enum InteractableKind : byte
    {
        Toggle = 0,
        Task = 1,
        VentPanel = 2,
        CoopSwitch = 3,
        SecurityConsole = 4,
        DoorButton = 5,
        RollCallBoard = 6,
        RecordsTerminal = 7,
        CameraTerminal = 8,
        AlarmTerminal = 9,
        GateConsole = 10,
        MaintStation = 11,
        HintBoard = 12,
        Stash = 13,
        RepairPoint = 14,
        FuseBox = 15,
    }

    /// <summary>TSK-01 tasks. Values are part of the wire format.</summary>
    public enum TaskKind : byte
    {
        None = 0,
        MakeBed = 1,
        GetFood = 2,
        Kitchen = 3,
        Workbench = 4,
        Clean = 5,
        RollCallCheck = 6,
        FacilityCheck = 7,
        Repair = 8,
    }

    /// <summary>
    /// In-scene interaction point (InteractionSystem adapter). Clients only display replicated state; the host
    /// validates every request and changes the state. The same points serve humans and NPCs (TSK-01, NPC-01).
    /// </summary>
    public sealed class Interactable : NetworkBehaviour
    {
        public const byte ActionPrimary = 1;
        /// <summary>Steal from an actor (from behind).</summary>
        public const byte ActionSteal = 2;
        /// <summary>Give the item of slot (value - ActionGiveBase) to an actor.</summary>
        public const byte ActionGiveBase = 10;
        /// <summary>Hide the item of slot (value - ActionHideBase) in a stash.</summary>
        public const byte ActionHideBase = 20;
        /// <summary>Take an item from a stash.</summary>
        public const byte ActionTake = 30;
        public const byte ActionToggle = ActionPrimary;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly List<Interactable> s_all = new List<Interactable>();

        public static IReadOnlyList<Interactable> All => s_all;

        [SerializeField] private string displayName = "Schalter";
        [SerializeField] private InteractableKind kind = InteractableKind.Toggle;
        [SerializeField] private TaskKind task = TaskKind.None;
        [SerializeField] private int cellIndex = -1;
        [SerializeField] private int switchIndex;
        [SerializeField] private string doorId;
        [SerializeField] private RoleMask allowedRoles = RoleMask.Any;
        [SerializeField] private Renderer indicator;
        [SerializeField] private Color offColor = new Color(0.25f, 0.25f, 0.25f);
        [SerializeField] private Color onColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Collider interactionCollider;

        private readonly NetworkVariable<bool> _isOn = new NetworkVariable<bool>();
        private readonly NetworkVariable<ushort> _useCount = new NetworkVariable<ushort>();
        private readonly NetworkVariable<byte> _state = new NetworkVariable<byte>();
        private MaterialPropertyBlock _block;

        public string DisplayName => displayName;
        public InteractableKind Kind => kind;
        public TaskKind Task => task;
        public int CellIndex => cellIndex;
        public int SwitchIndex => switchIndex;
        public string DoorId => doorId;
        public RoleMask AllowedRoles => allowedRoles;
        public bool IsOn => _isOn.Value;
        public int UseCount => _useCount.Value;
        /// <summary>Public, visible state (e.g. route panel state). Meaning depends on the kind.</summary>
        public byte State => _state.Value;
        public Collider InteractionCollider => interactionCollider;

        public bool SupportsAction(byte actionId) => actionId == ActionPrimary || (kind == InteractableKind.Stash && (actionId == ActionTake || (actionId >= ActionHideBase && actionId < ActionHideBase + 5)));

        public Vector3 ClosestPoint(Vector3 from) => interactionCollider ? interactionCollider.ClosestPoint(from) : transform.position;

        private void OnEnable() => s_all.Add(this);
        private void OnDisable() => s_all.Remove(this);

        public override void OnNetworkSpawn()
        {
            _isOn.OnValueChanged += OnStateChanged;
            ApplyState();
        }

        public override void OnNetworkDespawn()
        {
            _isOn.OnValueChanged -= OnStateChanged;
        }

        /// <summary>Server only: toggle action of Toggle-kind points.</summary>
        public void ServerApply(byte actionId)
        {
            if (!IsServer || !SupportsAction(actionId)) return;
            _isOn.Value = !_isOn.Value;
            _useCount.Value++;
        }

        public void ServerSetOn(bool on)
        {
            if (IsServer && _isOn.Value != on) _isOn.Value = on;
        }

        public void ServerSetState(byte state)
        {
            if (IsServer && _state.Value != state) _state.Value = state;
        }

        public void ServerCountUse()
        {
            if (IsServer) _useCount.Value++;
        }

        private void OnStateChanged(bool previous, bool next) => ApplyState();

        private void ApplyState()
        {
            if (!indicator) return;
            _block ??= new MaterialPropertyBlock();
            indicator.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, _isOn.Value ? onColor : offColor);
            indicator.SetPropertyBlock(_block);
        }
    }
}
