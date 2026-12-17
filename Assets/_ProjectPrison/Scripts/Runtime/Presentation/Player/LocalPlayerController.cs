using ProjectPrison.Domain.Match;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.World;
using UnityEngine;
using ProjectPrison.Presentation.UI;
using UnityEngine.InputSystem;

namespace ProjectPrison.Presentation.Player
{
    /// <summary>
    /// Local first-person presentation and input (MOV-01). It only sends intents to the host: movement input at the
    /// network tick rate, interaction and drop requests. Position comes back through the server-authoritative
    /// NetworkTransform. Also drives the spectator camera (SPC-01) and the shared execution view (PEN-03).
    /// </summary>
    public sealed class LocalPlayerController : MonoBehaviour
    {
        private const float SendInterval = 1f / 30f;
        private const float LookTargetRange = 8f;

        [SerializeField] private float mouseSensitivity = 0.12f;

        private InputAction _move, _look, _sprint, _crouch, _jump, _interact, _toggleCursor, _drop, _next, _schedule, _attack, _push, _steal;
        private InputAction[] _slots;
        private InputAction[] _all;
        private float _yaw, _pitch;
        private byte _jumpCounter;
        private uint _sequence;
        private float _sendTimer;
        private int _boundRound;
        private ActorNet _ownActor;
        private Camera _camera;
        private int _spectateIndex;

        /// <summary>Set by diagnostics (bot mode). When active, replaces keyboard and mouse input.</summary>
        public IInputOverride Override { get; set; }

        public ActorNet OwnActor => _ownActor;
        public Interactable LookedAtInteractable { get; private set; }
        public ActorNet LookedAtActor { get; private set; }
        public WorldItem LookedAtItem { get; private set; }
        public bool CursorLocked => Cursor.lockState == CursorLockMode.Locked;
        public float Yaw => _yaw;
        public int ActiveSlot { get; private set; }
        public bool ScheduleHeld => _schedule != null && _schedule.IsPressed();
        public ActorNet SpectateTarget { get; private set; }
        public string SpectateName { get; private set; }

        /// <summary>UI panels (control view) ask for a free cursor while open.</summary>
        public bool UiWantsCursor { get; set; }

        public interface IInputOverride
        {
            bool Active { get; }
            Vector2 Move { get; }
            float Yaw { get; }
            bool Sprint { get; }
            bool Crouch { get; }
            bool ConsumeJump();
        }

        private void Awake()
        {
            _move = new InputAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _look = new InputAction("Look", InputActionType.Value, "<Mouse>/delta");
            _sprint = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
            _crouch = new InputAction("Crouch", InputActionType.Button, "<Keyboard>/leftCtrl");
            _jump = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _interact = new InputAction("Interact", InputActionType.Button, "<Keyboard>/e");
            _toggleCursor = new InputAction("ToggleCursor", InputActionType.Button, "<Keyboard>/escape");
            _drop = new InputAction("Drop", InputActionType.Button, "<Keyboard>/g");
            _next = new InputAction("SpectateNext", InputActionType.Button, "<Mouse>/leftButton");
            _next.AddBinding("<Keyboard>/space");
            _schedule = new InputAction("Schedule", InputActionType.Button, "<Keyboard>/tab");
            _attack = new InputAction("Attack", InputActionType.Button, "<Mouse>/leftButton");
            _push = new InputAction("Push", InputActionType.Button, "<Mouse>/rightButton");
            _steal = new InputAction("Steal", InputActionType.Button, "<Keyboard>/f");
            _slots = new InputAction[5];
            for (var i = 0; i < 5; i++) _slots[i] = new InputAction("Slot" + (i + 1), InputActionType.Button, "<Keyboard>/" + (i + 1));
            _all = new[] { _move, _look, _sprint, _crouch, _jump, _interact, _toggleCursor, _drop, _next, _schedule, _attack, _push, _steal, _slots[0], _slots[1], _slots[2], _slots[3], _slots[4] };
        }

