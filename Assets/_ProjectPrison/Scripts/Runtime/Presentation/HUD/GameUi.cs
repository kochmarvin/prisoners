using System.Linq;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Results;
using ProjectPrison.Domain.Rules;
using ProjectPrison.Domain.Schedule;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.Presentation;
using ProjectPrison.Presentation.Player;
using ProjectPrison.Services;
using ProjectPrison.Services.Round;
using ProjectPrison.World;
using ProjectPrison.Presentation.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectPrison.Presentation.HUD
{
    /// <summary>
    /// Placeholder UI (IMGUI): main menu, lobby, HUD, guard control view, schedule, spectator view, results.
    /// It only shows data this client received and sends requests; it never changes domain state (UI-01).
    /// No minimap, no suspicion or route display.
    /// </summary>
    public sealed partial class GameUi : MonoBehaviour
    {
        private const float NametagRange = 25f;
        /// <summary>Virtual screen height the layout is designed for; the whole UI scales with the window.</summary>
        private const float ReferenceHeight = 800f;
        private const string UiScaleKey = "pp_ui_scale";
        private static readonly float[] UserScales = { 0.75f, 0.9f, 1f, 1.15f, 1.3f, 1.5f };

        [SerializeField] private LocalPlayerController player;

        private string _name = "Spieler";
        private string _address = "127.0.0.1";
        private string _port;
        private bool _ready;
        private RolePreference _preference;
        private GUIStyle _center, _big, _tag, _small, _huge, _duty, _richSmall;
        private GUIStyle _panel, _panelTitle, _row, _rowYou;
        private float _uiScale = 1f;
        private float _userScale = 1f;

        /// <summary>Virtual screen size in UI units (after scaling).</summary>
        private float W => Screen.width / _uiScale;
        private float H => Screen.height / _uiScale;
        private string _code;
        private Vector2 _lobbyScroll;

        private void Start()
        {
            var session = NetSession.Instance;
            _port = (session != null ? session.DefaultPort : (ushort)7777).ToString();
            _name = "Spieler " + Random.Range(10, 99);
            try { _userScale = Mathf.Clamp(PlayerPrefs.GetFloat(UiScaleKey, 1f), UserScales[0], UserScales[UserScales.Length - 1]); }
            catch { _userScale = 1f; }
        }

        /// <summary>Converts a camera pixel position to UI units (y from the top).</summary>
        private Vector2 ToGui(Vector3 screen) => new Vector2(screen.x / _uiScale, H - screen.y / _uiScale);

        private void DrawUiScaleControl()
        {
            var rect = new Rect(W - 176, H - 34, 168, 26);
            GUI.Box(rect, GUIContent.none);
            var index = System.Array.IndexOf(UserScales, _userScale);
            if (index < 0) index = 2;
            GUI.Label(new Rect(rect.x + 8, rect.y + 4, 40, 20), "UI", _small);
            GUI.enabled = index > 0;
            if (GUI.Button(new Rect(rect.x + 34, rect.y + 3, 26, 20), "−")) SetUserScale(UserScales[index - 1]);
            GUI.enabled = true;
            GUI.Label(new Rect(rect.x + 62, rect.y + 4, 46, 20), $"{Mathf.RoundToInt(_userScale * 100)} %", _small);
            GUI.enabled = index < UserScales.Length - 1;
            if (GUI.Button(new Rect(rect.x + 112, rect.y + 3, 26, 20), "+")) SetUserScale(UserScales[index + 1]);
            GUI.enabled = true;
        }

        private void SetUserScale(float scale)
        {
            _userScale = scale;
            try { PlayerPrefs.SetFloat(UiScaleKey, scale); PlayerPrefs.Save(); }
            catch { /* preference only */ }
        }

        private void OnGUI()
        {
            var session = NetSession.Instance;
            if (session == null) return;
            UiTheme.Apply();
            EnsureStyles();
            _uiScale = Mathf.Max(0.5f, Screen.height / ReferenceHeight * _userScale);
            GUI.matrix = Matrix4x4.Scale(new Vector3(_uiScale, _uiScale, 1f));

            if (!session.IsRunning)
            {
                _ready = false;
                PauseState.Open = false;
                DrawMainMenu(session);
                DrawFps();
                return;
            }
            if (session.IsConnecting)
            {
                DrawConnecting(session);
                return;
            }

            var phase = session.Client.Match.Phase;
            if (phase != _lastPhase)
            {
                _lastPhase = phase;
                PauseState.Open = false;
                _settingsOpen = false;
            }
            switch (phase)
            {
                case MatchPhase.Lobby: DrawLobby(session); break;
                case MatchPhase.Loading: DrawLoading(session); break;
                case MatchPhase.Playing:
                    if (session.Client.IsSpectator) DrawSpectator(session);
                    else DrawHud(session);
                    break;
                case MatchPhase.ExecutionSequence: DrawExecution(session); break;
                case MatchPhase.Results: DrawResults(session); break;
            }
            DrawNotice(session);
            if (PauseState.Open) DrawPause(session);
            DrawFps();
        }

        // ---------------------------------------------------------------- lobby

        private void DrawLobby(NetSession session)
        {
            var lobby = session.Client.Lobby;
            // Right-hand panel; the lobby scene (LobbyStage) frames the player characters on the left.
            const float width = 400f;
            var area = new Rect(W - width - 28f, 28f, width, H - 56f);
            GUI.Box(area, GUIContent.none, _panel);
            GUILayout.BeginArea(new Rect(area.x + 16f, area.y + 14f, area.width - 32f, area.height - 28f));
            GUILayout.Label("LOBBY", _panelTitle);
            if (session.UsingSteam && session.Steam != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Code: <b>{session.Steam.CurrentCode ?? "..."}</b>", _richSmall);
                if (session.IsHost && GUILayout.Button("Freunde einladen", GUILayout.Width(140))) session.Steam.OpenInviteOverlay();
                GUILayout.EndHorizontal();
            }
            if (lobby == null)
            {
                GUILayout.Label("Warte auf Lobbydaten ...");
                GUILayout.EndArea();
                return;
            }

            var readyCount = lobby.Members.Count(m => m.Ready);
            GUILayout.Label($"<color=#A9B0BA>{lobby.Members.Count} Spieler  ·  {readyCount} bereit  ·  min. {lobby.MinPlayers}, max. {lobby.MaxPlayers}  ·  {ModeLabel(lobby.Mode)}</color>", _richSmall);
            GUILayout.Space(6);
            foreach (var m in lobby.Members)
            {
                GUILayout.BeginHorizontal(m.IsYou ? _rowYou : _row, GUILayout.Height(30));
                GUILayout.Label(m.Ready ? "<color=#7BE38B><b>✓</b></color>" : "<color=#6B7280>●</color>", _richSmall, GUILayout.Width(18));
                var safeName = (m.Name ?? string.Empty).Replace("<", "‹");
                var name = m.IsYou ? $"<color=#FFD45C><b>{safeName}</b></color>" : $"<b>{safeName}</b>";
                if (m.IsHost) name += "  <color=#A9B0BA>HOST</color>";
                GUILayout.Label(name, _richSmall);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"<color=#A9B0BA>{PreferenceLabel(m.Preference)}</color>", _richSmall);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(14);
            GUILayout.Label("Dein Rollenwunsch");
            GUILayout.BeginHorizontal();
            var newPreference = _preference;
            if (GUILayout.Toggle(_preference == RolePreference.None, "Egal", "Button")) newPreference = RolePreference.None;
            if (GUILayout.Toggle(_preference == RolePreference.Inmate, "Häftling", "Button")) newPreference = RolePreference.Inmate;
            if (GUILayout.Toggle(_preference == RolePreference.Guard, "Wärter", "Button")) newPreference = RolePreference.Guard;
            GUILayout.EndHorizontal();
            var newReady = GUILayout.Toggle(_ready, "Bereit", "Button", GUILayout.Height(30));
            if (newReady != _ready || newPreference != _preference)
            {
                _ready = newReady;
                _preference = newPreference;
                session.RequestLobbyUpdate(_ready, _preference);
            }

            if (session.IsHost)
            {
                GUILayout.Space(10);
                GUILayout.Label("Host");
                GUILayout.BeginHorizontal();
                if (GUILayout.Toggle(lobby.Mode == RoleAssignmentMode.Random, "Zufall", "Button")) SetMode(session, lobby, RoleAssignmentMode.Random);
                if (GUILayout.Toggle(lobby.Mode == RoleAssignmentMode.Preference, "Nach Wunsch", "Button")) SetMode(session, lobby, RoleAssignmentMode.Preference);
                GUILayout.EndHorizontal();
                if (session.LobbySettings.DevAllowShortRounds)
                {
                    GUILayout.Label("Rundenlänge (Testbuild)");
                    GUILayout.BeginHorizontal();
                    foreach (var minutes in new[] { 8, 15, 25 })
                    {
                        var seconds = minutes == 25 ? 0 : minutes * 60;
                        if (GUILayout.Toggle(session.LobbySettings.DevRoundDurationOverrideSeconds == seconds, $"{minutes} Min", "Button"))
                            session.LobbySettings.DevRoundDurationOverrideSeconds = seconds;
                    }
                    GUILayout.EndHorizontal();
                }
                var error = session.ServerMatch.ValidateStart();
                GUI.enabled = error == LobbyStartError.None;
                if (GUILayout.Button("Runde starten", UiTheme.PrimaryButton, GUILayout.Height(40))) session.RequestHostCommand(HostCommand.StartMatch);
                GUI.enabled = true;
                if (error != LobbyStartError.None) GUILayout.Label(ServerMatch.DescribeStartError(error));
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(session.IsHost ? "Lobby schließen" : "Lobby verlassen")) session.Leave();
            GUILayout.EndArea();
        }

        private static void SetMode(NetSession session, LobbySnapshot lobby, RoleAssignmentMode mode)
        {
            if (lobby.Mode != mode) session.RequestHostCommand(HostCommand.SetAssignmentMode, (byte)mode);
        }

        // ---------------------------------------------------------------- in-round HUD

        private void DrawClock(NetSession session, float x, float y)
        {
            var m = session.Client.Match;
            var now = m.ActiveElapsedAt(session.ServerTimeNow);
            var roundLeft = System.Math.Max(0, m.RoundTotalSeconds - now);
            var phaseLeft = System.Math.Max(0, m.PhaseEndActive - now);
            GUI.Label(new Rect(x, y, 290, 20), $"{DaySchedule.DisplayName(m.DayPhase)} · {Format(phaseLeft)}   <size=11>Runde {Format(roundLeft)}</size>", _richSmall);
        }

        private void DrawHud(NetSession session)
        {
            var client = session.Client;
            var self = client.Self;
            var isGuard = client.MyRole == Role.Guard;

            GUI.Box(new Rect(8, 8, 300, 80), GUIContent.none);
            DrawClock(session, 16, 11);
            if (!client.HasActiveBinding) GUI.Label(new Rect(16, 29, 284, 20), "Keine Figur", _small);
            else if (isGuard)
            {
                GUI.Label(new Rect(16, 29, 284, 20), $"Wärter · Handschellen frei: {self.CuffsFree}", _small);
                GUI.Label(new Rect(16, 46, 284, 20), self.TaskHint, _duty);
                GUI.Label(new Rect(16, 65, 284, 18), self.TransportNumber != 0 ? $"Transport: Häftling #{self.TransportNumber} → Haftzelle" : "H Hilfe · Tab Tagesplan · Esc Menü", _small);
            }
            else
            {
                var number = player != null && player.OwnActor != null ? player.OwnActor.PrisonerNumber : 0;
                GUI.Label(new Rect(16, 29, 284, 20), $"Häftling #{number} · Strafleben {self.Lives} · {JobLabel(self.Job)}", _small);
                GUI.Label(new Rect(16, 46, 284, 20), self.TaskHint, _duty);
                GUI.Label(new Rect(16, 65, 284, 18), "H Hilfe · Tab Tagesplan · Esc Menü", _small);
            }

            if (self.Custody != CustodyState.Free)
            {
                var left = Mathf.Max(0f, self.CustodySecondsLeft - (float)(Time.unscaledTimeAsDouble - client.SelfReceivedAt));
                var text = self.Custody == CustodyState.Cuffed ? "Gefesselt: du wirst abgeführt" : $"In Haft: noch {Mathf.CeilToInt(left)} s";
                GUI.Label(new Rect(0, 120, W, 30), text, _big);
            }

            DrawGuidance(session);
            if (player == null || !player.UiWantsCursor) GUI.Label(new Rect(W / 2f - 10, H / 2f - 12, 20, 24), "+", _center);
            DrawChannel(client);
            if (!isGuard) DrawInventory(client);
            DrawInteractionHint(session);
            DrawNametags(session);
            if (isGuard) DrawRollCall(client);
            _panelOpen = false;
            if (isGuard) DrawControlPanel(session);
            DrawPhase2Hud(session);
            UpdatePanelCursor();

            if (Time.unscaledTimeAsDouble - client.LastInteractResultTime < 2.5 && client.LastInteractResultTime > 0 && client.LastInteractResult.Result != InteractionResult.Accepted)
                GUI.Label(new Rect(0, H - 110, W, 24), DescribeResult(client.LastInteractResult.Result), _center);

            if (player != null && player.ScheduleHeld) DrawSchedule(session);

            // Host controls (end / abort round) live in the Esc pause menu.
        }

        private void DrawChannel(ClientState client)
        {
            var self = client.Self;
            if (self.ChannelDuration <= 0f) return;
            var left = self.ChannelSecondsLeft - (float)(Time.unscaledTimeAsDouble - client.SelfReceivedAt);
            if (left <= 0f) return;
            var progress = Mathf.Clamp01(1f - left / self.ChannelDuration);
            var rect = new Rect(W / 2f - 100, H / 2f + 50, 200, 16);
            GUI.Box(rect, GUIContent.none);
            GUI.Box(new Rect(rect.x, rect.y, rect.width * progress, rect.height), GUIContent.none);
            GUI.Label(new Rect(0, rect.y + 16, W, 20), ChannelLabel(self), _small);
        }

        private void DrawInventory(ClientState client)
        {
            var inventory = client.Inventory;
            if (inventory == null || inventory.RoundId != client.Match.RoundId) return;
            const float w = 96, h = 26;
            var x0 = W / 2f - inventory.Slots.Count * (w + 4) / 2f;
            for (var i = 0; i < inventory.Slots.Count; i++)
            {
                var slot = inventory.Slots[i];
                var rect = new Rect(x0 + i * (w + 4), H - h - 8, w, h);
                var active = player != null && player.ActiveSlot == i;
                GUI.Box(rect, GUIContent.none);
                if (active) GUI.Box(rect, GUIContent.none);
                GUI.Label(rect, $"{i + 1}  {(slot.Kind == ItemKind.None ? "–" : ItemCatalog.Name(slot.Kind))}{(active ? "  ◄" : string.Empty)}", _small);
            }
        }

        private void DrawInteractionHint(NetSession session)
        {
            if (player == null) return;
            var role = session.Client.MyRole;
            string text = null;
            if (player.LookedAtInteractable != null) text = PointHint(player.LookedAtInteractable, role);
            else if (player.LookedAtItem != null) text = role == Role.Inmate ? $"[E] Aufheben: {ItemCatalog.Name(player.LookedAtItem.Kind)}" : ItemCatalog.Name(player.LookedAtItem.Kind);
            else if (player.LookedAtActor != null)
            {
                var other = player.LookedAtActor;
                if (other.VisibleRole == Role.Guard) text = "Wärter";
                else if (role == Role.Guard) text = $"[E] Kontrolle · Häftling #{other.PrisonerNumber}" + (other.VisibleCustody == CustodyState.Cuffed ? " (gefesselt)" : string.Empty);
                else if (other.VisibleCustody == CustodyState.Cuffed) text = $"[E] Befreien · Häftling #{other.PrisonerNumber}";
                else text = $"Häftling #{other.PrisonerNumber}" + (player.ActiveSlotHasItem(session.Client) ? "  ·  [E] Geben" : string.Empty) + "  ·  [F] Stehlen";
                if (other.IsKnockedOutVisual) text += "  (bewusstlos)";
            }
            if (text != null) GUI.Label(new Rect(0, H / 2f + 24, W, 24), text, _center);
        }

        private string PointHint(Interactable p, Role role)
        {
            switch (p.Kind)
            {
                case InteractableKind.VentPanel:
                    var state = (RouteState)p.State;
                    if (role == Role.Guard) return state == RouteState.TemporarilyBlocked ? "Wartungsklappe (gesperrt)" : "[E] Wartungsklappe sperren";
                    if (state == RouteState.Unavailable) return "Wartungsklappe (verschweißt)";
                    if (state == RouteState.Ready) return "Wartungsklappe (offen)";
                    if (state == RouteState.TemporarilyBlocked) return "Wartungsklappe (gesperrt)";
                    return "[E] Wartungsklappe: blaue Wartungsmarke einsetzen";
                case InteractableKind.CoopSwitch:
                    return role == Role.Inmate ? $"[E] {p.DisplayName} betätigen" : p.DisplayName;
                case InteractableKind.SecurityConsole:
                    return role == Role.Guard ? "[E] Freigabe Sicherheitsausgang zurücksetzen" : p.DisplayName;
                case InteractableKind.DoorButton:
                    return role == Role.Guard ? "[E] Sicherheitstür öffnen/schließen" : p.DisplayName;
                case InteractableKind.RollCallBoard:
                    return role == Role.Guard ? "[E] Appell prüfen" : p.DisplayName;
                default:
                    return Phase2PointHint(p, role) ?? $"[E] {p.DisplayName}";
            }
        }

        /// <summary>INM-02: only names this client received privately, only with line of sight. Guards receive no inmate names.</summary>
        private void DrawNametags(NetSession session)
        {
            var cam = Camera.main;
            if (cam == null || session.Client.Team.Count == 0) return;
            foreach (var entry in session.Client.Team)
            {
                if (!ActorNet.TryGet(entry.ActorId, out var actor)) continue;
                var head = actor.transform.position + Vector3.up * 2.05f;
                var toHead = head - cam.transform.position;
                if (toHead.magnitude > NametagRange || Vector3.Dot(toHead, cam.transform.forward) <= 0f) continue;
                if (Physics.Linecast(cam.transform.position, head, out var hit, ~0, QueryTriggerInteraction.Ignore))
                {
                    var hitActor = hit.collider.GetComponentInParent<ActorNet>();
                    if (hitActor != actor && (player.OwnActor == null || hitActor != player.OwnActor)) continue;
                }
                var screen = ToGui(cam.WorldToScreenPoint(head));
                GUI.Label(new Rect(screen.x - 80, screen.y - 12, 160, 24), entry.DisplayName, _tag);
            }
        }

        private void DrawRollCall(ClientState client)
        {
            if (client.RollCallPhase < 0) return;
            var text = client.RollCallAbsent.Count == 0 ? "Letzter Appell: alle anwesend" : "Letzter Appell, fehlend: " + string.Join(", ", client.RollCallAbsent.Select(n => "#" + n));
            GUI.Label(new Rect(20, 128, 600, 20), text, _small);
        }

        /// <summary>UI-01 control view: found items and discovered, attributable evidence only.</summary>
        private void DrawControlPanel(NetSession session)
        {
            var client = session.Client;
            var view = client.Control;
            if (view == null || view.Closed || view.RoundId != client.Match.RoundId) return;
            _panelOpen = true;

            var area = new Rect(W - 380, 60, 370, 340);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label($"Kontrolle · Häftling #{view.PrisonerNumber}", _big);
            GUILayout.Label($"Zelle {view.Cell + 1} · Arbeit: {JobLabel(view.Job)}");
            GUILayout.Label("Zugang jetzt: " + AccessSummary(client.Match.DayPhase, view.Job), _small);
            GUILayout.Space(6);
            if (view.Evidence.Count == 0) GUILayout.Label("Keine entdeckten Verstöße.");
            foreach (var e in view.Evidence)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{ViolationCatalog.Get(e.Type).DisplayName} ({EvidenceLabel(e.Kind)})", GUILayout.Width(220));
                if (GUILayout.Button(SanctionLabel(e))) session.RequestControl(ControlOp.Sanction, view.TargetActorId, e.EvidenceId);
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(6);
            if (view.Searched) GUILayout.Label("Gefunden: " + (view.FoundItems.Count == 0 ? "nichts" : string.Join(", ", view.FoundItems.Select(ItemCatalog.Name))));
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Durchsuchen (3 s)")) session.RequestControl(ControlOp.Search, view.TargetActorId);
            if (GUILayout.Button("Schließen"))
            {
                session.RequestControl(ControlOp.Close, view.TargetActorId);
                client.CloseControl();
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawSchedule(NetSession session)
        {
            var m = session.Client.Match;
            var area = new Rect(W / 2f - 260, 80, 520, 330);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("Tagesplan", _big);
            var total = m.RoundTotalSeconds;
            var day = total > 0 ? new DaySchedule(total) : null;
            for (var i = 0; i < DaySchedule.Order.Length; i++)
            {
                var phase = DaySchedule.Order[i];
                var marker = phase == m.DayPhase ? "►" : "  ";
                var span = day != null ? $"{Format(day.StartOf(i))}–{Format(day.EndOf(i))}" : string.Empty;
                GUILayout.Label($"{marker} {DaySchedule.DisplayName(phase),-26} {span}   Erlaubt: {AllowedZones(phase)}", _small);
            }
            GUILayout.Label("Werkstatt und Küche während der Arbeitszeit nur mit passender Arbeitszuweisung. Nachts nur die eigene Zelle.", _small);
            GUILayout.EndArea();
        }

        // ---------------------------------------------------------------- spectator, execution, results

        private void DrawSpectator(NetSession session)
        {
            GUI.Box(new Rect(8, 8, 360, 48), GUIContent.none);
            DrawClock(session, 16, 11);
            var outcome = session.Client.Self.Personal == PersonalOutcome.Escaped ? "Du bist entkommen" : "Du bist ausgeschieden";
            var target = player != null && player.SpectateTarget != null ? player.SpectateName : "niemand";
            GUI.Label(new Rect(16, 30, 340, 20), $"{outcome} · Zuschauer · beobachtet: {target}", _small);
            GUI.Label(new Rect(0, H - 40, W, 20), "Linke Maustaste oder Leertaste: nächster Spieler", _small);
        }

        private void DrawExecution(NetSession session)
        {
            var t = player != null ? player.ExecutionTime : -1f;
            if (!EffectSettings.Reduced && t > 1.4f && t < 2.0f)
            {
                var previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.45f * (1f - Mathf.Abs(t - 1.7f) / 0.3f));
                GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
                GUI.color = previous;
            }
            var numbers = session.Client.Match.ExecutionNumbers ?? System.Array.Empty<ushort>();
            var who = string.Join(", ", numbers.Select(n => "#" + n));
            GUI.Label(new Rect(0, 60, W, 50), "Elektrischer Stuhl", _huge);
            GUI.Label(new Rect(0, 110, W, 30), $"Häftling {who} hat keine Strafleben mehr und scheidet aus.", _big);
            GUI.Label(new Rect(0, H - 60, W, 24), "Die Rundenzeit ist angehalten.", _center);
        }

        private void DrawResults(NetSession session)
        {
            var client = session.Client;
            var hasResults = client.ResultsRound == client.Match.RoundId;
            var (title, subtitle, color) = PersonalBanner(client, hasResults);

            // Full-screen tint in the result colour, big personal verdict, then the round table.
            MenuBackdrop.Draw(new Rect(0, 0, W, H), 0.35f, false);
            UiTheme.Fill(new Rect(0, 0, W, H), new Color(color.r * 0.2f, color.g * 0.2f, color.b * 0.2f, 0.6f));
            var bannerStyle = new GUIStyle(_huge) { fontSize = 64 };
            bannerStyle.normal.textColor = color;
            GUI.Label(new Rect(0, H * 0.12f, W, 80), title, bannerStyle);
            GUI.Label(new Rect(0, H * 0.12f + 80, W, 30), subtitle, _center);

            var area = new Rect(W / 2f - 260, H * 0.12f + 130, 520, Mathf.Min(360, H * 0.88f - 150));
            GUI.Box(area, GUIContent.none, _panel);
            GUILayout.BeginArea(new Rect(area.x + 14, area.y + 10, area.width - 28, area.height - 20));
            GUILayout.Label($"Rundenende  ·  {OutcomeLabel(client.Match.Outcome)}", _big);
            if (hasResults)
            {
                foreach (var r in client.Results)
                {
                    var who = r.Role == Role.Guard ? "Wärter" : $"Häftling #{r.PrisonerNumber}";
                    GUILayout.Label($"{r.Name}  ·  {who}  ·  {PersonalLabel(r.Outcome, r.Role)}");
                }
                if (client.ResultsEscapedNpcs > 0) GUILayout.Label($"Entkommene NPC-Häftlinge: {client.ResultsEscapedNpcs} (zählen nicht zum Ergebnis)", _small);
            }
            GUILayout.FlexibleSpace();
            if (session.IsHost)
            {
                if (GUILayout.Button("Rematch", UiTheme.PrimaryButton, GUILayout.Height(42))) session.RequestHostCommand(HostCommand.Rematch);
            }
            else GUILayout.Label("Warte auf den Host ...");
            if (GUILayout.Button("Zum Hauptmenü", GUILayout.Height(36))) session.Leave();
            GUILayout.EndArea();
        }

        private void DrawNotice(NetSession session)
        {
            var client = session.Client;
            if (string.IsNullOrEmpty(client.LastNotice) || Time.unscaledTimeAsDouble - client.LastNoticeTime > 6) return;
            GUI.Label(new Rect(0, H - 80, W, 24), client.LastNotice, _center);
        }

        // ---------------------------------------------------------------- helpers

        private void EnsureStyles()
        {
            if (_center != null) return;
            _center = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16 };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            _big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 20, fontStyle = FontStyle.Bold };
            _huge = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 36, fontStyle = FontStyle.Bold };
            _tag = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 14, fontStyle = FontStyle.Bold };
            _tag.normal.textColor = new Color(0.6f, 1f, 0.6f);
            _duty = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, clipping = TextClipping.Clip };
            _duty.normal.textColor = new Color(1f, 0.85f, 0.25f);
            _richSmall = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };

            _panel = new GUIStyle(GUI.skin.box);
            _panel.normal.background = SolidTexture(new Color(0.05f, 0.06f, 0.08f, 0.86f));
            _panelTitle = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold };
            _panelTitle.normal.textColor = new Color(1f, 0.83f, 0.36f);
            _row = new GUIStyle(GUI.skin.box) { padding = new RectOffset(8, 8, 4, 4), margin = new RectOffset(0, 0, 2, 2) };
            _row.normal.background = SolidTexture(new Color(1f, 1f, 1f, 0.05f));
            _rowYou = new GUIStyle(_row);
            _rowYou.normal.background = SolidTexture(new Color(1f, 0.83f, 0.36f, 0.16f));
        }

        private static Texture2D SolidTexture(Color color)
        {
            var texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        private static string Format(double seconds)
        {
            var s = Mathf.Max(0, Mathf.FloorToInt((float)seconds));
            return $"{s / 60:00}:{s % 60:00}";
        }

        private static string AllowedZones(DayPhase phase)
        {
            var zones = new[] { ZoneKind.CellBlock, ZoneKind.Hall, ZoneKind.Canteen, ZoneKind.Yard, ZoneKind.Workshop, ZoneKind.Showers }
                .Where(z => ZoneRuleTable.Get(phase, z) != AccessRule.Forbidden).Select(ZoneLabel);
            return string.Join(", ", zones) + (phase == DayPhase.Night ? "eigene Zelle" : string.Empty);
        }

        private static string AccessSummary(DayPhase phase, JobAssignment job)
        {
            var zones = new[] { ZoneKind.CellBlock, ZoneKind.Hall, ZoneKind.Canteen, ZoneKind.Yard, ZoneKind.Workshop, ZoneKind.Showers }
                .Where(z => AccessPolicy.IsAllowed(phase, z, -1, -2, job)).Select(ZoneLabel).ToList();
            return zones.Count == 0 ? "nur eigene Zelle" : string.Join(", ", zones);
        }

        private static string ZoneLabel(ZoneKind z)
        {
            switch (z)
            {
                case ZoneKind.CellBlock: return "Zellenblock";
                case ZoneKind.Hall: return "Korridor";
                case ZoneKind.Canteen: return "Kantine";
                case ZoneKind.Yard: return "Hof";
                case ZoneKind.Workshop: return "Werkstatt";
                case ZoneKind.Showers: return "Duschen";
                default: return z.ToString();
            }
        }

        private static string JobLabel(JobAssignment job)
        {
            switch (job)
            {
                case JobAssignment.Kitchen: return "Küche";
                case JobAssignment.Workshop: return "Werkstatt";
                case JobAssignment.Cleaning: return "Reinigung";
                default: return "keine Arbeit";
            }
        }

        private static string EvidenceLabel(EvidenceKind kind)
        {
            switch (kind)
            {
                case EvidenceKind.Observation: return "beobachtet";
                case EvidenceKind.Search: return "bei Durchsuchung gefunden";
                default: return "Appell";
            }
        }

        private static string SanctionLabel(EvidenceView e)
        {
            if (e.Consequence == ConsequenceKind.Warning && e.Lives == 0) return "Verwarnen";
            var consequence = e.Consequence == ConsequenceKind.Confiscation ? "Beschlagnahme" : e.Consequence == ConsequenceKind.Solitary ? $"Einzelhaft {e.Seconds:0} s" : e.Consequence == ConsequenceKind.Detention ? $"Haft {e.Seconds:0} s" : "Verwarnung";
            return $"Ahnden (-{e.Lives}, {consequence})";
        }

        private static string ChannelLabel(SelfStatus self)
        {
            switch (self.ChannelLabel)
            {
                case 2: return "Wartungsmarke einsetzen ...";
                case 3: return "Wartungsklappe sperren ...";
                case 4: return "Schalter betätigen ...";
                case 5: return "Freigabe zurücksetzen ...";
                case 6: return "Appell prüfen ...";
                case 7: return "Befreien ...";
                case 8: return "Durchsuchen ...";
                case 9: return "Wartungsmarke einsetzen ...";
                case 10: return "Wartungstor sperren ...";
                case 11: return "Stehlen ...";
                case 12: return "Reparieren ...";
                default: return TaskLabel(self.ChannelTask) + " ...";
            }
        }

        private static string TaskLabel(TaskKind task)
        {
            switch (task)
            {
                case TaskKind.MakeBed: return "Bett machen";
                case TaskKind.GetFood: return "Essen abholen";
                case TaskKind.Kitchen: return "Küchendienst";
                case TaskKind.Workbench: return "Werkstattarbeit";
                case TaskKind.Clean: return "Reinigen";
                case TaskKind.FacilityCheck: return "Anlage prüfen";
                default: return "Aufgabe";
            }
        }

        private static string ModeLabel(RoleAssignmentMode mode) => mode == RoleAssignmentMode.Preference ? "Nach Wunsch" : "Zufall";

        private static string PreferenceLabel(RolePreference p)
        {
            switch (p)
            {
                case RolePreference.Inmate: return "Häftling";
                case RolePreference.Guard: return "Wärter";
                default: return "egal";
            }
        }

        /// <summary>Win / lose verdict for this player: guards win with the guards, inmates win by escaping or with an inmate win.</summary>
        private static (string title, string subtitle, Color color) PersonalBanner(ClientState client, bool hasResults)
        {
            var win = new Color(0.45f, 1f, 0.5f);
            var lose = new Color(1f, 0.35f, 0.3f);
            var neutral = new Color(1f, 0.85f, 0.35f);
            var outcome = client.Match.Outcome;
            if (outcome == RoundOutcome.Aborted) return ("ABGEBROCHEN", "Die Runde wurde abgebrochen.", neutral);

            var role = client.Binding.Role;
            var ownName = client.Lobby?.Members.FirstOrDefault(m => m.IsYou).Name;
            var own = hasResults ? client.Results.FirstOrDefault(r => r.Name == ownName) : default;
            if (own.Name != null) role = own.Role;

            if (role == Role.Guard)
            {
                if (outcome == RoundOutcome.GuardWin) return ("GEWONNEN", "Die Wärter haben das Gefängnis unter Kontrolle gehalten.", win);
                if (outcome == RoundOutcome.InmateWin) return ("VERLOREN", "Zu viele Häftlinge sind entkommen.", lose);
                return ("UNENTSCHIEDEN", "Keine Seite hat sich durchgesetzt.", neutral);
            }
            if (own.Outcome == PersonalOutcome.Escaped) return ("ENTKOMMEN", "Du hast es nach draußen geschafft.", win);
            if (outcome == RoundOutcome.InmateWin) return ("GEWONNEN", "Die Häftlinge haben gewonnen.", win);
            if (own.Outcome == PersonalOutcome.Eliminated) return ("VERLOREN", "Du wurdest hingerichtet.", lose);
            if (outcome == RoundOutcome.GuardWin) return ("VERLOREN", "Die Wärter haben gewonnen.", lose);
            return ("UNENTSCHIEDEN", "Keine Seite hat sich durchgesetzt.", neutral);
        }

        private static string OutcomeLabel(RoundOutcome outcome)
        {
            switch (outcome)
            {
                case RoundOutcome.GuardWin: return "Wärtersieg";
                case RoundOutcome.Draw: return "Unentschieden";
                case RoundOutcome.InmateWin: return "Häftlingssieg";
                case RoundOutcome.Aborted: return "Abgebrochen";
                default: return string.Empty;
            }
        }

        private static string PersonalLabel(PersonalOutcome outcome, Role role)
        {
            if (role == Role.Guard) return outcome == PersonalOutcome.Disconnected ? "Verbindung verloren" : "im Dienst";
            switch (outcome)
            {
                case PersonalOutcome.Escaped: return "entkommen";
                case PersonalOutcome.Eliminated: return "ausgeschieden";
                case PersonalOutcome.Disconnected: return "Verbindung verloren";
                default: return "nicht entkommen";
            }
        }

        public static string DescribeResult(InteractionResult result)
        {
            switch (result)
            {
                case InteractionResult.Accepted: return "OK";
                case InteractionResult.RoleNotPermitted: return "Dafür hast du keine Berechtigung.";
                case InteractionResult.OutOfRange: return "Zu weit weg.";
                case InteractionResult.NoLineOfSight: return "Kein freier Zugriff.";
                case InteractionResult.OnCooldown: return "Gerade erst benutzt.";
                case InteractionResult.NotNow: return "Gerade nicht möglich.";
                case InteractionResult.NoFreeSlot: return "Inventar voll.";
                case InteractionResult.MissingItem: return "Dafür fehlt dir etwas.";
                case InteractionResult.WrongAssignment: return "Das ist nicht deine Aufgabe.";
                case InteractionResult.Busy: return "Wird gerade benutzt.";
                case InteractionResult.RouteBlocked: return "Gesperrt.";
                case InteractionResult.AlreadyDone: return "Schon erledigt.";
                case InteractionResult.Restrained: return "Du bist gefesselt.";
                default: return $"Abgelehnt ({result})";
            }
        }
    }
}
