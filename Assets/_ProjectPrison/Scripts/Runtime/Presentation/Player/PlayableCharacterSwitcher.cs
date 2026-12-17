using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectPrison.Presentation.Player
{
    /// <summary>
    /// Lets the player take over any FirstPersonCharacter in the scene (offline test setup).
    /// 1..9 picks a character, Tab cycles, Esc frees the cursor, a left click captures it again.
    /// </summary>
    public sealed class PlayableCharacterSwitcher : MonoBehaviour
    {
        [SerializeField] private Camera playerCamera;
        [SerializeField] private FirstPersonCharacter[] characters = new FirstPersonCharacter[0];
        [SerializeField] private int startIndex;
        [SerializeField] private bool showHelp = true;

        private InputAction _cycle, _unlockCursor, _lockCursor;
        private InputAction[] _select;
        private int _current = -1;

        public FirstPersonCharacter Current => _current >= 0 ? characters[_current] : null;

        private void Awake()
        {
            if (playerCamera == null) playerCamera = Camera.main;

            _cycle = new InputAction("NextCharacter", InputActionType.Button, "<Keyboard>/tab");
            _cycle.AddBinding("<Gamepad>/select");
            _unlockCursor = new InputAction("UnlockCursor", InputActionType.Button, "<Keyboard>/escape");
            _lockCursor = new InputAction("LockCursor", InputActionType.Button, "<Mouse>/leftButton");
            _select = new InputAction[Mathf.Min(characters.Length, 9)];
            for (var i = 0; i < _select.Length; i++)
                _select[i] = new InputAction("Character" + (i + 1), InputActionType.Button, "<Keyboard>/" + (i + 1));
        }

        private void OnEnable()
        {
            _cycle.Enable();
            _unlockCursor.Enable();
            _lockCursor.Enable();
            foreach (var action in _select) action.Enable();
        }

        private void OnDisable()
        {
            _cycle.Disable();
            _unlockCursor.Disable();
            _lockCursor.Disable();
            foreach (var action in _select) action.Disable();
        }

        private void OnDestroy()
        {
            _cycle.Dispose();
            _unlockCursor.Dispose();
            _lockCursor.Dispose();
            foreach (var action in _select) action.Dispose();
        }

        private void Start()
        {
            if (characters.Length == 0 || playerCamera == null)
            {
                Debug.LogWarning("[PlayableCharacterSwitcher] Needs a camera and at least one FirstPersonCharacter.", this);
                enabled = false;
                return;
            }

            SwitchTo(Mathf.Clamp(startIndex, 0, characters.Length - 1));
            SetCursorLocked(true);
        }

        private void Update()
        {
            if (_unlockCursor.WasPressedThisFrame()) SetCursorLocked(false);
            else if (_lockCursor.WasPressedThisFrame() && Cursor.lockState != CursorLockMode.Locked) SetCursorLocked(true);

            if (_cycle.WasPressedThisFrame()) SwitchTo((_current + 1) % characters.Length);
            for (var i = 0; i < _select.Length; i++)
                if (_select[i].WasPressedThisFrame()) SwitchTo(i);
        }

        public void SwitchTo(int index)
        {
            if (index < 0 || index >= characters.Length || index == _current || characters[index] == null) return;
            if (Current != null) Current.Release();
            _current = index;
            Current.Possess(playerCamera);
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void OnGUI()
        {
            if (!showHelp || Current == null) return;
            var text = $"Spielst: {Current.DisplayName}   [1-{characters.Length}] / Tab wechseln\n" +
                       "WASD bewegen · Maus umsehen · Shift sprinten · Strg gehen · Leertaste springen · Esc Maus freigeben";
            GUI.Label(new Rect(12, 12, 900, 44), text);
        }
    }
}