        private void OnEnable()
        {
            foreach (var a in _all) a.Enable();
        }

        private void OnDisable()
        {
            foreach (var a in _all) a.Disable();
            SetCursorLocked(false);
        }

        private void OnDestroy()
        {
            foreach (var a in _all) a.Dispose();
        }

        private void Update()
        {
            var session = NetSession.Instance;
            var client = session != null ? session.Client : null;
            if (client == null) return;
            if (!_camera) _camera = Camera.main;

            if (client.Match.Phase == MatchPhase.ExecutionSequence)
            {
                ShowExecutionView();
                return;
            }
            EndExecutionView();
            if (client.IsSpectator && client.Match.Phase == MatchPhase.Playing)
            {
                UpdateSpectator(client);
                return;
            }
            SpectateTarget = null;

            if (!client.HasActiveBinding || !ActorNet.TryGet(client.Binding.ActorId, out var actor))
            {
                ReleaseActor();
                return;
            }

            if (_ownActor != actor || _boundRound != client.Binding.RoundId) BindActor(actor, client.Binding.RoundId);

            if (_toggleCursor.WasPressedThisFrame())
            {
                // Esc closes an open panel first, otherwise it opens or closes the pause menu.
                if (UiWantsCursor) UiWantsCursor = false;
                else
                {
                    PauseState.Open = !PauseState.Open;
                    SetCursorLocked(!PauseState.Open);
                }
            }
            var botActive = Override != null && Override.Active;
            if (!botActive)
            {
                if ((UiWantsCursor || PauseState.Open) && CursorLocked) SetCursorLocked(false);
            }

            for (var i = 0; i < _slots.Length; i++)
                if (_slots[i].WasPressedThisFrame()) ActiveSlot = i;

            Vector2 move;
            bool sprint, crouch;
            if (botActive)
            {
                move = Override.Move;
                sprint = Override.Sprint;
                crouch = Override.Crouch;
                _yaw = Override.Yaw;
                _pitch = 0f;
                if (Override.ConsumeJump()) _jumpCounter++;
            }
            else if (CursorLocked)
            {
                var look = _look.ReadValue<Vector2>() * GameSettings.MouseSensitivity * (mouseSensitivity / 0.12f);
                if (GameSettings.InvertY) look.y = -look.y;
                _yaw = Mathf.Repeat(_yaw + look.x, 360f);
                var maxPitch = session.Balance.MaxPitch;
                _pitch = Mathf.Clamp(_pitch - look.y, -maxPitch, maxPitch);
                move = _move.ReadValue<Vector2>();
                sprint = _sprint.IsPressed();
                crouch = _crouch.IsPressed();
                if (_jump.WasPressedThisFrame()) _jumpCounter++;
            }
            else
            {
                move = Vector2.zero;
                sprint = false;
                crouch = false;
            }

            _sendTimer += Time.unscaledDeltaTime;
            if (_sendTimer >= SendInterval && client.Match.Phase == MatchPhase.Playing)
            {
                _sendTimer = 0f;
                session.SendInput(new InputMessage
                {
                    RoundId = client.Binding.RoundId,
                    Sequence = ++_sequence,
                    MoveX = move.x,
                    MoveZ = move.y,
                    Yaw = _yaw,
                    Pitch = _pitch,
                    Flags = (byte)((sprint ? InputMessage.FlagSprint : 0) | (crouch ? InputMessage.FlagCrouch : 0)),
                    JumpCounter = _jumpCounter,
                });
            }

            UpdateCamera(actor, session);
            UpdateLookTargets(actor, session);

            if (!botActive && CursorLocked)
            {
                if (_interact.WasPressedThisFrame())
                {
                    if (LookedAtInteractable != null) session.RequestInteract(LookedAtInteractable.NetworkObjectId, InteractionFor(LookedAtInteractable, client));
                    else if (LookedAtItem != null) session.RequestInteract(LookedAtItem.NetworkObjectId, Interactable.ActionPrimary);
                    else if (LookedAtActor != null) session.RequestInteract(LookedAtActor.NetworkObjectId, InteractionFor(LookedAtActor, client));
                }
                if (_steal.WasPressedThisFrame() && LookedAtActor != null && client.MyRole == Domain.Lobby.Role.Inmate)
                    session.RequestInteract(LookedAtActor.NetworkObjectId, Interactable.ActionSteal);
                if (_attack.WasPressedThisFrame() && LookedAtActor != null)
                    session.RequestAttack(LookedAtActor.NetworkObjectId, client.MyRole == Domain.Lobby.Role.Guard ? Domain.Security.AttackKind.Baton : Domain.Security.AttackKind.Punch);
                if (_push.WasPressedThisFrame() && LookedAtActor != null) session.RequestAttack(LookedAtActor.NetworkObjectId, Domain.Security.AttackKind.Push);
                if (_drop.WasPressedThisFrame()) session.RequestDrop(ActiveSlot);
            }
        }

