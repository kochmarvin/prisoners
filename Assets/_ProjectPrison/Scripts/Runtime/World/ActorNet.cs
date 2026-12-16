using System;
using System.Collections.Generic;
using ProjectPrison.Domain.Config;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Lobby;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectPrison.World
{
    /// <summary>
    /// Public, server-owned figure proxy (NET-02). The same prefab is used for guards, human inmates and NPC inmates.
    /// It carries only in-world data: ActorId, visible role (uniform), prisoner number, appearance and crouch state.
    /// It never stores whether a human controls it or which connection does.
    /// </summary>
    [RequireComponent(typeof(ActorMotor))]
    public sealed class ActorNet : NetworkBehaviour
    {
        private static readonly Dictionary<ushort, ActorNet> s_byActorId = new Dictionary<ushort, ActorNet>();
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public static IReadOnlyDictionary<ushort, ActorNet> All => s_byActorId;
        public static event Action<ActorNet> AnySpawned;
        public static event Action<ActorNet> AnyDespawned;

        public static bool TryGet(ushort actorId, out ActorNet actor) => s_byActorId.TryGetValue(actorId, out actor);

        [SerializeField] private Renderer[] bodyRenderers = Array.Empty<Renderer>();
        [SerializeField] private Renderer[] skinRenderers = Array.Empty<Renderer>();
        /// <summary>Uniform parts only guards wear (cap). Same prefab for every figure, toggled by the visible role.</summary>
        [SerializeField] private Renderer[] guardRenderers = Array.Empty<Renderer>();
        /// <summary>Uncoloured details (visor). Only hidden from the own first-person camera.</summary>
        [SerializeField] private Renderer[] detailRenderers = Array.Empty<Renderer>();
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Renderer cuffMarker;

        private readonly NetworkVariable<ushort> _actorId = new NetworkVariable<ushort>();
        private readonly NetworkVariable<byte> _visibleRole = new NetworkVariable<byte>();
        private readonly NetworkVariable<ushort> _prisonerNumber = new NetworkVariable<ushort>();
        private readonly NetworkVariable<byte> _appearance = new NetworkVariable<byte>();
        public byte Appearance => _appearance.Value;
        private readonly NetworkVariable<bool> _crouched = new NetworkVariable<bool>();
        /// <summary>Visible custody state (cuffed figures are recognisable in the world, for NPCs and humans alike).</summary>
        private readonly NetworkVariable<byte> _custody = new NetworkVariable<byte>();
        /// <summary>Visible knockout state (CMB-01). Set by the host only.</summary>
        private readonly NetworkVariable<bool> _knockedOut = new NetworkVariable<bool>();

        private ActorMotor _motor;
        private ushort _registeredId;
        private bool _hasPendingInit;
        private ushort _pendingActorId;
        private Role _pendingRole;
        private ushort _pendingNumber;
        private byte _pendingAppearance;
        private MaterialPropertyBlock _block;
        private float _down;

        public ushort ActorId => _actorId.Value;
        public Role VisibleRole => (Role)_visibleRole.Value;
        public ushort PrisonerNumber => _prisonerNumber.Value;
        public bool IsCrouchedVisual => _crouched.Value;
        public CustodyState VisibleCustody => (CustodyState)_custody.Value;
        public bool IsKnockedOutVisual => _knockedOut.Value;
        public ActorMotor Motor => _motor;

        private static readonly Color InmateUniform = new Color(0.93f, 0.48f, 0.13f);
        private static readonly Color GuardUniform = new Color(0.16f, 0.24f, 0.45f);
        private static readonly Color[] SkinTones =
        {
            new Color(0.98f, 0.84f, 0.71f), new Color(0.89f, 0.72f, 0.57f), new Color(0.78f, 0.57f, 0.42f),
            new Color(0.63f, 0.44f, 0.31f), new Color(0.48f, 0.33f, 0.23f), new Color(0.36f, 0.25f, 0.18f),
            new Color(0.94f, 0.78f, 0.62f), new Color(0.70f, 0.50f, 0.36f),
        };

        private void Awake()
        {
            _motor = GetComponent<ActorMotor>();
        }

        /// <summary>Server only, before Spawn(): stores the public identity applied in OnNetworkSpawn.</summary>
        public void ServerPrepare(ushort actorId, Role visibleRole, ushort prisonerNumber, byte appearance, BalanceSettings balance)
        {
            _hasPendingInit = true;
            _pendingActorId = actorId;
            _pendingRole = visibleRole;
            _pendingNumber = prisonerNumber;
            _pendingAppearance = appearance;
            _motor.Init(balance);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer && _hasPendingInit)
            {
                _actorId.Value = _pendingActorId;
                _visibleRole.Value = (byte)_pendingRole;
                _prisonerNumber.Value = _pendingNumber;
                _appearance.Value = _pendingAppearance;
                _hasPendingInit = false;
            }
            _motor.enabled = IsServer;

            _actorId.OnValueChanged += OnActorIdChanged;
            _visibleRole.OnValueChanged += OnVisualChanged;
            _appearance.OnValueChanged += OnVisualChanged;
            _crouched.OnValueChanged += OnCrouchChanged;
            _custody.OnValueChanged += OnCustodyChanged;

            Register(_actorId.Value);
            ApplyVisuals();
            ApplyCrouchVisual(_crouched.Value);
            ApplyCustodyVisual();
        }

        public override void OnNetworkDespawn()
        {
            _actorId.OnValueChanged -= OnActorIdChanged;
            _visibleRole.OnValueChanged -= OnVisualChanged;
            _appearance.OnValueChanged -= OnVisualChanged;
            _crouched.OnValueChanged -= OnCrouchChanged;
            _custody.OnValueChanged -= OnCustodyChanged;
            Unregister();
        }

        /// <summary>Server: runs one movement step and publishes the visible crouch state.</summary>
        public void ServerSimulate(float deltaTime)
        {
            if (!IsServer) return;
            _motor.Simulate(deltaTime);
            if (_crouched.Value != _motor.IsCrouched) _crouched.Value = _motor.IsCrouched;
        }

        public void ServerSetKnockedOut(bool knockedOut)
        {
            if (IsServer && _knockedOut.Value != knockedOut) _knockedOut.Value = knockedOut;
        }

        public void ServerSetCustody(CustodyState state)
        {
            if (IsServer && _custody.Value != (byte)state) _custody.Value = (byte)state;
        }

        /// <summary>Server only: moves the figure without interpolated sliding (execution chair, test setup).</summary>
        public void ServerTeleport(Vector3 position, float yaw)
        {
            if (!IsServer) return;
            var controller = GetComponent<CharacterController>();
            if (controller) controller.enabled = false;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            if (TryGetComponent<NetworkTransform>(out var sync)) sync.Teleport(position, rotation, transform.localScale);
            else transform.SetPositionAndRotation(position, rotation);
            if (controller) controller.enabled = true;
            _motor.SetInput(new MotorInput { Yaw = yaw });
        }

        /// <summary>Local presentation only: hides the own body from the own first-person camera, shadows stay.</summary>
        public void SetFirstPersonHidden(bool hidden)
        {
            var mode = hidden ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            foreach (var r in bodyRenderers) if (r) r.shadowCastingMode = mode;
            foreach (var r in skinRenderers) if (r) r.shadowCastingMode = mode;
            foreach (var r in guardRenderers) if (r) r.shadowCastingMode = mode;
            foreach (var r in detailRenderers) if (r) r.shadowCastingMode = mode;
            if (cuffMarker) cuffMarker.shadowCastingMode = mode;
        }

        private void OnActorIdChanged(ushort previous, ushort next) => Register(next);
        private void OnVisualChanged(byte previous, byte next) => ApplyVisuals();
        private void OnCrouchChanged(bool previous, bool next) => ApplyCrouchVisual(next);
        private void OnCustodyChanged(byte previous, byte next) => ApplyCustodyVisual();

        private void ApplyCustodyVisual()
        {
            if (cuffMarker) cuffMarker.enabled = VisibleCustody == CustodyState.Cuffed;
        }

        private void Register(ushort id)
        {
            if (id == 0 || id == _registeredId) return;
            Unregister();
            _registeredId = id;
            s_byActorId[id] = this;
            AnySpawned?.Invoke(this);
        }

        private void Unregister()
        {
            if (_registeredId == 0) return;
            if (s_byActorId.TryGetValue(_registeredId, out var current) && current == this) s_byActorId.Remove(_registeredId);
            _registeredId = 0;
            AnyDespawned?.Invoke(this);
        }

        private void ApplyVisuals()
        {
            _block ??= new MaterialPropertyBlock();
            var uniform = VisibleRole == Role.Guard ? GuardUniform : InmateUniform;
            var skin = SkinTones[_appearance.Value % SkinTones.Length];
            SetColor(bodyRenderers, uniform);
            SetColor(skinRenderers, skin);
            foreach (var r in guardRenderers) if (r) r.enabled = VisibleRole == Role.Guard;
        }

        private void SetColor(Renderer[] renderers, Color color)
        {
            foreach (var r in renderers)
            {
                if (!r) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, color);
                r.SetPropertyBlock(_block);
            }
        }

        /// <summary>Block figures tip over while knocked out (CMB-01 stand-in for a ragdoll), same for humans and NPCs.</summary>
        private void Update()
        {
            if (!visualRoot) return;
            var target = IsSpawned && _knockedOut.Value ? 1f : 0f;
            if (Mathf.Approximately(_down, target)) return;
            _down = Mathf.MoveTowards(_down, target, Time.deltaTime * 4f);
            visualRoot.localRotation = Quaternion.Euler(-88f * _down, 0f, 0f);
            visualRoot.localPosition = new Vector3(0f, 0.2f * _down, -0.9f * _down);
        }

        private void ApplyCrouchVisual(bool crouched)
        {
            if (!visualRoot) return;
            visualRoot.localScale = new Vector3(1f, crouched ? 0.62f : 1f, 1f);
        }
    }
}
