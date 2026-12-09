using ProjectPrison.Domain.Config;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>Sanitised movement intent. Humans (via network input) and NPCs (via their brain) fill the same struct.</summary>
    public struct MotorInput
    {
        public Vector2 Move;
        public float Yaw;
        public float Pitch;
        public bool Sprint;
        public bool Crouch;
        public byte JumpCounter;
    }

    /// <summary>
    /// Server-side first-person body (MOV-01). Only the host calls <see cref="Simulate"/>;
    /// every actor uses the same BalanceSettings, so roles and NPCs share identical body values.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class ActorMotor : MonoBehaviour
    {
        private const float InputTimeoutSeconds = 0.5f;

        private CharacterController _controller;
        private BalanceSettings _balance;
        private MotorInput _input;
        private float _verticalVelocity;
        private byte _lastJumpCounter;
        private bool _jumpCounterInitialised;
        private float _inputAge;
        private Vector3 _external;

        /// <summary>Server: knocked out figures ignore input (CMB-01).</summary>
        public bool Disabled { get; set; }

        /// <summary>Server: a short shove (push, punch). Decays quickly and is capped so nobody is pushed through walls.</summary>
        public void AddImpulse(Vector3 velocity)
        {
            velocity.y = 0f;
            _external = Vector3.ClampMagnitude(_external + velocity, 6f);
        }

        public bool IsCrouched { get; private set; }
        public float Yaw => _input.Yaw;
        public float Pitch => _input.Pitch;
        public Vector3 Velocity { get; private set; }

        public Vector3 EyePosition
        {
            get
            {
                var eye = _balance == null ? 1.6f : (IsCrouched ? _balance.EyeHeightCrouched : _balance.EyeHeightStanding);
                return transform.position + Vector3.up * eye;
            }
        }

        public void Init(BalanceSettings balance)
        {
            _balance = balance;
            _controller = GetComponent<CharacterController>();
            ApplyHeight(false);
        }

        public void SetInput(in MotorInput input)
        {
            var move = input.Move;
            if (float.IsNaN(move.x) || float.IsNaN(move.y)) move = Vector2.zero;
            if (move.sqrMagnitude > 1f) move.Normalize();

            var pitchLimit = _balance?.MaxPitch ?? 85f;
            _input = new MotorInput
            {
                Move = move,
                Yaw = float.IsNaN(input.Yaw) ? _input.Yaw : Mathf.Repeat(input.Yaw, 360f),
                Pitch = float.IsNaN(input.Pitch) ? 0f : Mathf.Clamp(input.Pitch, -pitchLimit, pitchLimit),
                Sprint = input.Sprint,
                Crouch = input.Crouch,
                JumpCounter = input.JumpCounter,
            };
            if (!_jumpCounterInitialised)
            {
                _lastJumpCounter = input.JumpCounter;
                _jumpCounterInitialised = true;
            }
            _inputAge = 0f;
        }

        public void ClearInput()
        {
            _input.Move = Vector2.zero;
            _input.Sprint = false;
        }

        public void Simulate(float deltaTime)
        {
            if (_balance == null || _controller == null || deltaTime <= 0f) return;

            _inputAge += deltaTime;
            if (_inputAge > InputTimeoutSeconds) ClearInput();

            if (_input.Crouch != IsCrouched) TrySetCrouch(_input.Crouch);

            if (!Disabled) transform.rotation = Quaternion.Euler(0f, _input.Yaw, 0f);

            var speed = IsCrouched ? _balance.CrouchSpeed : (_input.Sprint ? _balance.SprintSpeed : _balance.WalkSpeed);
            var planar = Disabled ? Vector3.zero : (transform.right * _input.Move.x + transform.forward * _input.Move.y) * speed;
            planar += _external;
            _external = Vector3.MoveTowards(_external, Vector3.zero, 14f * deltaTime);

            var grounded = _controller.isGrounded;
            if (grounded && _verticalVelocity < 0f) _verticalVelocity = -2f;

            if (_input.JumpCounter != _lastJumpCounter)
            {
                _lastJumpCounter = _input.JumpCounter;
                if (grounded && !IsCrouched && !Disabled) _verticalVelocity = Mathf.Sqrt(_balance.JumpHeight * -2f * _balance.Gravity);
            }

            _verticalVelocity += _balance.Gravity * deltaTime;
            var motion = new Vector3(planar.x, _verticalVelocity, planar.z) * deltaTime;
            var before = transform.position;
            _controller.Move(motion);
            Velocity = (transform.position - before) / deltaTime;
        }

        private void TrySetCrouch(bool crouch)
        {
            if (!crouch)
            {
                // Only stand up when there is head room.
                var radius = _controller.radius * 0.95f;
                var bottom = transform.position + Vector3.up * (radius + 0.05f);
                var top = transform.position + Vector3.up * (_balance.StandingHeight - radius);
                if (Physics.CheckCapsule(bottom + Vector3.up * _balance.CrouchHeight * 0.5f, top, radius, ~0, QueryTriggerInteraction.Ignore))
                {
                    var hits = Physics.OverlapCapsule(bottom + Vector3.up * _balance.CrouchHeight * 0.5f, top, radius, ~0, QueryTriggerInteraction.Ignore);
                    foreach (var hit in hits)
                    {
                        if (hit.transform != transform && !hit.transform.IsChildOf(transform)) return;
                    }
                }
            }
            ApplyHeight(crouch);
        }

        private void ApplyHeight(bool crouch)
        {
            IsCrouched = crouch;
            var height = crouch ? _balance.CrouchHeight : _balance.StandingHeight;
            _controller.height = height;
            _controller.center = new Vector3(0f, height * 0.5f, 0f);
        }
    }
}
