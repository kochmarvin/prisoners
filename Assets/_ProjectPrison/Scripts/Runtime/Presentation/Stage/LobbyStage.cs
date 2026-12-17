using System.Collections.Generic;
using ProjectPrison.Infrastructure.Networking;
using UnityEngine;

namespace ProjectPrison.Presentation.Stage
{
    /// <summary>
    /// Lobby scene presentation (client side, display only): shows one character per connected player, puts the
    /// highlight effect under the local player, draws name tags and frames the group in the left part of the screen
    /// (the lobby panel sits on the right). The characters placed in the scene are slots 1..n; more players get
    /// clones in a second row. Played without a session, it shows <see cref="previewPlayers"/> dummy players.
    /// </summary>
    public sealed class LobbyStage : MonoBehaviour
    {
        private const string UiScaleKey = "pp_ui_scale";
        private const float ReferenceHeight = 800f;

        [SerializeField] private Camera stageCamera;
        [Tooltip("Characters placed in the scene, used as slots 1..n in this order. Also the templates for extra slots.")]
        [SerializeField] private Animator[] characters = new Animator[0];
        [SerializeField] private Transform localPlayerEffect;
        [SerializeField] private int maxSlots = 12;
        [Tooltip("Distance of the second row behind the first one.")]
        [SerializeField] private float rowDepth = 1.3f;

        [Header("Camera framing")]
        [Tooltip("Screen area (0..1 of the width) the group is framed into. The lobby panel covers the right side.")]
        [SerializeField, Range(0f, 1f)] private float frameLeft = 0.04f;
        [SerializeField, Range(0f, 1f)] private float frameRight = 0.6f;
        [SerializeField] private float minFov = 32f;
        [SerializeField] private float maxFov = 62f;
        [SerializeField] private float framingSpeed = 3f;

        [Header("Preview (scene played without a session)")]
        [SerializeField, Range(0, 12)] private int previewPlayers = 4;

        private sealed class Slot
        {
            public Animator Animator;
            public Transform Head;
            public bool BackRow;
            public string Member;
            public LobbyMemberView View;
        }

        private readonly List<Slot> _slots = new List<Slot>();
        private readonly Dictionary<string, Slot> _byName = new Dictionary<string, Slot>();
        private readonly List<LobbyMemberView> _members = new List<LobbyMemberView>();
        private readonly HashSet<string> _seen = new HashSet<string>();
        private Vector3 _anchorPosition;
        private Quaternion _anchorRotation;
        private float _yaw;
        private bool _framed;
        private static readonly int IdleState = Animator.StringToHash("Locomotion");
        private GUIStyle _nameStyle, _infoStyle, _tagBox, _youBorder;

        private void Awake()
        {
            if (stageCamera == null) stageCamera = Camera.main;
            if (stageCamera != null)
            {
                _anchorPosition = stageCamera.transform.position;
                _anchorRotation = stageCamera.transform.rotation;
            }
            BuildSlots();
            if (localPlayerEffect != null) localPlayerEffect.gameObject.SetActive(false);
        }

        private void BuildSlots()
        {
            var front = new List<Animator>();
            foreach (var c in characters)
                if (c != null) front.Add(c);
            if (front.Count == 0) return;

            foreach (var c in front) AddSlot(c);

            // Line direction, spacing and "behind" direction from the hand-placed front row.
            var first = front[0].transform.position;
            var last = front[front.Count - 1].transform.position;
            var center = Vector3.zero;
            var facing = Vector3.zero;
            foreach (var c in front)
            {
                center += c.transform.position;
                facing += c.transform.forward;
            }
            center /= front.Count;
            var along = last - first;
            along.y = 0f;
            var spacing = front.Count > 1 ? along.magnitude / (front.Count - 1) : 1.8f;
            along = along.sqrMagnitude > 0.0001f ? along.normalized : Vector3.right;
            var back = Vector3.ProjectOnPlane(-facing, along);
            back.y = 0f;
            back = back.sqrMagnitude > 0.0001f ? back.normalized : Vector3.Cross(along, Vector3.up);

            // Second row in the gaps of the first, centre first; then both rows grow outwards.
            var n = front.Count;
            var offsets = new List<Vector2>();
            for (var j = 0; j <= n; j++) offsets.Add(new Vector2(j - n / 2f, 1f));
            offsets.Sort((a, b) => Mathf.Abs(a.x).CompareTo(Mathf.Abs(b.x)));
            for (var k = 1; offsets.Count < maxSlots - n; k++)
            {
                var frontEdge = (n - 1) / 2f + k;
                var backEdge = n / 2f + k;
                offsets.Add(new Vector2(-frontEdge, 0f));
                offsets.Add(new Vector2(frontEdge, 0f));
                offsets.Add(new Vector2(-backEdge, 1f));
                offsets.Add(new Vector2(backEdge, 1f));
            }

            for (var i = 0; _slots.Count < maxSlots && i < offsets.Count; i++)
            {
                var template = front[_slots.Count % n];
                var position = center + along * (offsets[i].x * spacing);
                if (offsets[i].y > 0f)
                {
                    // Push the second row away along the camera ray, so from the camera it stands in the gaps
                    // of the first row instead of hiding behind it (the camera looks at the line at an angle).
                    var away = stageCamera != null ? position - _anchorPosition : back;
                    away.y = 0f;
                    away = away.sqrMagnitude > 0.0001f ? away.normalized : back;
                    position += away * rowDepth;
                }
                position.y = template.transform.position.y;
                var clone = Instantiate(template.gameObject, position, template.transform.rotation, template.transform.parent);
                clone.name = template.name + " (Slot " + (_slots.Count + 1) + ")";
                AddSlot(clone.GetComponent<Animator>(), offsets[i].y > 0f);
            }
        }

