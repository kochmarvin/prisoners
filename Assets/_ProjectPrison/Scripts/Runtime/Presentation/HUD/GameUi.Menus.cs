using System.Linq;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.Presentation.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectPrison.Presentation.HUD
{
    /// <summary>
    /// Menu screens: main menu over the prison slideshow (training, host, join, settings), connecting and loading
    /// screens, the Esc pause menu and the shared settings page.
    /// </summary>
    public sealed partial class GameUi
    {
        private enum MenuPage
        {
            Training,
            Host,
            Join,
            Settings,
        }

        private enum TrainingState
        {
            None,
            WaitingForLobby,
            Starting,
        }

        private static readonly string[] LoadingTips =
        {
            "Häftlinge: Mach deine Aufgaben und fall nicht auf. Wärter sehen nur, was du tust, nicht wer du bist.",
            "Wärter: Unter den Häftlingen sind echte Spieler. Achte auf Verhalten, das nicht in den Tagesplan passt.",
            "Fluchtwege brauchen Vorbereitung: Werkzeugmarken, Wartungsklappen, Schalter oder die Torsteuerung.",
            "Nachts gehört jeder in seine Zelle. Wer nachts im Flur steht, wird verdächtig.",
            "Halte Tab gedrückt für den Tagesplan, H zeigt die Hilfe.",
            "Der Hof liegt am Sportplatz, der Appell vor dem Eingang des Zellentrakts.",
        };

        private MenuPage _menuPage = MenuPage.Training;
        private bool _settingsOpen;
        private MatchPhase _lastPhase = (MatchPhase)255;
        private TrainingState _training;
        private RolePreference _trainingRole = RolePreference.Inmate;
        private float _trainingSince;
        private float _trainingNextTry;
        private float _fpsSmoothed;
        private Vector2 _settingsScroll;

        /// <summary>Called from Update: Esc outside of a round, and the training auto-start.</summary>
        private void UpdateMenus()
        {
            var session = NetSession.Instance;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && session != null && session.IsRunning)
            {
                // In a round with an own figure the player controller handles Esc (cursor lock).
                var ownFigure = player != null && player.OwnActor != null;
                if (!ownFigure)
                {
                    if (_settingsOpen) _settingsOpen = false;
                    else PauseState.Open = !PauseState.Open;
                }
            }
            UpdateTraining(session);
            if (Time.unscaledDeltaTime > 0f) _fpsSmoothed = Mathf.Lerp(_fpsSmoothed, 1f / Time.unscaledDeltaTime, 0.05f);
        }

        // ---------------------------------------------------------------- training (solo against the AI inmates)

        private void StartTraining(NetSession session, RolePreference role)
        {
            _trainingRole = role;
            session.LobbySettings.DevAllowSolo = true;
            if (!session.StartHost(_name, session.DefaultPort)) return;
            _training = TrainingState.WaitingForLobby;
            _trainingSince = Time.unscaledTime;
        }

        private void UpdateTraining(NetSession session)
        {
            if (_training == TrainingState.None) return;
            // The session needs a moment to come up after StartHost; give up only if it never does.
            if (session == null || (!session.IsRunning && Time.unscaledTime - _trainingSince > 15f))
            {
                _training = TrainingState.None;
                return;
            }
            if (!session.IsRunning || session.IsConnecting) return;
            var lobby = session.Client.Lobby;
            if (_training == TrainingState.WaitingForLobby && lobby != null && session.Client.Match.Phase == MatchPhase.Lobby)
            {
                session.RequestHostCommand(HostCommand.SetAssignmentMode, (byte)RoleAssignmentMode.Preference);
                _ready = true;
                _preference = _trainingRole;
                session.RequestLobbyUpdate(true, _trainingRole);
                _training = TrainingState.Starting;
                _trainingNextTry = Time.unscaledTime + 2.5f; // let the lobby scene finish loading first
            }
            else if (_training == TrainingState.Starting)
            {
                // Retry until the round is really loading (the first request can arrive before the lobby is settled).
                if (session.Client.Match.Phase != MatchPhase.Lobby) _training = TrainingState.None;
                else if (Time.unscaledTime >= _trainingNextTry && session.ServerMatch != null && session.ServerMatch.ValidateStart() == Domain.Lobby.LobbyStartError.None)
                {
                    session.RequestHostCommand(HostCommand.StartMatch);
                    _trainingNextTry = Time.unscaledTime + 4f;
                }
            }
        }

        // ---------------------------------------------------------------- main menu

        private void DrawMainMenu(NetSession session)
        {
            var screen = new Rect(0, 0, W, H);
            MenuBackdrop.Draw(screen, 0.15f);
            UiTheme.Gradient(new Rect(0, 0, W * 0.62f, H), new Color(0f, 0f, 0f, 0.88f), new Color(0f, 0f, 0f, 0f));
            UiTheme.Fill(new Rect(0, H - 4, W, 4), UiTheme.Accent * new Color(1f, 1f, 1f, 0.8f));

            const float left = 70f;
            GUI.Label(new Rect(left, 64, 800, 80), "PROJECT PRISON", UiTheme.Title);
            GUI.Label(new Rect(left + 4, 142, 800, 30), "Ein Gefängnis. Zwei Seiten. Ein Ausweg.", UiTheme.Subtitle);

            GUI.Label(new Rect(left, 196, 300, 22), "DEIN NAME", UiTheme.Hint);
            _name = GUI.TextField(new Rect(left, 218, 330, 34), _name ?? string.Empty, ServerLobbyNameLimit);

            var y = 280f;
            MenuEntry(new Rect(left, y, 330, 52), "Training (Solo)", MenuPage.Training);
            MenuEntry(new Rect(left, y += 58, 330, 52), "Spiel hosten", MenuPage.Host);
            MenuEntry(new Rect(left, y += 58, 330, 52), "Spiel beitreten", MenuPage.Join);
            MenuEntry(new Rect(left, y += 58, 330, 52), "Einstellungen", MenuPage.Settings);
            if (GUI.Button(new Rect(left, y += 58, 330, 52), "    Beenden", UiTheme.MenuButton)) Quit();

            var panel = new Rect(Mathf.Max(left + 380, W - 600), 120, Mathf.Min(540, W - left - 420), H - 220);
            GUI.Box(panel, GUIContent.none, UiTheme.Panel);
            GUILayout.BeginArea(new Rect(panel.x + 24, panel.y + 18, panel.width - 48, panel.height - 36));
            switch (_menuPage)
            {
                case MenuPage.Training: DrawTrainingPage(session); break;
                case MenuPage.Host: DrawHostPage(session); break;
                case MenuPage.Join: DrawJoinPage(session); break;
                case MenuPage.Settings: DrawSettingsBody(); break;
            }
            GUILayout.EndArea();

            if (!string.IsNullOrEmpty(session.LastDisconnectReason))
                GUI.Label(new Rect(left, H - 64, W - 2 * left, 24), $"<color=#FF8A7A>{session.LastDisconnectReason}</color>", UiTheme.Rich);
            GUI.Label(new Rect(W - 330, H - 30, 320, 22), session.Steam != null ? "Steam verbunden" : "Steam nicht verfügbar · LAN möglich", new GUIStyle(UiTheme.Hint) { alignment = TextAnchor.MiddleRight, wordWrap = false });
        }

        private const int ServerLobbyNameLimit = 20;

        private void MenuEntry(Rect rect, string label, MenuPage page)
        {
            var on = _menuPage == page;
            if (GUI.Toggle(rect, on, (on ? "▸  " : "    ") + label, UiTheme.MenuButton) && !on) _menuPage = page;
        }

        private void DrawTrainingPage(NetSession session)
        {
            GUILayout.Label("TRAINING", UiTheme.Header);
            GUILayout.Label("Spiele allein gegen die KI-Insassen auf der kompletten Gefängniskarte. Ideal, um die Räume, Aufgaben und Fluchtwege kennenzulernen.", UiTheme.Rich);
            GUILayout.Space(14);
            GUILayout.Label("Deine Rolle", UiTheme.Hint);
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(_trainingRole == RolePreference.Inmate, "Häftling", "Button", GUILayout.Height(38))) _trainingRole = RolePreference.Inmate;
            if (GUILayout.Toggle(_trainingRole == RolePreference.Guard, "Wärter", "Button", GUILayout.Height(38))) _trainingRole = RolePreference.Guard;
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            GUILayout.Label(_trainingRole == RolePreference.Inmate
                ? "Als Häftling folgst du dem Tagesplan, sammelst Werkzeug und suchst einen Weg nach draußen."
                : "Als Wärter überwachst du Kameras, kontrollierst den Appell und stellst Regelbrecher.", UiTheme.Hint);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Training starten", UiTheme.PrimaryButton, GUILayout.Height(54))) StartTraining(session, _trainingRole);
        }

        private void DrawHostPage(NetSession session)
        {
            GUILayout.Label("SPIEL HOSTEN", UiTheme.Header);
            GUILayout.Label("Eröffne eine Lobby für 4 bis 12 Spieler. Fehlende Insassen übernimmt die KI.", UiTheme.Hint);
            GUILayout.Space(12);
            GUILayout.Label("Über Steam", UiTheme.Hint);
            GUI.enabled = session.Steam != null;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Öffentlich hosten", GUILayout.Height(40))) session.StartSteamHost(_name, true);
            if (GUILayout.Button("Privat (nur Code)", GUILayout.Height(40))) session.StartSteamHost(_name, false);
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            GUILayout.Space(16);
            GUILayout.Label("Im lokalen Netz", UiTheme.Hint);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Port", GUILayout.Width(50));
            _port = GUILayout.TextField(_port ?? string.Empty, 5, GUILayout.Width(90));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (GUILayout.Button("LAN-Spiel hosten", GUILayout.Height(40))) session.StartHost(_name, ParsePort(session));
        }

        private void DrawJoinPage(NetSession session)
        {
            GUILayout.Label("SPIEL BEITRETEN", UiTheme.Header);
            var steam = session.Steam;
            GUILayout.Label("Mit Lobby-Code", UiTheme.Hint);
            GUILayout.BeginHorizontal();
            GUI.enabled = steam != null;
            _code = GUILayout.TextField(_code ?? string.Empty, 6, GUILayout.Width(140), GUILayout.Height(34)).ToUpperInvariant();
            if (GUILayout.Button("Beitreten", GUILayout.Height(34))) session.JoinSteamLobby(_name, 0, _code);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Öffentliche Spiele", UiTheme.Hint);
            GUILayout.FlexibleSpace();
            GUI.enabled = steam != null && !steam.IsBusy;
            if (GUILayout.Button("Aktualisieren", GUILayout.Width(120)) && steam != null) steam.RefreshLobbies();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            _lobbyScroll = GUILayout.BeginScrollView(_lobbyScroll, UiTheme.PanelLight, GUILayout.Height(150));
            if (steam == null) GUILayout.Label("Steam ist nicht verfügbar.", UiTheme.Hint);
            else if (!steam.Lobbies.Any()) GUILayout.Label(steam.IsBusy ? "Suche ..." : "Keine öffentlichen Spiele gefunden.", UiTheme.Hint);
            else
                foreach (var l in steam.Lobbies)
                    if (GUILayout.Button($"{(string.IsNullOrEmpty(l.Name) ? "Spiel" : l.Name)}   ·   {l.Members}/{l.MaxMembers}   ·   {l.Code}"))
                        session.JoinSteamLobby(_name, l.LobbyId, null);
            GUILayout.EndScrollView();
            if (steam != null && !string.IsNullOrEmpty(steam.LastError)) GUILayout.Label(steam.LastError, UiTheme.Hint);
            GUILayout.Space(10);
            GUILayout.Label("Direkt (IP-Adresse im lokalen Netz)", UiTheme.Hint);
            GUILayout.BeginHorizontal();
            _address = GUILayout.TextField(_address ?? string.Empty, 64, GUILayout.Height(34));
            _port = GUILayout.TextField(_port ?? string.Empty, 5, GUILayout.Width(70), GUILayout.Height(34));
            if (GUILayout.Button("Verbinden", GUILayout.Width(110), GUILayout.Height(34))) session.StartClient(_name, _address, ParsePort(session));
            GUILayout.EndHorizontal();
        }

        private ushort ParsePort(NetSession session)
        {
            ushort.TryParse(_port, out var port);
            return port == 0 ? session.DefaultPort : port;
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------------------------------------------------------------- settings

        private void DrawSettingsBody()
        {
            GameSettings.EnsureLoaded();
            GUILayout.Label("EINSTELLUNGEN", UiTheme.Header);
            _settingsScroll = GUILayout.BeginScrollView(_settingsScroll);

            SettingsSection("Steuerung");
            var sens = Slider("Mausempfindlichkeit", GameSettings.MouseSensitivity, GameSettings.MinSensitivity, GameSettings.MaxSensitivity, $"{GameSettings.MouseSensitivity / 0.12f:0.00}x");
            if (!Mathf.Approximately(sens, GameSettings.MouseSensitivity)) GameSettings.SetMouseSensitivity(sens);
            var invert = GUILayout.Toggle(GameSettings.InvertY, "  Maus-Y-Achse invertieren");
            if (invert != GameSettings.InvertY) GameSettings.SetInvertY(invert);

            SettingsSection("Bild");
            var fov = Slider("Sichtfeld", GameSettings.FieldOfView, GameSettings.MinFov, GameSettings.MaxFov, $"{GameSettings.FieldOfView:0}°");
            if (!Mathf.Approximately(fov, GameSettings.FieldOfView)) GameSettings.SetFieldOfView(fov);
            var names = QualitySettings.names;
            if (names.Length > 1)
            {
                GUILayout.Label("Grafikqualität", UiTheme.Hint);
                GUILayout.BeginHorizontal();
                for (var i = 0; i < names.Length; i++)
                    if (GUILayout.Toggle(QualitySettings.GetQualityLevel() == i, names[i], "Button") && QualitySettings.GetQualityLevel() != i) GameSettings.SetQuality(i);
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            var full = GUILayout.Toggle(GameSettings.Fullscreen, "  Vollbild");
            if (full != GameSettings.Fullscreen) GameSettings.SetFullscreen(full);
            GUILayout.Space(20);
            var vsync = GUILayout.Toggle(GameSettings.VSync, "  VSync");
            if (vsync != GameSettings.VSync) GameSettings.SetVSync(vsync);
            GUILayout.Space(20);
            var fps = GUILayout.Toggle(GameSettings.ShowFps, "  FPS anzeigen");
            if (fps != GameSettings.ShowFps) GameSettings.SetShowFps(fps);
            GUILayout.EndHorizontal();
            var reduced = GUILayout.Toggle(EffectSettings.Reduced, "  Reduzierte Effekte (kein Flackern, kein Blitz)");
            if (reduced != EffectSettings.Reduced) EffectSettings.Reduced = reduced;

            SettingsSection("Ton");
            var volume = Slider("Gesamtlautstärke", GameSettings.MasterVolume, 0f, 1f, $"{GameSettings.MasterVolume * 100f:0} %");
            if (!Mathf.Approximately(volume, GameSettings.MasterVolume)) GameSettings.SetMasterVolume(volume);

            SettingsSection("Oberfläche");
            GUILayout.Label("UI-Größe", UiTheme.Hint);
            GUILayout.BeginHorizontal();
            foreach (var scale in UserScales)
                if (GUILayout.Toggle(Mathf.Approximately(_userScale, scale), $"{scale * 100f:0} %", "Button") && !Mathf.Approximately(_userScale, scale)) SetUserScale(scale);
            GUILayout.EndHorizontal();

            GUILayout.Space(14);
            if (GUILayout.Button("Standardwerte wiederherstellen", GUILayout.Width(280)))
            {
                GameSettings.ResetToDefaults();
                SetUserScale(1f);
            }
            GUILayout.EndScrollView();
        }

        private static void SettingsSection(string title)
        {
            GUILayout.Space(10);
            GUILayout.Label($"<b>{title.ToUpperInvariant()}</b>", new GUIStyle(UiTheme.Rich) { fontSize = 13, normal = { textColor = UiTheme.Accent } });
        }

        private static float Slider(string label, float value, float min, float max, string shown)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(190));
            // Own track and fill so every slider looks the same; the IMGUI slider only handles the input.
            var rect = GUILayoutUtility.GetRect(100f, 26f, GUILayout.ExpandWidth(true));
            var track = new Rect(rect.x, rect.center.y - 2f, rect.width, 4f);
            UiTheme.Fill(track, new Color(1f, 1f, 1f, 0.14f));
            UiTheme.Fill(new Rect(track.x, track.y, track.width * Mathf.InverseLerp(min, max, value), track.height), UiTheme.Accent);
            var v = GUI.HorizontalSlider(rect, value, min, max, GUIStyle.none, GUI.skin.horizontalSliderThumb);
            GUILayout.Label(shown, GUILayout.Width(70));
            GUILayout.EndHorizontal();
            return v;
        }

        // ---------------------------------------------------------------- connecting, loading, pause

        private void DrawConnecting(NetSession session)
        {
            MenuBackdrop.Draw(new Rect(0, 0, W, H), 0.55f, false);
            var dots = new string('.', 1 + (int)(Time.unscaledTime * 2f) % 3);
            GUI.Label(new Rect(0, H / 2f - 40, W, 50), "Verbinde" + dots, new GUIStyle(UiTheme.Title) { fontSize = 40, alignment = TextAnchor.MiddleCenter });
            if (GUI.Button(new Rect(W / 2f - 90, H / 2f + 30, 180, 40), "Abbrechen")) session.Leave();
        }

        private void DrawLoading(NetSession session)
        {
            MenuBackdrop.Draw(new Rect(0, 0, W, H), 0.45f, true, 0);
            UiTheme.Gradient(new Rect(0, H - 260, W, 260), new Color(0f, 0f, 0f, 0.85f), new Color(0f, 0f, 0f, 0.6f));
            GUI.Label(new Rect(70, H - 230, W - 140, 60), "RUNDE WIRD GELADEN", new GUIStyle(UiTheme.Title) { fontSize = 44 });
            var tip = LoadingTips[(int)(Time.unscaledTime / 6f) % LoadingTips.Length];
            GUI.Label(new Rect(72, H - 160, Mathf.Min(900, W - 140), 60), tip, new GUIStyle(UiTheme.Rich) { fontSize = 17 });
            // Indeterminate progress bar.
            var bar = new Rect(72, H - 80, W - 144, 6);
            UiTheme.Fill(bar, new Color(1f, 1f, 1f, 0.12f));
            var t = Mathf.Repeat(Time.unscaledTime * 0.6f, 1f);
            UiTheme.Fill(new Rect(bar.x + bar.width * Mathf.Max(0f, t - 0.25f), bar.y, bar.width * Mathf.Min(0.25f, t), bar.height), UiTheme.Accent);
        }

        private void DrawPause(NetSession session)
        {
            UiTheme.Fill(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, 0.62f));
            if (_settingsOpen)
            {
                var sp = new Rect(W / 2f - 320, 70, 640, H - 140);
                GUI.Box(sp, GUIContent.none, UiTheme.Panel);
                GUILayout.BeginArea(new Rect(sp.x + 24, sp.y + 18, sp.width - 48, sp.height - 36));
                DrawSettingsBody();
                GUILayout.Space(8);
                if (GUILayout.Button("Zurück", GUILayout.Height(40))) _settingsOpen = false;
                GUILayout.EndArea();
                return;
            }

            var inRound = session.Client.Match.Phase == MatchPhase.Playing || session.Client.Match.Phase == MatchPhase.ExecutionSequence;
            var area = new Rect(W / 2f - 210, H / 2f - 250, 420, 500);
            GUI.Box(area, GUIContent.none, UiTheme.Panel);
            GUILayout.BeginArea(new Rect(area.x + 28, area.y + 22, area.width - 56, area.height - 44));
            GUILayout.Label("PAUSE", new GUIStyle(UiTheme.Title) { fontSize = 40 });
            GUILayout.Label(inRound ? "Das Spiel läuft für alle anderen weiter." : "Menü", UiTheme.Hint);
            GUILayout.Space(12);
            if (GUILayout.Button("Fortsetzen", UiTheme.PrimaryButton, GUILayout.Height(46))) ClosePause();
            if (GUILayout.Button("Einstellungen", GUILayout.Height(44))) _settingsOpen = true;
            if (inRound && GUILayout.Button("Steuerung und Hilfe", GUILayout.Height(44)))
            {
                _helpOpen = true;
                ClosePause();
            }
            if (session.IsHost && inRound)
            {
                GUILayout.Space(8);
                GUILayout.Label("Host", UiTheme.Hint);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Runde beenden", GUILayout.Height(38))) { session.RequestHostCommand(HostCommand.EndRound); ClosePause(); }
                if (GUILayout.Button("Abbrechen", GUILayout.Height(38))) { session.RequestHostCommand(HostCommand.Abort); ClosePause(); }
                GUILayout.EndHorizontal();
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(session.IsHost ? "Spiel schließen (zum Hauptmenü)" : "Spiel verlassen (zum Hauptmenü)", GUILayout.Height(40)))
            {
                PauseState.Open = false;
                session.Leave();
            }
            if (GUILayout.Button("Desktop", GUILayout.Height(36))) Quit();
            GUILayout.EndArea();
        }

        private void ClosePause()
        {
            PauseState.Open = false;
            _settingsOpen = false;
            if (player != null && player.OwnActor != null) player.SetCursorLocked(true);
        }

        private void DrawFps()
        {
            if (!GameSettings.ShowFps) return;
            GUI.Label(new Rect(W - 90, 4, 86, 20), $"{_fpsSmoothed:0} FPS", new GUIStyle(UiTheme.Hint) { alignment = TextAnchor.MiddleRight, wordWrap = false });
        }
    }
}
