using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>
    /// Clip-free humanoid animation through Mecanim muscles (HumanPoseHandler): relaxed arms, walk cycle from the
    /// visible speed, crouch and a fall-over pose for knockouts. Runs identically on every client for every figure,
    /// driven only by replicated movement, so humans and NPCs animate the same way (NPC-01).
    /// </summary>
    public sealed class ProceduralHumanoid : MonoBehaviour
    {
        [SerializeField] private ActorLook look;
        [SerializeField] private ActorNet actor;

        private HumanPoseHandler _handler;
        private HumanPose _pose;
        private Animator _boundAnimator;
        private int _armDownL, _armDownR, _armFrontL, _armFrontR, _forearmL, _forearmR;
        private int _legFrontL, _legFrontR, _kneeL, _kneeR, _spineFront, _chestFront, _headNod, _footL, _footR;
        private Vector3 _lastPosition;
        private float _speed;
        private float _phase;
        private float _crouch;
        private float _down;
        private Vector3 _restBodyPosition;
        private Quaternion _restBodyRotation;

        private void LateUpdate()
        {
            var animator = look != null ? look.Animator : null;
            if (animator == null || !animator.isHuman || animator.avatar == null) return;
            if (animator != _boundAnimator) Bind(animator);

            var dt = Mathf.Max(Time.deltaTime, 0.0001f);
            var position = transform.position;
            var planar = new Vector2(position.x - _lastPosition.x, position.z - _lastPosition.z).magnitude / dt;
            _lastPosition = position;
            _speed = Mathf.Lerp(_speed, Mathf.Min(planar, 8f), 1f - Mathf.Exp(-10f * dt));
            var walk = Mathf.Clamp01(_speed / 3.5f);
            _phase += dt * Mathf.Lerp(4f, 9f, Mathf.Clamp01(_speed / 6f)) * (walk > 0.05f ? 1f : 0f);
            _crouch = Mathf.MoveTowards(_crouch, actor != null && actor.IsCrouchedVisual ? 1f : 0f, dt * 5f);
            _down = Mathf.MoveTowards(_down, actor != null && actor.IsKnockedOutVisual ? 1f : 0f, dt * 4f);

            _handler.GetHumanPose(ref _pose);
            // Keep the body upright at its rest pose; only muscles change (reading it back every frame drifts).
            _pose.bodyPosition = _restBodyPosition - Vector3.up * (0.25f * _crouch);
            _pose.bodyRotation = _restBodyRotation;
            var m = _pose.muscles;
            for (var i = 0; i < m.Length; i++) m[i] = 0f;

            var swing = Mathf.Sin(_phase) * walk;
            var cuffed = actor != null && actor.VisibleCustody == Domain.Custody.CustodyState.Cuffed;

            m[_armDownL] = -0.62f;
            m[_armDownR] = -0.62f;
            m[_armFrontL] = cuffed ? 0.45f : -swing * 0.3f;
            m[_armFrontR] = cuffed ? 0.45f : swing * 0.3f;
            m[_forearmL] = cuffed ? 0.5f : 0.05f + 0.15f * walk;
            m[_forearmR] = cuffed ? 0.5f : 0.05f + 0.15f * walk;
            m[_legFrontL] = swing * 0.32f + _crouch * 0.75f;
            m[_legFrontR] = -swing * 0.32f + _crouch * 0.75f;
            m[_kneeL] = 1f - Mathf.Max(0f, -Mathf.Cos(_phase)) * 0.45f * walk - _crouch * 1.4f;
            m[_kneeR] = 1f - Mathf.Max(0f, Mathf.Cos(_phase)) * 0.45f * walk - _crouch * 1.4f;
            m[_footL] = _crouch * 0.4f;
            m[_footR] = _crouch * 0.4f;
            m[_spineFront] = _crouch * 0.35f + walk * 0.08f;
            m[_chestFront] = _crouch * 0.2f;
            m[_headNod] = -_crouch * 0.2f;

            _handler.SetHumanPose(ref _pose);

            // Knockout: the whole model tips over (simple ragdoll stand-in, CMB-01).
            var model = look.ModelRoot;
            if (model != null)
            {
                model.localRotation = Quaternion.Euler(-88f * _down, 0f, 0f);
                model.localPosition = new Vector3(0f, 0.18f * _down, -0.9f * _down);
            }
        }

        private void Bind(Animator animator)
        {
            _boundAnimator = animator;
            _handler?.Dispose();
            _handler = new HumanPoseHandler(animator.avatar, animator.transform);
            _pose = new HumanPose();
            _handler.GetHumanPose(ref _pose);
            _restBodyPosition = _pose.bodyPosition;
            _restBodyRotation = _pose.bodyRotation;
            _lastPosition = transform.position;
            _armDownL = Muscle("Left Arm Down-Up");
            _armDownR = Muscle("Right Arm Down-Up");
            _armFrontL = Muscle("Left Arm Front-Back");
            _armFrontR = Muscle("Right Arm Front-Back");
            _forearmL = Muscle("Left Forearm Stretch");
            _forearmR = Muscle("Right Forearm Stretch");
            _legFrontL = Muscle("Left Upper Leg Front-Back");
            _legFrontR = Muscle("Right Upper Leg Front-Back");
            _kneeL = Muscle("Left Lower Leg Stretch");
            _kneeR = Muscle("Right Lower Leg Stretch");
            _footL = Muscle("Left Foot Up-Down");
            _footR = Muscle("Right Foot Up-Down");
            _spineFront = Muscle("Spine Front-Back");
            _chestFront = Muscle("Chest Front-Back");
            _headNod = Muscle("Head Nod Down-Up");
        }

        private static int Muscle(string name)
        {
            var names = HumanTrait.MuscleName;
            for (var i = 0; i < names.Length; i++) if (names[i] == name) return i;
            Debug.LogWarning($"[ProceduralHumanoid] Muscle '{name}' not found.");
            return 0;
        }

        private void OnDestroy() => _handler?.Dispose();
    }
}
