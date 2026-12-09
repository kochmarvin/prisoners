using System.Linq;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Records;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.Presentation.Audio;
using ProjectPrison.World;
using UnityEngine;

namespace ProjectPrison.Presentation.HUD
{
    /// <summary>
    /// Phase 2 HUD parts: records terminal, camera monitor, alarm and power state, team voice indicator and notice boards.
    /// Everything shown here was sent to this client; nothing reveals whether a figure is human.
    /// </summary>
    public sealed partial class GameUi
    {
        private bool _panelOpen;
        private Vector2 _recordsScroll;
        private Camera _monitorCamera;
        private RenderTexture _monitorTexture;
        private float _cameraClosedAt = -10f;
        private VoiceService _voice;

        private void DrawPhase2Hud(NetSession session)
        {
            var client = session.Client;
            var match = client.Match;

            if (match.PowerOut)
            {
                var previous = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.45f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = previous;
                GUI.Label(new Rect(0, 150, Screen.width, 26), "Stromausfall", _center);
            }
            if (match.AlarmActive)
            {
                var blink = Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f;
                var previous = GUI.contentColor;
                GUI.contentColor = blink ? new Color(1f, 0.25f, 0.2f) : Color.white;
                GUI.Label(new Rect(0, 60, Screen.width, 34), "ALARM", _huge);
                GUI.contentColor = previous;
                GUI.Label(new Rect(0, 96, Screen.width, 22), client.MyRole == Role.Guard ? "Alle Häftlinge in die Zellen" : "Zurück in deine Zelle", _center);
            }

            if (client.Self.KnockedOut) GUI.Label(new Rect(0, Screen.height / 2f - 60, Screen.width, 34), "Bewusstlos", _huge);

            DrawHintBoard(session);
            DrawVoiceIndicator();
            if (client.MyRole == Role.Guard)
            {
                DrawRecords(session);
                DrawCameraMonitor(session);
            }
            else UpdateMonitorCamera(-1, false);
        }

        private void UpdatePanelCursor()
        {
            if (player == null) return;
            if (_panelOpen) player.UiWantsCursor = true;
            else if (player.UiWantsCursor)
            {
                player.UiWantsCursor = false;
                player.SetCursorLocked(true);
            }
        }

        // ---------------------------------------------------------------- records (GRD-03)

        private void DrawRecords(NetSession session)
        {
            var client = session.Client;
            var set = client.Records;
            if (set == null || client.RecordsRound != client.Match.RoundId) return;
            _panelOpen = true;

            var area = new Rect(Screen.width / 2f - 420, 132, 840, Screen.height - 180);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("Häftlingsakten", _big);
            if (!string.IsNullOrEmpty(set.AdministrationNote)) GUILayout.Label(set.AdministrationNote, _small);
            _recordsScroll = GUILayout.BeginScrollView(_recordsScroll);
            GUILayout.BeginHorizontal();

            GUILayout.BeginVertical(GUILayout.Width(520));
            foreach (var r in set.Records.OrderBy(r => r.PrisonerNumber))
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label($"#{r.PrisonerNumber}  {r.Name}  ·  Zelle {r.DisplayedCell + 1}  ·  {JobLabel(r.DisplayedJob)}");
                GUILayout.Label($"Aufnahme {r.Admission}  ·  Entlassung {r.Release}  ·  {r.Trait}", _small);
                if (!string.IsNullOrEmpty(r.Remark)) GUILayout.Label("Bemerkung: " + r.Remark, _small);
                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();

            GUILayout.BeginVertical();
            GUILayout.Label("Belegungsliste");
            foreach (var e in set.Register.OrderBy(e => e.Cell).ThenBy(e => e.PrisonerNumber))
                GUILayout.Label($"Zelle {e.Cell + 1}  ·  #{e.PrisonerNumber}  ·  {e.Status}", _small);
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
            if (GUILayout.Button("Schließen", GUILayout.Height(28))) client.CloseRecords();
            GUILayout.EndArea();
        }