        private void AddSlot(Animator animator, bool backRow = false)
        {
            animator.gameObject.SetActive(false);
            _slots.Add(new Slot
            {
                Animator = animator,
                Head = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null,
                BackRow = backRow,
            });
        }

        private void Update()
        {
            CollectMembers();
            AssignSlots();
            UpdateEffect();
            UpdateCamera();
        }

        private void CollectMembers()
        {
            _members.Clear();
            var session = NetSession.Instance;
            if (session != null)
            {
                var lobby = session.IsRunning && session.Client != null ? session.Client.Lobby : null;
                if (lobby != null) _members.AddRange(lobby.Members);
                return;
            }

            for (var i = 0; i < previewPlayers; i++)
                _members.Add(new LobbyMemberView { Name = "Spieler " + (i + 1), IsYou = i == 0, IsHost = i == 0, Ready = i % 2 == 1 });
        }

        private void AssignSlots()
        {
            // Names are unique within a lobby, so they keep a player on the same spot while others join or leave.
            _seen.Clear();
            foreach (var m in _members) _seen.Add(m.Name);
            foreach (var slot in _slots)
            {
                if (slot.Member == null || _seen.Contains(slot.Member)) continue;
                _byName.Remove(slot.Member);
                slot.Member = null;
                slot.Animator.gameObject.SetActive(false);
            }

            foreach (var m in _members)
            {
                if (!_byName.TryGetValue(m.Name, out var slot))
                {
                    slot = _slots.Find(s => s.Member == null);
                    if (slot == null) continue;
                    slot.Member = m.Name;
                    _byName.Add(m.Name, slot);
                    slot.Animator.gameObject.SetActive(true);
                    if (slot.Animator.runtimeAnimatorController != null && slot.Animator.HasState(0, IdleState))
                        slot.Animator.Play(IdleState, 0, Random.value); // breathe out of sync
                }
                slot.View = m;
            }
        }

        private void UpdateEffect()
        {
            if (localPlayerEffect == null) return;
            Slot own = null;
            foreach (var slot in _slots)
                if (slot.Member != null && slot.View.IsYou) own = slot;

            var show = own != null;
            if (localPlayerEffect.gameObject.activeSelf != show)
            {
                localPlayerEffect.gameObject.SetActive(show);
                if (show) localPlayerEffect.position = own.Animator.transform.position;
            }
            if (show)
                localPlayerEffect.position = Vector3.Lerp(localPlayerEffect.position, own.Animator.transform.position, 1f - Mathf.Exp(-12f * Time.deltaTime));
        }