        public bool ActiveSlotHasItem(Services.ClientState client)
        {
            var inventory = client.Inventory;
            return inventory != null && ActiveSlot < inventory.Slots.Count && inventory.Slots[ActiveSlot].Kind != Domain.Items.ItemKind.None;
        }

        /// <summary>Context action for E: stash hides the active item or takes one; an inmate gets the active item unless cuffed (then free).</summary>
        public byte InteractionFor(Interactable point, Services.ClientState client)
        {
            if (point.Kind == InteractableKind.Stash) return ActiveSlotHasItem(client) ? (byte)(Interactable.ActionHideBase + ActiveSlot) : Interactable.ActionTake;
            return Interactable.ActionPrimary;
        }

        public byte InteractionFor(ActorNet actor, Services.ClientState client)
        {
            if (client.MyRole != Domain.Lobby.Role.Inmate || actor.VisibleRole != Domain.Lobby.Role.Inmate) return Interactable.ActionPrimary;
            if (actor.VisibleCustody == Domain.Custody.CustodyState.Cuffed) return Interactable.ActionPrimary;
            return ActiveSlotHasItem(client) ? (byte)(Interactable.ActionGiveBase + ActiveSlot) : Interactable.ActionPrimary;
        }

        private void BindActor(ActorNet actor, int roundId)
        {
            if (_ownActor) _ownActor.SetFirstPersonHidden(false);
            _ownActor = actor;
            _boundRound = roundId;
            _yaw = actor.transform.eulerAngles.y;
            _pitch = 0f;
            _sequence = 0;
            _jumpCounter = 0;
            ActiveSlot = 0;
            UiWantsCursor = false;
            PauseState.Open = false;
            actor.SetFirstPersonHidden(true);
            _camera = Camera.main;
            SetCursorLocked(Override == null || !Override.Active);
        }

        private void ReleaseActor()
        {
            if (_ownActor) _ownActor.SetFirstPersonHidden(false);
            _ownActor = null;
            _boundRound = 0;
            LookedAtInteractable = null;
            LookedAtActor = null;
            LookedAtItem = null;
            if (CursorLocked) SetCursorLocked(false);
        }

        /// <summary>Seconds since this client started showing the execution sequence, -1 outside of it.</summary>
        public float ExecutionTime => _executionStart < 0f ? -1f : Time.unscaledTime - _executionStart;

        private float _executionStart = -1f;
        private Light _executionLight;

