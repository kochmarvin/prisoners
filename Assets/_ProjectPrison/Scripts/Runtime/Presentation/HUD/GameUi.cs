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
using UnityEngine;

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

        [SerializeField] private LocalPlayerController player;

        private string _name = "Spieler";
        private string _address = "127.0.0.1";
        private string _port;
        private bool _ready;
        private RolePreference _preference;
        private GUIStyle _center, _big, _tag, _small, _huge;
        private string _code;
        private Vector2 _lobbyScroll;

        private void Start()
        {
            var session = NetSession.Instance;
            _port = (session != null ? session.DefaultPort : (ushort)7777).ToString();
            _name = "Spieler " + Random.Range(10, 99);
        }

        private void OnGUI()
        {
            var session = NetSession.Instance;
            if (session == null) return;
            EnsureStyles();

            if (!session.IsRunning)
            {
                _ready = false;
                DrawMainMenu(session);
                return;
            }
            if (session.IsConnecting)
            {
                GUI.Label(new Rect(0, Screen.height / 2f - 20, Screen.width, 40), "Verbinde ...", _big);
                if (GUI.Button(new Rect(Screen.width / 2f - 60, Screen.height / 2f + 30, 120, 30), "Abbrechen")) session.Leave();
                return;
            }

            switch (session.Client.Match.Phase)
            {
                case MatchPhase.Lobby: DrawLobby(session); break;
                case MatchPhase.Loading: GUI.Label(new Rect(0, Screen.height / 2f - 20, Screen.width, 40), "Runde wird geladen ...", _big); break;
                case MatchPhase.Playing:
                    if (session.Client.IsSpectator) DrawSpectator(session);
                    else DrawHud(session);
                    break;
                case MatchPhase.ExecutionSequence: DrawExecution(session); break;
                case MatchPhase.Results: DrawResults(session); break;
            }
            DrawNotice(session);
        }

        // ---------------------------------------------------------------- menu and lobby

        private void DrawMainMenu(NetSession session)
        {
            var area = new Rect(Screen.width / 2f - 360, Screen.height / 2f - 190, 720, 380);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("Project Prison", _big);
            GUILayout.Label("Name");
            _name = GUILayout.TextField(_name, 20);
            GUILayout.BeginHorizontal();

            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(330));
            GUILayout.Label("Steam");
            var steam = session.Steam;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Öffentlich hosten", GUILayout.Height(30))) session.StartSteamHost(_name, true);
            if (GUILayout.Button("Privat hosten", GUILayout.Height(30))) session.StartSteamHost(_name, false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Code", GUILayout.Width(40));
            _code = GUILayout.TextField(_code ?? string.Empty, 6).ToUpperInvariant();
            if (GUILayout.Button("Beitreten", GUILayout.Width(90))) session.JoinSteamLobby(_name, 0, _code);
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Öffentliche Spiele suchen") && steam != null) steam.RefreshLobbies();
            if (steam != null)
            {
                _lobbyScroll = GUILayout.BeginScrollView(_lobbyScroll, GUILayout.Height(110));
                foreach (var l in steam.Lobbies)
                    if (GUILayout.Button($"{(string.IsNullOrEmpty(l.Name) ? "Spiel" : l.Name)}  ·  {l.Members}/{l.MaxMembers}  ·  {l.Code}")) session.JoinSteamLobby(_name, l.LobbyId, null);
                GUILayout.EndScrollView();
                if (steam.IsBusy) GUILayout.Label("Steam ...", _small);
                if (!string.IsNullOrEmpty(steam.LastError)) GUILayout.Label(steam.LastError, _small);
            }
            GUILayout.EndVertical();

            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("Direkt (lokales Netz)");
            GUILayout.Label("Adresse (nur für Beitreten)", _small);
            _address = GUILayout.TextField(_address, 64);
            GUILayout.Label("Port", _small);
            _port = GUILayout.TextField(_port, 5);
            ushort.TryParse(_port, out var port);
            if (port == 0) port = session.DefaultPort;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Hosten", GUILayout.Height(30))) session.StartHost(_name, port);
            if (GUILayout.Button("Beitreten", GUILayout.Height(30))) session.StartClient(_name, _address, port);
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            var reduced = GUILayout.Toggle(EffectSettings.Reduced, " Reduzierte Effekte (kein Flackern, kein Blitz)");
            if (reduced != EffectSettings.Reduced) EffectSettings.Reduced = reduced;
            if (!string.IsNullOrEmpty(session.LastDisconnectReason)) GUILayout.Label(session.LastDisconnectReason);
            GUILayout.EndArea();
        }

        private void DrawLobby(NetSession session)
        {
            var lobby = session.Client.Lobby;
            var area = new Rect(Screen.width / 2f - 230, 40, 460, Screen.height - 80);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("Lobby", _big);
            if (session.UsingSteam && session.Steam != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Steam-Lobby · Code: {session.Steam.CurrentCode ?? "..."}");
                if (session.IsHost && GUILayout.Button("Freunde einladen", GUILayout.Width(150))) session.Steam.OpenInviteOverlay();
                GUILayout.EndHorizontal();
            }
            if (lobby == null)
            {
                GUILayout.Label("Warte auf Lobbydaten ...");
                GUILayout.EndArea();
                return;
            }

            GUILayout.Label($"Spieler: {lobby.Members.Count} (min. {lobby.MinPlayers}, max. {lobby.MaxPlayers})   Rollenmodus: {ModeLabel(lobby.Mode)}");
            foreach (var m in lobby.Members)
            {
                var flags = (m.IsHost ? " [Host]" : string.Empty) + (m.IsYou ? " (du)" : string.Empty);
                GUILayout.Label($"{(m.Ready ? "✓" : "–")}  {m.Name}{flags}   Wunsch: {PreferenceLabel(m.Preference)}");
            }

            GUILayout.Space(10);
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
                var error = session.ServerMatch.ValidateStart();
                GUI.enabled = error == LobbyStartError.None;
                if (GUILayout.Button("Runde starten", GUILayout.Height(32))) session.RequestHostCommand(HostCommand.StartMatch);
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
            GUI.Label(new Rect(x, y, 300, 20), $"{DaySchedule.DisplayName(m.DayPhase)}  ·  noch {Format(phaseLeft)}");
            GUI.Label(new Rect(x, y + 18, 300, 20), $"Runde {m.RoundId}  ·  Restzeit {Format(roundLeft)}", _small);
        }

        private void DrawHud(NetSession session)
        {
            var client = session.Client;
            var self = client.Self;
            var isGuard = client.MyRole == Role.Guard;

            GUI.Box(new Rect(10, 10, 320, isGuard ? 112 : 96), GUIContent.none);
            DrawClock(session, 20, 14);
            if (!client.HasActiveBinding) GUI.Label(new Rect(20, 52, 300, 20), "Keine Figur");
            else if (isGuard)
            {
                GUI.Label(new Rect(20, 52, 300, 20), $"Wärter  ·  Handschellen frei: {self.CuffsFree}");
                GUI.Label(new Rect(20, 70, 300, 20), "Aufgabe: " + self.TaskHint);
                GUI.Label(new Rect(20, 88, 300, 20), self.TransportNumber != 0 ? $"Transport: Häftling #{self.TransportNumber} → Haftzelle" : "Esc: Maus · Tab: Tagesplan", _small);
            }
            else
            {
                var number = player != null && player.OwnActor != null ? player.OwnActor.PrisonerNumber : 0;
                GUI.Label(new Rect(20, 52, 300, 20), $"Häftling #{number}  ·  Strafleben: {self.Lives}  ·  {JobLabel(self.Job)}");
                GUI.Label(new Rect(20, 70, 300, 20), "Pflicht: " + self.TaskHint);
            }

            if (self.Custody != CustodyState.Free)
            {
                var left = Mathf.Max(0f, self.CustodySecondsLeft - (float)(Time.unscaledTimeAsDouble - client.SelfReceivedAt));
                var text = self.Custody == CustodyState.Cuffed ? "Gefesselt: du wirst abgeführt" : $"In Haft: noch {Mathf.CeilToInt(left)} s";
                GUI.Label(new Rect(0, 120, Screen.width, 30), text, _big);
            }

            if (player == null || !player.UiWantsCursor) GUI.Label(new Rect(Screen.width / 2f - 10, Screen.height / 2f - 12, 20, 24), "+", _center);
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
                GUI.Label(new Rect(0, Screen.height - 110, Screen.width, 24), DescribeResult(client.LastInteractResult.Result), _center);

            if (player != null && player.ScheduleHeld) DrawSchedule(session);

            if (session.IsHost && player != null && !player.CursorLocked && !_panelOpen)
            {
                var area = new Rect(Screen.width - 210, 10, 200, 90);
                GUILayout.BeginArea(area, GUI.skin.box);
                GUILayout.Label("Host");
                if (GUILayout.Button("Runde beenden")) session.RequestHostCommand(HostCommand.EndRound);
                if (GUILayout.Button("Abbrechen")) session.RequestHostCommand(HostCommand.Abort);
                GUILayout.EndArea();
            }
        }

        private void DrawChannel(ClientState client)
        {
            var self = client.Self;
            if (self.ChannelDuration <= 0f) return;
            var left = self.ChannelSecondsLeft - (float)(Time.unscaledTimeAsDouble - client.SelfReceivedAt);
            if (left <= 0f) return;
            var progress = Mathf.Clamp01(1f - left / self.ChannelDuration);
            var rect = new Rect(Screen.width / 2f - 100, Screen.height / 2f + 50, 200, 16);
            GUI.Box(rect, GUIContent.none);
            GUI.Box(new Rect(rect.x, rect.y, rect.width * progress, rect.height), GUIContent.none);
            GUI.Label(new Rect(0, rect.y + 16, Screen.width, 20), ChannelLabel(self), _small);
        }

        private void DrawInventory(ClientState client)
        {
            var inventory = client.Inventory;
            if (inventory == null || inventory.RoundId != client.Match.RoundId) return;
            const float w = 110, h = 34;
            var x0 = Screen.width / 2f - inventory.Slots.Count * (w + 4) / 2f;
            for (var i = 0; i < inventory.Slots.Count; i++)
            {
                var slot = inventory.Slots[i];
                var rect = new Rect(x0 + i * (w + 4), Screen.height - h - 10, w, h);
                var active = player != null && player.ActiveSlot == i;
                GUI.Box(rect, GUIContent.none);
                if (active) GUI.Box(rect, GUIContent.none);
                GUI.Label(rect, $"{i + 1}  {(slot.Kind == ItemKind.None ? "–" : ItemCatalog.Name(slot.Kind))}{(active ? "  ◄" : string.Empty)}", _small);
            }
            GUI.Label(new Rect(0, Screen.height - h - 30, Screen.width, 20), "1–5 Slot wählen · G ablegen", _small);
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
            if (text != null) GUI.Label(new Rect(0, Screen.height / 2f + 24, Screen.width, 24), text, _center);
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
                var screen = cam.WorldToScreenPoint(head);
                GUI.Label(new Rect(screen.x - 80, Screen.height - screen.y - 12, 160, 24), entry.DisplayName, _tag);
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

            var area = new Rect(Screen.width - 380, 60, 370, 340);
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
            var area = new Rect(Screen.width / 2f - 260, 80, 520, 330);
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
            GUI.Box(new Rect(10, 10, 360, 64), GUIContent.none);
            DrawClock(session, 20, 14);
            var outcome = session.Client.Self.Personal == PersonalOutcome.Escaped ? "Du bist entkommen" : "Du bist ausgeschieden";
            var target = player != null && player.SpectateTarget != null ? player.SpectateName : "niemand";
            GUI.Label(new Rect(20, 52, 340, 20), $"{outcome} · Zuschauer · beobachtet: {target}", _small);
            GUI.Label(new Rect(0, Screen.height - 40, Screen.width, 20), "Linke Maustaste oder Leertaste: nächster Spieler", _small);
        }

        private void DrawExecution(NetSession session)
        {
            var t = player != null ? player.ExecutionTime : -1f;
            if (!EffectSettings.Reduced && t > 1.4f && t < 2.0f)
            {
                var previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.45f * (1f - Mathf.Abs(t - 1.7f) / 0.3f));
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = previous;
            }
            var numbers = session.Client.Match.ExecutionNumbers ?? System.Array.Empty<ushort>();
            var who = string.Join(", ", numbers.Select(n => "#" + n));
            GUI.Label(new Rect(0, 60, Screen.width, 50), "Elektrischer Stuhl", _huge);
            GUI.Label(new Rect(0, 110, Screen.width, 30), $"Häftling {who} hat keine Strafleben mehr und scheidet aus.", _big);
            GUI.Label(new Rect(0, Screen.height - 60, Screen.width, 24), "Die Rundenzeit ist angehalten.", _center);
        }

        private void DrawResults(NetSession session)
        {
            var client = session.Client;
            var area = new Rect(Screen.width / 2f - 240, Screen.height / 2f - 170, 480, 340);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("Rundenende", _big);
            GUILayout.Label(OutcomeLabel(client.Match.Outcome), _center);
            if (client.ResultsRound == client.Match.RoundId)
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
                if (GUILayout.Button("Rematch", GUILayout.Height(32))) session.RequestHostCommand(HostCommand.Rematch);
            }
            else GUILayout.Label("Warte auf den Host ...");
            if (GUILayout.Button("Verlassen")) session.Leave();
            GUILayout.EndArea();
        }

        private void DrawNotice(NetSession session)
        {
            var client = session.Client;
            if (string.IsNullOrEmpty(client.LastNotice) || Time.unscaledTimeAsDouble - client.LastNoticeTime > 6) return;
            GUI.Label(new Rect(0, Screen.height - 80, Screen.width, 24), client.LastNotice, _center);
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