        /// <summary>Turns and zooms the camera (from its placed pose) so all shown players fit the framing area.</summary>
        private void UpdateCamera()
        {
            if (stageCamera == null) return;
            var forward = _anchorRotation * Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return;

            float minAngle = float.MaxValue, maxAngle = float.MinValue;
            foreach (var slot in _slots)
            {
                if (slot.Member == null) continue;
                var to = slot.Animator.transform.position - _anchorPosition;
                to.y = 0f;
                var distance = Mathf.Max(0.5f, to.magnitude);
                var angle = Vector3.SignedAngle(forward, to, Vector3.up);
                var padding = Mathf.Atan2(0.55f, distance) * Mathf.Rad2Deg;
                minAngle = Mathf.Min(minAngle, angle - padding);
                maxAngle = Mathf.Max(maxAngle, angle + padding);
            }
            if (minAngle > maxAngle) { minAngle = -8f; maxAngle = 8f; }

            var aspect = Mathf.Max(0.5f, stageCamera.aspect);
            var region = Mathf.Max(0.1f, frameRight - frameLeft);
            var neededHorizontal = (maxAngle - minAngle) / region;
            var vertical = Mathf.Clamp(HorizontalToVertical(neededHorizontal, aspect), minFov, maxFov);
            var horizontal = VerticalToHorizontal(vertical, aspect);
            var mid = (minAngle + maxAngle) * 0.5f;
            var targetYaw = mid - ((frameLeft + frameRight) * 0.5f - 0.5f) * horizontal;

            var t = _framed ? 1f - Mathf.Exp(-framingSpeed * Time.deltaTime) : 1f;
            _framed = true;
            _yaw = Mathf.Lerp(_yaw, targetYaw, t);
            stageCamera.fieldOfView = Mathf.Lerp(stageCamera.fieldOfView, vertical, t);
            stageCamera.transform.SetPositionAndRotation(_anchorPosition, Quaternion.AngleAxis(_yaw, Vector3.up) * _anchorRotation);
        }

        private static float HorizontalToVertical(float horizontal, float aspect) =>
            2f * Mathf.Atan(Mathf.Tan(horizontal * 0.5f * Mathf.Deg2Rad) / aspect) * Mathf.Rad2Deg;

        private static float VerticalToHorizontal(float vertical, float aspect) =>
            2f * Mathf.Atan(Mathf.Tan(vertical * 0.5f * Mathf.Deg2Rad) * aspect) * Mathf.Rad2Deg;

        // ---------------------------------------------------------------- name tags

        private void OnGUI()
        {
            if (stageCamera == null || Event.current.type != EventType.Repaint) return;
            GUI.depth = 10; // behind the lobby panel
            EnsureStyles();

            var userScale = 1f;
            try { userScale = PlayerPrefs.GetFloat(UiScaleKey, 1f); }
            catch { /* preference only */ }
            var scale = Mathf.Max(0.5f, Screen.height / ReferenceHeight * userScale);
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            // Second row first (and a bit higher), so the front row's tags stay on top and readable.
            for (var pass = 0; pass < 2; pass++)
            foreach (var slot in _slots)
            {
                if (slot.Member == null || slot.BackRow != (pass == 0)) continue;
                var lift = slot.BackRow ? 0.85f : 0.45f;
                var anchor = (slot.Head != null ? slot.Head.position : slot.Animator.transform.position + Vector3.up * 1.6f) + Vector3.up * lift;
                var screen = stageCamera.WorldToScreenPoint(anchor);
                if (screen.z <= 0f) continue;
                var x = screen.x / scale;
                var y = (Screen.height - screen.y) / scale;
                DrawTag(slot.View, x, y);
            }

            GUI.matrix = previous;
        }

        private void DrawTag(LobbyMemberView m, float x, float y)
        {
            var name = m.Name + (m.IsHost ? "  ·  HOST" : string.Empty);
            var info = m.Ready ? "<color=#7BE38B>✓ Bereit</color>" : "<color=#A9B0BA>wartet …</color>";
            if (m.IsYou) info = "<color=#FFD45C><b>DU</b></color>   " + info;

            var nameSize = _nameStyle.CalcSize(new GUIContent(name));
            var infoSize = _infoStyle.CalcSize(new GUIContent(info));
            var width = Mathf.Max(nameSize.x, infoSize.x) + 20f;
            var rect = new Rect(x - width / 2f, y - 46f, width, 44f);

            if (m.IsYou) GUI.Box(new Rect(rect.x - 2f, rect.y - 2f, rect.width + 4f, rect.height + 4f), GUIContent.none, _youBorder);
            GUI.Box(rect, GUIContent.none, _tagBox);
            GUI.Label(new Rect(rect.x, rect.y + 3f, rect.width, 22f), name, _nameStyle);
            GUI.Label(new Rect(rect.x, rect.y + 22f, rect.width, 20f), info, _infoStyle);
        }

        private void EnsureStyles()
        {
            if (_nameStyle != null) return;
            _nameStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Bold, richText = false };
            _nameStyle.normal.textColor = Color.white;
            _infoStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12, richText = true };
            _tagBox = new GUIStyle(GUI.skin.box);
            _tagBox.normal.background = SolidTexture(new Color(0.05f, 0.06f, 0.08f, 0.8f));
            _youBorder = new GUIStyle(GUI.skin.box);
            _youBorder.normal.background = SolidTexture(new Color(1f, 0.83f, 0.36f, 0.95f));
        }

        private static Texture2D SolidTexture(Color color)
        {
            var texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