        /// <summary>PEN-03: slow push towards the chair, flickering light while the current runs (steady with reduced effects).</summary>
        private void ShowExecutionView()
        {
            LookedAtInteractable = null;
            LookedAtActor = null;
            LookedAtItem = null;
            if (_executionStart < 0f) _executionStart = Time.unscaledTime;
            var t = ExecutionTime;
            var anchors = SceneAnchors.Instance;
            if (!_camera || anchors == null || anchors.executionCamera == null) return;

            var start = anchors.executionCamera.position;
            var chair = anchors.executionChair != null ? anchors.executionChair.position + Vector3.up * 1.1f : start + anchors.executionCamera.forward * 4f;
            var push = EffectSettings.Reduced ? 0f : Mathf.SmoothStep(0f, 1.4f, Mathf.Clamp01(t / 5f));
            var position = Vector3.MoveTowards(start, chair, push);
            _camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(chair - position));

            if (_executionLight == null)
            {
                var go = new GameObject("ExecutionLight");
                _executionLight = go.AddComponent<Light>();
                _executionLight.type = LightType.Point;
                _executionLight.color = new Color(0.65f, 0.8f, 1f);
                _executionLight.range = 6f;
            }
            _executionLight.transform.position = chair + Vector3.up * 0.8f;
            _executionLight.enabled = true;
            var current = t > 1.5f && t < 4.5f;
            if (!current) _executionLight.intensity = 0.4f;
            else if (EffectSettings.Reduced) _executionLight.intensity = 2f;
            else _executionLight.intensity = Random.value < 0.5f ? Random.Range(3f, 7f) : 0.2f;
        }

        private void EndExecutionView()
        {
            _executionStart = -1f;
            if (_executionLight != null) _executionLight.enabled = false;
        }

        /// <summary>SPC-01: passive view of the active players this client was told about. No interaction, no free camera.</summary>
        private void UpdateSpectator(Services.ClientState client)
        {
            ReleaseActor();
            var list = client.Spectate;
            if (list.Count == 0 || client.SpectateRound != client.Match.RoundId)
            {
                SpectateTarget = null;
                return;
            }
            if (_next.WasPressedThisFrame()) _spectateIndex++;
            for (var attempt = 0; attempt < list.Count; attempt++)
            {
                var entry = list[((_spectateIndex % list.Count) + list.Count) % list.Count];
                if (ActorNet.TryGet(entry.ActorId, out var target))
                {
                    SpectateTarget = target;
                    SpectateName = entry.Name;
                    break;
                }
                _spectateIndex++;
            }
            if (!_camera || SpectateTarget == null) return;
            var t = SpectateTarget.transform;
            var position = t.position - t.forward * 2.6f + Vector3.up * 2.3f;
            _camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(t.position + Vector3.up * 1.4f - position));
        }

        private void UpdateCamera(ActorNet actor, NetSession session)
        {
            if (!_camera) return;
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, GameSettings.FieldOfView, 0.25f);
            var eye = actor.IsCrouchedVisual ? session.Balance.EyeHeightCrouched : session.Balance.EyeHeightStanding;
            _camera.transform.SetPositionAndRotation(actor.transform.position + Vector3.up * eye, Quaternion.Euler(_pitch, _yaw, 0f));
        }

        private void UpdateLookTargets(ActorNet self, NetSession session)
        {
            LookedAtInteractable = null;
            LookedAtActor = null;
            LookedAtItem = null;
            if (!_camera) return;
            var ray = new Ray(_camera.transform.position, _camera.transform.forward);
            var hits = Physics.RaycastAll(ray, LookTargetRange, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.transform.IsChildOf(self.transform)) continue;
                var interactable = hit.collider.GetComponentInParent<Interactable>();
                if (interactable != null)
                {
                    if (hit.distance <= session.Balance.InteractRange + 0.4f) LookedAtInteractable = interactable;
                    return;
                }
                var item = hit.collider.GetComponentInParent<WorldItem>();
                if (item != null)
                {
                    if (hit.distance <= session.Balance.InteractRange + 0.4f) LookedAtItem = item;
                    return;
                }
                var actor = hit.collider.GetComponentInParent<ActorNet>();
                if (actor != null) LookedAtActor = actor;
                return;
            }
        }

        public void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