        // ---------------------------------------------------------------- camera monitor (GRD-02)

        private void DrawCameraMonitor(NetSession session)
        {
            var client = session.Client;
            var index = client.Self.CameraIndex;
            var viewing = index >= 0 && client.Self.RoundId == client.Match.RoundId && Time.unscaledTime - _cameraClosedAt > 1.5f;
            var cam = viewing ? SecurityCamera.ByIndex(index) : null;
            var offline = client.Match.PowerOut || (index >= 0 && index < 32 && (client.Match.CameraOfflineMask & (1u << index)) != 0);
            UpdateMonitorCamera(cam != null ? index : -1, !offline);
            if (cam == null) return;
            _panelOpen = true;

            var w = Mathf.Min(760f, Screen.width - 40f, (Screen.height - 220f) * 16f / 9f);
            var h = w * 9f / 16f;
            var area = new Rect(Screen.width / 2f - w / 2f, 132, w, h + 70);
            GUI.Box(area, GUIContent.none);
            var view = new Rect(area.x + 6, area.y + 30, w - 12, h);
            GUI.Label(new Rect(area.x + 10, area.y + 4, w - 20, 22), $"Kamera {index + 1}: {cam.label}");
            if (offline)
            {
                GUI.Box(view, GUIContent.none);
                GUI.Label(new Rect(view.x, view.y + view.height / 2f - 16, view.width, 32), "Kein Signal", _big);
            }
            else if (_monitorTexture != null) GUI.DrawTexture(view, _monitorTexture, ScaleMode.ScaleToFit, false);

            var y = view.yMax + 6;
            var cameras = SecurityCamera.All.Select(c => c.index).OrderBy(i => i).ToList();
            var position = Mathf.Max(0, cameras.IndexOf(index));
            if (GUI.Button(new Rect(area.x + 6, y, 120, 28), "Vorige")) session.RequestCameraView(cameras[(position + cameras.Count - 1) % cameras.Count]);
            if (GUI.Button(new Rect(area.x + 132, y, 120, 28), "Nächste")) session.RequestCameraView(cameras[(position + 1) % cameras.Count]);
            if (GUI.Button(new Rect(area.xMax - 126, y, 120, 28), "Schließen"))
            {
                session.RequestCameraView(-1);
                _cameraClosedAt = Time.unscaledTime;
                UpdateMonitorCamera(-1, false);
            }
        }

        private void UpdateMonitorCamera(int index, bool render)
        {
            var cam = index >= 0 ? SecurityCamera.ByIndex(index) : null;
            if (cam == null || !render)
            {
                if (_monitorCamera != null) _monitorCamera.enabled = false;
                return;
            }
            if (_monitorCamera == null)
            {
                _monitorTexture = new RenderTexture(960, 540, 24) { name = "SecurityMonitor" };
                var go = new GameObject("SecurityMonitorCamera");
                go.transform.SetParent(transform, false);
                _monitorCamera = go.AddComponent<Camera>();
                _monitorCamera.targetTexture = _monitorTexture;
                _monitorCamera.nearClipPlane = 0.1f;
                _monitorCamera.farClipPlane = 120f;
                _monitorCamera.depth = -10;
                go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = true;
            }
            _monitorCamera.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            _monitorCamera.fieldOfView = cam.fieldOfView;
            _monitorCamera.enabled = true;
        }

        private void OnDestroy()
        {
            if (_monitorTexture != null) _monitorTexture.Release();
        }

        // ---------------------------------------------------------------- notice boards (ESC-06)

