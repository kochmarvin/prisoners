using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectPrison.Presentation.Player
{
    /// <summary>
    /// Standalone (offline) full-body first-person character. Moves with a CharacterController, drives the
    /// first-person Animator (see FirstPersonAnimatorBuilder) and, while possessed, places the camera at the
    /// character's eyes. Several of these can live in one scene; PlayableCharacterSwitcher decides which one
    /// the player controls. Unpossessed characters stand idle and still obey gravity.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(Animator))]
    public sealed class FirstPersonCharacter : MonoBehaviour
    {
        private static readonly int MoveXId = Animator.StringToHash("MoveX");
        private static readonly int MoveZId = Animator.StringToHash("MoveZ");
        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int TurnId = Animator.StringToHash("Turn");
        private static readonly int GroundedId = Animator.StringToHash("Grounded");
        private static readonly int JumpId = Animator.StringToHash("Jump");

        [Header("Movement (m/s, matched to the Kevin Iglesias clip speeds)")]
        [SerializeField] private float walkSpeed = 1.9f;
        [SerializeField] private float runSpeed = 3.8f;
        [SerializeField] private float sprintSpeed = 5.7f;
        [SerializeField] private float acceleration = 20f;
        [SerializeField] private float airControl = 0.3f;
        [SerializeField] private float jumpHeight = 1.0f;
        [SerializeField] private float gravity = -20f;
        [Tooltip("Short airborne moments (stairs, bumps) shorter than this do not trigger the fall animation.")]
        [SerializeField] private float groundedGrace = 0.15f;

        [Header("Look")]
        [SerializeField] private float mouseSensitivity = 0.12f;
        [SerializeField] private float pitchLimit = 85f;
        [Tooltip("While standing, the body only turns (with the turn-in-place animation) once the view is this far off.")]
        [SerializeField] private float idleTurnThreshold = 60f;
        [SerializeField] private float idleTurnSpeed = 180f;
        [SerializeField] private float moveTurnSpeed = 720f;

        [Header("First-person camera")]
        [Tooltip("Eye position relative to the head bone, in body space (x right, y up, z forward).")]
        [SerializeField] private Vector3 eyeOffset = new Vector3(0f, 0.07f, 0.12f);
        [Tooltip("0 = perfectly steady camera height, 1 = camera follows every head movement of the animation.")]
        [SerializeField, Range(0f, 1f)] private float headBob = 0.35f;
        [Tooltip("Shrinks the head bone while possessed so the head mesh, hair and hats do not block the view.")]
        [SerializeField] private bool hideHeadWhenPossessed = true;
        [SerializeField] private float cameraNearClip = 0.03f;
        [Tooltip("The animations lean the head up to ~0.6 m ahead of the capsule; this keeps the eye out of walls.")]
        [SerializeField] private LayerMask cameraCollisionMask = ~0;
        [SerializeField] private float cameraCollisionRadius = 0.12f;
        [SerializeField] private float cameraRecoverSpeed = 1.5f;

        private CharacterController _controller;
        private Animator _animator;
        private Transform _head;
        private Vector3 _headScale;
        private Camera _camera;
        private float _savedNearClip;
        private AnimatorCullingMode _savedCulling;

        private InputAction _move, _look, _sprint, _walk, _jump;
        private InputAction[] _actions;

        private float _lookYaw, _pitch, _bodyYaw;
        private bool _turning;
        private Vector3 _planarVelocity;
        private float _verticalVelocity;
        private bool _grounded;
        private bool _jumping;
        private float _airTime;
        private float _restEyeHeight;
        private float _eyeReach = float.MaxValue;
        private readonly RaycastHit[] _cameraHits = new RaycastHit[16];

        public bool IsPossessed { get; private set; }
        public string DisplayName => name;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = false;
            if (_animator.isHuman) _head = _animator.GetBoneTransform(HumanBodyBones.Head);
            if (_head != null) _headScale = _head.localScale;

            _restEyeHeight = _head != null ? _head.position.y - transform.position.y + eyeOffset.y : 1.6f;
            _bodyYaw = _lookYaw = transform.eulerAngles.y;

            _move = new InputAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _move.AddBinding("<Gamepad>/leftStick");
            _look = new InputAction("Look", InputActionType.Value, "<Mouse>/delta");
            _sprint = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
            _sprint.AddBinding("<Gamepad>/leftStickPress");
            _walk = new InputAction("Walk", InputActionType.Button, "<Keyboard>/leftCtrl");
            _jump = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _jump.AddBinding("<Gamepad>/buttonSouth");
            _actions = new[] { _move, _look, _sprint, _walk, _jump };
        }

        private void OnDisable()
        {
            if (IsPossessed) Release();
        }

        private void OnDestroy()
        {
            foreach (var action in _actions) action.Dispose();
        }

        /// <summary>Gives control of this character to the player and moves the camera into its head.</summary>
        public void Possess(Camera playerCamera)
        {
            if (IsPossessed) return;
            IsPossessed = true;
            _camera = playerCamera;
            _savedNearClip = _camera.nearClipPlane;
            _camera.nearClipPlane = cameraNearClip;
            _savedCulling = _animator.cullingMode;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            _bodyYaw = _lookYaw = transform.eulerAngles.y;
            _pitch = 0f;
            _turning = false;
            _eyeReach = 0f;
            if (hideHeadWhenPossessed && _head != null) _head.localScale = Vector3.one * 0.0001f;
            foreach (var action in _actions) action.Enable();
        }

        /// <summary>Takes control away again; the character stops and idles.</summary>
        public void Release()
        {
            if (!IsPossessed) return;
            IsPossessed = false;
            foreach (var action in _actions) action.Disable();
            if (_head != null) _head.localScale = _headScale;
            if (_camera != null) _camera.nearClipPlane = _savedNearClip;
            _animator.cullingMode = _savedCulling;
            _camera = null;
            _turning = false;
            _lookYaw = _bodyYaw;
        }

        private void Update()
        {
            var dt = Time.deltaTime;
            if (dt <= 0f) return;

            var moveInput = Vector2.zero;
            var wantsSprint = false;
            var wantsWalk = false;
            var wantsJump = false;
            if (IsPossessed)
            {
                moveInput = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
                wantsSprint = _sprint.IsPressed() && moveInput.y > 0.1f;
                wantsWalk = _walk.IsPressed();
                wantsJump = _jump.WasPressedThisFrame();
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    var delta = _look.ReadValue<Vector2>() * mouseSensitivity;
                    _lookYaw = Mathf.Repeat(_lookYaw + delta.x, 360f);
                    _pitch = Mathf.Clamp(_pitch - delta.y, -pitchLimit, pitchLimit);
                }
            }

            var moving = moveInput.sqrMagnitude > 0.01f;
            var turnDirection = UpdateBodyYaw(moving, dt);

            // Movement is relative to where the player looks, not to where the body currently faces.
            var speed = wantsSprint ? sprintSpeed : wantsWalk ? walkSpeed : runSpeed;
            var wish = Quaternion.Euler(0f, _lookYaw, 0f) * new Vector3(moveInput.x, 0f, moveInput.y) * speed;
            var accel = acceleration * (_grounded ? 1f : airControl);
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, wish, accel * dt);

            if (wantsJump && _grounded && !_jumping)
            {
                _verticalVelocity = Mathf.Sqrt(2f * jumpHeight * -gravity);
                _jumping = true;
                _grounded = false;
                _animator.SetTrigger(JumpId);
            }

            if (_grounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
            else _verticalVelocity += gravity * dt;

            var flags = _controller.Move((_planarVelocity + Vector3.up * _verticalVelocity) * dt);
            if ((flags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f) _verticalVelocity = 0f;

            _grounded = _controller.isGrounded;
            if (_grounded)
            {
                _airTime = 0f;
                if (_verticalVelocity <= 0f) _jumping = false;
            }
            else
            {
                _airTime += dt;
            }

            // Against a wall only the sliding part of the velocity survives. Keeping it (instead of the wished
            // velocity) stops the run cycle and its forward lean, so arms and camera stay out of the wall.
            if ((flags & CollisionFlags.Sides) != 0)
            {
                var actual = _controller.velocity;
                actual.y = 0f;
                if (actual.sqrMagnitude < _planarVelocity.sqrMagnitude) _planarVelocity = actual;
            }

            var local = Quaternion.Inverse(transform.rotation) * _planarVelocity;
            _animator.SetFloat(MoveXId, local.x, 0.1f, dt);
            _animator.SetFloat(MoveZId, local.z, 0.1f, dt);
            _animator.SetFloat(SpeedId, local.magnitude);
            _animator.SetFloat(TurnId, turnDirection, 0.15f, dt);
            _animator.SetBool(GroundedId, _grounded || (!_jumping && _airTime < groundedGrace));
        }

        /// <summary>Rotates the body towards the view. Returns -1/0/1 for the turn-in-place animation.</summary>
        private float UpdateBodyYaw(bool moving, float dt)
        {
            var offset = Mathf.DeltaAngle(_bodyYaw, _lookYaw);
            var turnDirection = 0f;
            if (moving || !_grounded)
            {
                _turning = false;
                _bodyYaw = Mathf.MoveTowardsAngle(_bodyYaw, _lookYaw, moveTurnSpeed * dt);
            }
            else
            {
                if (Mathf.Abs(offset) > idleTurnThreshold) _turning = true;
                if (_turning)
                {
                    _bodyYaw = Mathf.MoveTowardsAngle(_bodyYaw, _lookYaw, idleTurnSpeed * dt);
                    turnDirection = Mathf.Sign(offset);
                    if (Mathf.Abs(Mathf.DeltaAngle(_bodyYaw, _lookYaw)) < 2f) _turning = false;
                }
            }

            transform.rotation = Quaternion.Euler(0f, _bodyYaw, 0f);
            return turnDirection;
        }

        private void LateUpdate()
        {
            if (!IsPossessed || _camera == null) return;

            // Runs after the Animator, so the head bone already holds this frame's pose.
            var body = transform.rotation;
            var eye = _head != null ? _head.position + body * eyeOffset : transform.position + Vector3.up * _restEyeHeight;
            var relativeEyeHeight = eye.y - transform.position.y;
            if (_grounded) _restEyeHeight = Mathf.Lerp(_restEyeHeight, relativeEyeHeight, Time.deltaTime * 0.5f);
            eye.y = Mathf.Lerp(transform.position.y + _restEyeHeight, eye.y, headBob);

            _camera.transform.SetPositionAndRotation(ResolveEyeCollision(eye), Quaternion.Euler(_pitch, _lookYaw, 0f));
        }

        /// <summary>
        /// Casts from the capsule's axis (always free) to the desired eye and pulls the eye back in front of any
        /// wall. Pulling in is instant, moving back out is smoothed so the view does not pop.
        /// </summary>
        private Vector3 ResolveEyeCollision(Vector3 desiredEye)
        {
            var origin = transform.TransformPoint(new Vector3(_controller.center.x, 0f, _controller.center.z));
            origin.y = desiredEye.y;
            var toEye = desiredEye - origin;
            var distance = toEye.magnitude;
            if (distance < 0.0001f) return desiredEye;
            var direction = toEye / distance;

            var allowed = distance;
            var count = Physics.SphereCastNonAlloc(origin, cameraCollisionRadius, direction, _cameraHits, distance,
                cameraCollisionMask, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var hit = _cameraHits[i];
                if (hit.collider == _controller || hit.collider.transform.IsChildOf(transform)) continue;
                allowed = Mathf.Min(allowed, hit.distance);
            }

            _eyeReach = Mathf.Min(allowed, Mathf.MoveTowards(_eyeReach, allowed, cameraRecoverSpeed * Time.deltaTime));
            return origin + direction * _eyeReach;
        }
    }
}
