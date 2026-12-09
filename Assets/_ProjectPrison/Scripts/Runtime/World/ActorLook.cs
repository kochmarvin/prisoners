using System.Collections.Generic;
using ProjectPrison.Domain.Lobby;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectPrison.World
{
    /// <summary>
    /// Low-poly character look from the Synty POLYGON Generic character rig (ART-01). One prefab holds every body and
    /// hair variant on a shared humanoid skeleton; the appearance byte picks body, hair, beard and colours
    /// deterministically. Humans and NPCs use the exact same pool and code path (NPC-01, NET-02).
    /// Guards wear the suit body with cap and headset so the uniform is clearly recognisable.
    /// </summary>
    public sealed class ActorLook : MonoBehaviour
    {
        private static readonly int SkinColorId = Shader.PropertyToID("_Skin_Color");
        private static readonly int HairColorId = Shader.PropertyToID("_Hair_Color");

        private static readonly string[] InmateBodies = { "SM_Gen_Chr_Jumpsuit_Male_01", "SM_Gen_Chr_Jumpsuit_Female_01" };
        // Guards share one uniform (dark suit, cap, headset) so they are recognisable at a glance.
        private static readonly string[] GuardBodies = { "SM_Gen_Chr_Business_Male_01" };
        private static readonly string[] MaleHair = { "SM_Gen_Chr_Attach_Hair_01", "SM_Gen_Chr_Attach_Hair_02", "SM_Gen_Chr_Attach_Hair_03", null };
        private static readonly string[] FemaleHair = { "SM_Gen_Chr_Attach_Hair_01_alt", "SM_Gen_Chr_Attach_Hair_03", "SM_Gen_Chr_Attach_Hair_02" };

        private static readonly Color[] SkinTones =
        {
            new Color(0.98f, 0.84f, 0.71f), new Color(0.89f, 0.72f, 0.57f), new Color(0.78f, 0.57f, 0.42f),
            new Color(0.63f, 0.44f, 0.31f), new Color(0.48f, 0.33f, 0.23f), new Color(0.36f, 0.25f, 0.18f),
        };

        private static readonly Color[] HairColors =
        {
            new Color(0.1f, 0.08f, 0.06f), new Color(0.3f, 0.2f, 0.12f), new Color(0.55f, 0.38f, 0.2f),
            new Color(0.75f, 0.6f, 0.35f), new Color(0.5f, 0.5f, 0.5f), new Color(0.6f, 0.25f, 0.12f),
        };

        [SerializeField] private GameObject characterPrefab;
        [SerializeField] private GameObject guardHatPrefab;
        [SerializeField] private GameObject guardHeadsetPrefab;
        [SerializeField] private GameObject beardPrefab;
        [SerializeField] private Transform modelParent;
        [SerializeField] private float modelScale = 0.92f;

        private GameObject _model;
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private Role _appliedRole = (Role)255;
        private byte _appliedAppearance;
        private MaterialPropertyBlock _block;

        public Animator Animator { get; private set; }
        public Transform ModelRoot => _model != null ? _model.transform : null;
        public IReadOnlyList<Renderer> Renderers => _renderers;

        public void Apply(Role role, byte appearance)
        {
            if (characterPrefab == null) return;
            if (_model != null && role == _appliedRole && appearance == _appliedAppearance) return;
            _appliedRole = role;
            _appliedAppearance = appearance;
            if (_model != null) Destroy(_model);
            _renderers.Clear();

            _model = Instantiate(characterPrefab, modelParent != null ? modelParent : transform, false);
            _model.name = "Model";
            _model.transform.localPosition = Vector3.zero;
            _model.transform.localRotation = Quaternion.identity;
            _model.transform.localScale = Vector3.one * modelScale;
            foreach (var c in _model.GetComponentsInChildren<Collider>(true)) Destroy(c);
            Animator = _model.GetComponent<Animator>();
            if (Animator != null)
            {
                Animator.runtimeAnimatorController = null;
                Animator.applyRootMotion = false;
            }

            var rng = new System.Random(appearance * 7919 + (int)role * 104729);
            var guard = role == Role.Guard;
            var bodies = guard ? GuardBodies : InmateBodies;
            var bodyIndex = rng.Next(bodies.Length);
            var female = bodies[bodyIndex].Contains("Female");
            var hairPool = female ? FemaleHair : MaleHair;
            var hair = hairPool[rng.Next(hairPool.Length)];
            var beard = !female && rng.NextDouble() < 0.35;

            foreach (var smr in _model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var name = smr.gameObject.name;
                var keep = name == bodies[bodyIndex] || (hair != null && name == hair);
                smr.gameObject.SetActive(keep);
                if (keep) _renderers.Add(smr);
            }
            foreach (var mr in _model.GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.gameObject.SetActive(false); // loose props baked into the source prefab
            }

            if (Animator != null && Animator.isHuman)
            {
                var head = Animator.GetBoneTransform(HumanBodyBones.Head);
                if (guard)
                {
                    AttachToHead(guardHatPrefab, head);
                    AttachToHead(guardHeadsetPrefab, head);
                }
                if (beard) AttachToHead(beardPrefab, head);
            }

            _block ??= new MaterialPropertyBlock();
            var skin = SkinTones[rng.Next(SkinTones.Length)];
            var hairColor = HairColors[rng.Next(HairColors.Length)];
            foreach (var r in _renderers)
            {
                r.GetPropertyBlock(_block);
                _block.SetColor(SkinColorId, skin);
                _block.SetColor(HairColorId, hairColor);
                r.SetPropertyBlock(_block);
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
            }
        }

        private void AttachToHead(GameObject prefab, Transform head)
        {
            if (prefab == null || head == null) return;
            // Synty character attachments are authored relative to the head bone.
            var piece = Instantiate(prefab, head, false);
            piece.transform.localPosition = Vector3.zero;
            piece.transform.localRotation = Quaternion.identity;
            piece.transform.localScale = Vector3.one;
            foreach (var c in piece.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var r in piece.GetComponentsInChildren<Renderer>(true)) _renderers.Add(r);
        }

        public void SetShadowsOnly(bool shadowsOnly)
        {
            var mode = shadowsOnly ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            foreach (var r in _renderers) if (r) r.shadowCastingMode = mode;
        }
    }
}