        private void DrawHintBoard(NetSession session)
        {
            if (player == null || player.LookedAtInteractable == null || player.LookedAtInteractable.Kind != InteractableKind.HintBoard) return;
            var mask = player.LookedAtInteractable.State;
            var lines = new System.Collections.Generic.List<string>();
            if ((mask & (1 << (int)RouteId.Vent)) != 0) lines.Add("Duschraum: Lüftungsklappe wird gewartet. Werkzeugmarke blau.");
            if ((mask & (1 << (int)RouteId.Maint)) != 0) lines.Add("Werkstatt: Wartungstor zum Hinterhof nur mit roter Marke.");
            if ((mask & (1 << (int)RouteId.Gate)) != 0) lines.Add("Lieferungen: Haupttor öffnet kurz während Arbeit und Freizeit.");
            if ((mask & (1 << (int)RouteId.Coop)) != 0) lines.Add("Hoftor: Schalter in Werkstatt und Kantine prüfen.");
            if (lines.Count == 0) lines.Add("Keine Aushänge.");
            var h = 34 + lines.Count * 22;
            var area = new Rect(Screen.width / 2f - 260, Screen.height / 2f + 60, 520, h);
            GUI.Box(area, GUIContent.none);
            GUI.Label(new Rect(area.x + 10, area.y + 4, area.width - 20, 22), "Aushang");
            for (var i = 0; i < lines.Count; i++) GUI.Label(new Rect(area.x + 10, area.y + 28 + i * 22, area.width - 20, 22), lines[i], _small);
        }

        private string Phase2PointHint(Interactable p, Role role)
        {
            switch (p.Kind)
            {
                case InteractableKind.RecordsTerminal: return role == Role.Guard ? "[E] Akten ansehen" : p.DisplayName;
                case InteractableKind.CameraTerminal: return role == Role.Guard ? "[E] Kameras ansehen" : p.DisplayName;
                case InteractableKind.AlarmTerminal: return role == Role.Guard ? "[E] Alarm auslösen" : p.DisplayName;
                case InteractableKind.GateConsole:
                    if ((RouteState)p.State == RouteState.Unavailable) return p.DisplayName + " (außer Betrieb)";
                    return role == Role.Guard ? "[E] Haupttor schließen" : p.DisplayName;
                case InteractableKind.MaintStation:
                    var state = (RouteState)p.State;
                    if (state == RouteState.Unavailable) return "Wartungsstation (außer Betrieb)";
                    if (state == RouteState.TemporarilyBlocked) return "Wartungsstation (gesperrt)";
                    if (role == Role.Guard) return "[E] Wartungstor sperren";
                    return state == RouteState.Ready ? "Wartungstor (offen)" : "[E] Rote Wartungsmarke einsetzen";
                case InteractableKind.HintBoard: return p.DisplayName;
                case InteractableKind.Stash:
                    if (role != Role.Inmate) return p.DisplayName;
                    return player != null && player.ActiveSlotHasItem(NetSession.Instance.Client) ? $"[E] {p.DisplayName}: Gegenstand verstecken" : $"[E] {p.DisplayName}: durchsuchen";
                case InteractableKind.RepairPoint: return role == Role.Guard ? $"[E] {p.DisplayName} reparieren" : p.DisplayName;
                case InteractableKind.FuseBox: return role == Role.Guard ? "[E] Sicherungskasten zurücksetzen" : p.DisplayName;
                default: return null;
            }
        }

        // ---------------------------------------------------------------- voice (COM-01)

        private void DrawVoiceIndicator()
        {
            if (_voice == null) _voice = FindAnyObjectByType<VoiceService>();
            if (_voice == null) return;
            var speaking = _voice.ActiveSpeakers.Count();
            string text;
            if (_voice.Muted) text = "Funk stumm (M)";
            else if (_voice.IsTransmitting) text = _voice.MicrophoneStatus == "kein Mikrofon" ? "Kein Mikrofon gefunden" : "Funk: du sprichst";
            else if (speaking > 0) text = speaking == 1 ? "Funk: 1 Stimme" : $"Funk: {speaking} Stimmen";
            else text = "V halten: Funk · M: stumm";
            GUI.Label(new Rect(14, Screen.height - 30, 320, 22), text, _small);
        }
    }
}
