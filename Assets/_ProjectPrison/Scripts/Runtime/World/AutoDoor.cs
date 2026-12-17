using System.Collections.Generic;
using UnityEngine;

namespace ProjectPrison.World
{
    /// <summary>
    /// Hinged map door that swings open when a character comes close and closes again once nobody is near. It always
    /// opens away from the person walking through. The transform must sit on the hinge (Synty doors do: the leaf spans
    /// local x -width..0). Not networked: every peer evaluates it from the replicated actor positions; only the host's
    /// copy matters for movement, because movement is simulated there. Gameplay doors (DoorNet) are separate.
    /// </summary>
    public sealed class AutoDoor : MonoBehaviour
    {
        private const float CheckInterval = 0.1f;
        private const float MoverRefreshInterval = 1f;

        private static readonly List<AutoDoor> s_all = new List<AutoDoor>();
        private static readonly List<CharacterController> s_movers = new List<CharacterController>();
        private static float s_nextMoverRefresh;
        private static int s_moverFrame = -1;

        [SerializeField] private float openAngle = 95f;
        [SerializeField] private float triggerRadius = 2.2f;
        [SerializeField] private float swingSpeed = 260f;
        [SerializeField] private float closeDelay = 0.8f;

        private Quaternion _closed;
        private Vector3 _localCenter;
        private Collider[] _colliders;
        private float _angle;
        private float _target;
        private float _lastNear = -100f;
        private float _nextCheck;

        public static IReadOnlyList<AutoDoor> All => s_all;
        public bool IsClosed => Mathf.Abs(_angle) < 0.5f && _target == 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_movers.Clear();
            s_nextMoverRefresh = 0f;
            s_moverFrame = -1;
        }

        private void Awake()
        {
            _closed = transform.localRotation;
            _colliders = GetComponentsInChildren<Collider>(true);
            var filter = GetComponent<MeshFilter>();
            _localCenter = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds.center : new Vector3(-0.5f, 1f, 0f);
            _nextCheck = Random.value * CheckInterval;
        }

        private void OnEnable() => s_all.Add(this);
        private void OnDisable() => s_all.Remove(this);

        private static void RefreshMovers()
        {
            if (s_moverFrame == Time.frameCount) return;
            s_moverFrame = Time.frameCount;
            if (Time.time < s_nextMoverRefresh) return;
            s_nextMoverRefresh = Time.time + MoverRefreshInterval;
            s_movers.Clear();
            s_movers.AddRange(Object.FindObjectsByType<CharacterController>(FindObjectsInactive.Exclude));
        }

        private void Update()
        {
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + CheckInterval;
                RefreshMovers();
                Evaluate();
            }

            if (Mathf.Approximately(_angle, _target)) return;
            _angle = Mathf.MoveTowards(_angle, _target, swingSpeed * Time.deltaTime);
            transform.localRotation = _closed * Quaternion.Euler(0f, _angle, 0f);
            SetColliders(IsClosed);
        }

        private void Evaluate()
        {
            // Hinge frame of the closed door, independent of the current swing.
            var parent = transform.parent;
            var closedWorld = parent != null ? parent.rotation * _closed : _closed;
            var center = transform.position + closedWorld * _localCenter;
            var normal = closedWorld * Vector3.forward;

            CharacterController nearest = null;
            var best = triggerRadius * triggerRadius;
            foreach (var mover in s_movers)
            {
                if (mover == null || !mover.enabled) continue;
                // Same floor only: the door sits on the floor, the character's root too.
                if (Mathf.Abs(mover.transform.position.y - transform.position.y) > 1.5f) continue;
                var offset = mover.transform.position - center;
                offset.y = 0f;
                var d = offset.sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    nearest = mover;
                }
            }

            if (nearest != null)
            {
                _lastNear = Time.time;
                if (_target == 0f)
                {
                    // Free edge moves along +local z for positive angles, so open towards the far side.
                    var side = Vector3.Dot(nearest.transform.position - center, normal) >= 0f ? 1f : -1f;
                    _target = -side * openAngle;
                    SetColliders(false);
                }
            }
            else if (_target != 0f && Time.time - _lastNear > closeDelay)
            {
                _target = 0f;
            }
        }

        private void SetColliders(bool enabled)
        {
            foreach (var c in _colliders)
                if (c != null && c.enabled != enabled) c.enabled = enabled;
        }
    }
}
