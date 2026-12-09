using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Results;
using ProjectPrison.Domain.Schedule;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.Presentation.Audio;
using ProjectPrison.Presentation.Player;
using ProjectPrison.Services;
using ProjectPrison.Services.Round;
using ProjectPrison.World;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.Diagnostics
{
    /// <summary>
    /// Development automation for multi-process smoke tests. Driven by command-line arguments (or the public methods
    /// from the Editor). Bots use only the normal client API and data this client legitimately received, so the report
    /// shows what a real client can observe.
    ///
    /// Arguments: -ppHost | -ppJoin &lt;ip&gt;, -ppPort &lt;n&gt;, -ppName &lt;s&gt;, -ppPreference guard|inmate,
    /// -ppMode random|preference, -ppRoundSeconds &lt;n&gt;, -ppAutoReady, -ppBot, -ppReport &lt;file&gt;,
    /// -ppQuitAfter &lt;seconds&gt;, -ppHostCycle &lt;players&gt; &lt;rounds&gt;,
    /// -ppBotPlan escape|trespass|hunt, -ppStartLives &lt;n&gt; (host, development only),
    /// -ppRoutes all|vent,maint,gate,coop (host, development only), -ppNoEvents (host), -ppVoiceTest (synthetic tone),
    /// -ppNetSim &lt;delayMs&gt; &lt;jitterMs&gt; &lt;lossPercent&gt; (Multiplayer Tools Network Simulator)
    /// </summary>
    public sealed class AutoPilot : MonoBehaviour, LocalPlayerController.IInputOverride
    {
        [Serializable]
        public sealed class RoundObservation
        {
            public int round;
            public string role;
            public int ownActorId;
            public int actorsSpawned;
            public int actorsNotServerOwned;
            public int distinctPrefabHashes;
            /// <summary>Logic layout: root components and network behaviours. Must be 1.</summary>
            public int distinctComponentLayouts;
            /// <summary>Visual children per visible look (role + appearance). Must be 1: visuals follow only the visible look.</summary>
            public int maxVisualLayoutsPerLook;
            /// <summary>Voice frames received while playing (not spectating), as speaker=count.</summary>
            public List<string> voiceInPlay = new List<string>();
            public int playerObjects;
            public int teamEntries;
            public int teamEntriesThatAreInmateFigures;
            public int worldItems;
            public int lives;
            public string job;
            public List<int> actorIdsSample = new List<int>();
            public string personalOutcome;
            public string roundOutcome;
            public List<string> results = new List<string>();
            public float ownMoved;
            public float othersMoved;
            public int rollCallAbsent = -1;
            public int controlViews;
            public int spectateEntries;
            public int executionSequencesSeen;
        }

        [Serializable]
        public sealed class Report
        {
            public string name;
            public bool isHost;
            public string phase;
            public int roundId;
            public string role;
            public string dayPhase;
            public string connection;
            public List<string> lobby = new List<string>();
            public int connectAttempts;
            public int readyRequestsSent;
            public List<int> roundsSeen = new List<int>();
            public List<string> resultCounts = new List<string>();
            public List<RoundObservation> rounds = new List<RoundObservation>();
            public List<string> botLog = new List<string>();
            public string lastNotice;
            public int inventoryMessages;
            public int controlViews;
            public bool spectator;
            public int spectateEntries;
            public string hostStartCheck;
            public string activeRoutes;
            public string netSim;
            public int rttMs;
            public int staleVoiceFramesDropped;
            public bool netSimConnected;
            public int voiceFramesSent;
            public int voiceFramesReceived;
            public List<string> voiceSpeakers = new List<string>();
            public int hostVoiceRelayed;
            public int hostVoiceDropped;
            public int alarmsSeen;
            public int hostRejectedCommands;
            public int hostRejectedSanctions;
            public int hostDuplicateRequestsAnswered;
            public int hostInteractionsExecuted;
            public int hostRoundsCompleted;
            public string time;
        }

        [SerializeField] private LocalPlayerController player;

        private bool _host, _join, _autoReady, _bot;
        private string _address = "127.0.0.1";
        private string _name;
        private ushort _port;
        private RolePreference _preference;
        private RoleAssignmentMode? _mode;
        private int _roundSeconds;
        private int _startLives;
        private string _plan = "escape";
        private string _routes;
        private bool _noEvents;
        private bool _voiceTest;
        private bool _alarmWasActive;
        private int _alarmsSeen;
        private bool _sanctionSent;
        private int _sequencesSeen;
        private bool _inSequence;
        private string _reportPath;
        private float _quitAfter;
        private float _connectRetryUntil;
        private float _nextConnectAttempt;
        private float _nextReport;
        private float _nextReadyRequest;

        private int _cyclePlayers, _cycleRounds, _cycleRoundsDone;
        private float _resultsTimer;
        private bool _cycleActive;

        // Bot state (per round)
        private int _botRound;
        private float _roundTime;
        private Vector2 _move;
        private float _yaw;
        private bool _crouch;
        private bool _jumpQueued;
        private readonly List<Vector3> _path = new List<Vector3>();
        private Vector3 _pathGoal = new Vector3(float.NaN, 0, 0);
        private int _corner;
        private Vector3 _lastProgressPos;
        private float _lastProgressTime;
        private float _nextRequest;
        private int _checkedPhase = -1;
        private bool _forgedSanctionSent;
        private float _nextControl;
        private bool _observed;
        private RoundObservation _currentObservation;
        private Vector3 _lastOwnPos;
        private float _ownMoved, _othersMoved;
        private readonly Dictionary<ushort, Vector3> _otherPositions = new Dictionary<ushort, Vector3>();
        private readonly Report _report = new Report();
        private readonly System.Random _rng = new System.Random();

        public bool Active => _bot && NetSession.Instance != null && NetSession.Instance.Client.HasActiveBinding;
        public Vector2 Move => _move;
        public float Yaw => _yaw;
        public bool Sprint => false;
        public bool Crouch => _crouch;

        public bool ConsumeJump()
        {
            var j = _jumpQueued;
            _jumpQueued = false;
            return j;
        }

        private void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "-ppHost": _host = true; break;
                    case "-ppJoin": _join = true; if (i + 1 < args.Length) _address = args[++i]; break;
                    case "-ppPort": if (i + 1 < args.Length) ushort.TryParse(args[++i], out _port); break;
                    case "-ppName": if (i + 1 < args.Length) _name = args[++i]; break;
                    case "-ppPreference":
                        if (i + 1 < args.Length)
                        {
                            var p = args[++i].ToLowerInvariant();
                            _preference = p == "guard" ? RolePreference.Guard : p == "inmate" ? RolePreference.Inmate : RolePreference.None;
                        }
                        break;
                    case "-ppMode": if (i + 1 < args.Length) _mode = args[++i].ToLowerInvariant() == "preference" ? RoleAssignmentMode.Preference : RoleAssignmentMode.Random; break;
                    case "-ppRoundSeconds": if (i + 1 < args.Length) int.TryParse(args[++i], out _roundSeconds); break;
                    case "-ppAutoReady": _autoReady = true; break;
                    case "-ppBotPlan": if (i + 1 < args.Length) _plan = args[++i].ToLowerInvariant(); break;
                    case "-ppStartLives": if (i + 1 < args.Length) int.TryParse(args[++i], out _startLives); break;
                    case "-ppBot": _bot = true; break;
                    case "-ppRoutes": if (i + 1 < args.Length) _routes = args[++i].ToLowerInvariant(); break;
                    case "-ppNoEvents": _noEvents = true; break;
                    case "-ppVoiceTest": _voiceTest = true; break;
                    case "-ppNetSim":
                        if (i + 3 < args.Length)
                        {
                            int.TryParse(args[++i], out var delay);
                            int.TryParse(args[++i], out var jitter);
                            int.TryParse(args[++i], out var loss);
                            EnableNetworkSimulator(delay, jitter, loss);
                        }
                        break;
                    case "-ppReport": if (i + 1 < args.Length) _reportPath = args[++i]; break;
                    case "-ppQuitAfter":
                        if (i + 1 < args.Length) float.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _quitAfter);
                        break;
                    case "-ppHostCycle":
                        if (i + 2 < args.Length)
                        {
                            int.TryParse(args[++i], out var players);
                            int.TryParse(args[++i], out var rounds);
                            RunHostCycle(players, rounds);
                        }
                        break;
                }
            }
            if (_bot && player != null) player.Override = this;
        }

        private void Start()
        {
            if (string.IsNullOrEmpty(_name)) _name = (_host ? "Host" : "Bot") + "-" + _rng.Next(100, 999);
            if (_join) _connectRetryUntil = Time.realtimeSinceStartup + 60f;
        }

        /// <summary>Host automation: start when <paramref name="players"/> are ready, rematch after each result until <paramref name="rounds"/> rounds are done.</summary>
        public void RunHostCycle(int players, int rounds)
        {
            _cyclePlayers = Mathf.Max(1, players);
            _cycleRounds = Mathf.Max(1, rounds);
            _cycleRoundsDone = 0;
            _cycleActive = true;
            _autoReady = true;
        }

        public void EnableBot(bool enabled)
        {
            _bot = enabled;
            if (player != null) player.Override = enabled ? this : null;
        }

        private void Update()
        {
            var session = NetSession.Instance;
            if (session == null) return;
            var now = Time.realtimeSinceStartup;

            if (_quitAfter > 0 && now > _quitAfter)
            {
                WriteReport(session);
                UnityEngine.Application.Quit();
                return;
            }

            if (!session.IsRunning)
            {
                if (_host && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == NetSession.MainMenuScene)
                {
                    _host = false;
                    if (_roundSeconds > 0)
                    {
                        session.LobbySettings.DevAllowShortRounds = true;
                        session.LobbySettings.DevRoundDurationOverrideSeconds = _roundSeconds;
                    }
                    if (_startLives > 0 && Debug.isDebugBuild) session.LobbySettings.StartingPenaltyLives = _startLives;
                    session.StartHost(_name, _port != 0 ? _port : session.DefaultPort);
                    if (_mode.HasValue && session.ServerLobby != null) session.ServerLobby.Mode = _mode.Value;
                    if (session.ServerMatch != null && Debug.isDebugBuild)
                    {
                        if (_routes != null) session.ServerMatch.DevForcedRoutes = ParseRoutes(_routes);
                        session.ServerMatch.DevDisableEvents = _noEvents;
                    }
                }
                else if (_join && now < _connectRetryUntil && now >= _nextConnectAttempt)
                {
                    _nextConnectAttempt = now + 3f;
                    _report.connectAttempts++;
                    session.StartClient(_name, _address, _port != 0 ? _port : session.DefaultPort);
                }
            }

            if (session.IsRunning && !session.IsConnecting)
            {
                _join = false;
                TickVoiceTest(session);
                var alarm = session.Client.Match.AlarmActive;
                if (alarm && !_alarmWasActive) _alarmsSeen++;
                _alarmWasActive = alarm;
                AutoReady(session);
                HostCycle(session);
                if (_bot) TickBot(session);
            }

            if (_reportPath != null && now >= _nextReport)
            {
                _nextReport = now + 1f;
                WriteReport(session);
            }
        }

        private string _netSim;

        private void EnableNetworkSimulator(int delayMs, int jitterMs, int lossPercent)
        {
#if PP_NETSIM
            var simulator = gameObject.GetComponent<Unity.Multiplayer.Tools.NetworkSimulator.Runtime.NetworkSimulator>();
            if (simulator == null) simulator = gameObject.AddComponent<Unity.Multiplayer.Tools.NetworkSimulator.Runtime.NetworkSimulator>();
            simulator.ConnectionPreset = Unity.Multiplayer.Tools.NetworkSimulator.Runtime.NetworkSimulatorPreset.Create("AutoPilot", "", delayMs, jitterMs, 0, lossPercent);
            _netSim = $"{delayMs}ms/{jitterMs}ms/{lossPercent}%";
#else
            Debug.LogWarning("[AutoPilot] Network Simulator not available (com.unity.multiplayer.tools missing).");
#endif
        }

        private static RouteId[] ParseRoutes(string text)
        {
            if (text == "all") return new[] { RouteId.Vent, RouteId.Coop, RouteId.Maint, RouteId.Gate };
            var list = new List<RouteId>();
            foreach (var part in text.Split(','))
            {
                switch (part.Trim())
                {
                    case "vent": list.Add(RouteId.Vent); break;
                    case "coop": list.Add(RouteId.Coop); break;
                    case "maint": list.Add(RouteId.Maint); break;
                    case "gate": list.Add(RouteId.Gate); break;
                }
            }
            return list.ToArray();
        }

        /// <summary>Voice routing test: a synthetic tone for one second out of four instead of the microphone.</summary>
        private void TickVoiceTest(NetSession session)
        {
            if (_voiceSession != session)
            {
                if (_voiceSession != null) _voiceSession.VoiceReceived -= OnVoiceForReport;
                _voiceSession = session;
                session.VoiceReceived += OnVoiceForReport;
            }
            if (!_voiceTest) return;
            if (_voice == null) _voice = FindAnyObjectByType<VoiceService>();
            if (_voice == null) return;
            _voice.TestTone = true;
            _voice.TestToneActive = Mathf.Repeat(Time.realtimeSinceStartup + _rng.Next(0, 1), 4f) < 1f;
        }

        private VoiceService _voice;
        private NetSession _voiceSession;
        private readonly Dictionary<ulong, int> _voiceInPlay = new Dictionary<ulong, int>();

        private void OnVoiceForReport(ulong speaker, ushort sequence, byte[] payload)
        {
            var client = NetSession.Instance != null ? NetSession.Instance.Client : null;
            if (client == null || client.Match.Phase != MatchPhase.Playing || !client.HasActiveBinding) return;
            _voiceInPlay.TryGetValue(speaker, out var n);
            _voiceInPlay[speaker] = n + 1;
            if (_currentObservation != null) _currentObservation.voiceInPlay = _voiceInPlay.Select(kv => $"{kv.Key}={kv.Value}").ToList();
        }

        private void AutoReady(NetSession session)
        {
            if (!_autoReady || session.Client.Match.Phase != MatchPhase.Lobby || session.Client.Lobby == null) return;
            if (Time.realtimeSinceStartup < _nextReadyRequest) return;
            foreach (var m in session.Client.Lobby.Members)
            {
                if (m.IsYou && (!m.Ready || m.Preference != _preference))
                {
                    session.RequestLobbyUpdate(true, _preference);
                    _report.readyRequestsSent++;
                    _nextReadyRequest = Time.realtimeSinceStartup + 1f;
                    break;
                }
            }
        }

        private void HostCycle(NetSession session)
        {
            if (!_cycleActive || !session.IsHost) return;
            var match = session.ServerMatch;
            switch (match.Phase)
            {
                case MatchPhase.Lobby:
                    _resultsTimer = 0f;
                    if (_cycleRoundsDone >= _cycleRounds) return;
                    if (session.ServerLobby.Count >= _cyclePlayers && match.ValidateStart() == LobbyStartError.None)
                        session.RequestHostCommand(HostCommand.StartMatch);
                    break;
                case MatchPhase.Results:
                    if (_resultsTimer < 0f) break;
                    _resultsTimer += Time.deltaTime;
                    if (_resultsTimer >= 5f)
                    {
                        _resultsTimer = -1f;
                        _cycleRoundsDone++;
                        session.RequestHostCommand(HostCommand.Rematch);
                    }
                    break;
            }
        }

        // ---------------------------------------------------------------- bot

        private void TickBot(NetSession session)
        {
            var client = session.Client;
            var sequence = client.Match.Phase == MatchPhase.ExecutionSequence;
            if (sequence && !_inSequence)
            {
                _sequencesSeen++;
                if (_currentObservation != null) _currentObservation.executionSequencesSeen = _sequencesSeen;
                Log("execution sequence: " + string.Join(",", client.Match.ExecutionNumbers ?? Array.Empty<ushort>()));
            }
            _inSequence = sequence;
            if (client.Match.Phase == MatchPhase.Results && _currentObservation != null) FinalizeObservation(client);
            if (!client.HasActiveBinding || player == null || player.OwnActor == null)
            {
                _move = Vector2.zero;
                _crouch = false;
                if (client.IsSpectator && _currentObservation != null) _currentObservation.spectateEntries = client.Spectate.Count;
                return;
            }
            var actor = player.OwnActor;
            if (_botRound != client.Binding.RoundId) BeginBotRound(client, actor);

            _roundTime += Time.deltaTime;
            TrackMovement(client, actor);
            if (!_observed && _roundTime > 3f) Observe(session);
            NavMeshBaker.EnsureBaked();

            if (client.Match.Phase != MatchPhase.Playing)
            {
                _move = Vector2.zero;
                return;
            }
            if (client.MyRole == Role.Guard) TickGuard(session, actor);
            else if (_plan == "trespass") TickTrespasser(actor);
            else TickInmate(session, actor);
        }

        private void BeginBotRound(ClientState client, ActorNet actor)
        {
            _botRound = client.Binding.RoundId;
            _voiceInPlay.Clear();
            _roundTime = 0f;
            _path.Clear();
            _checkedPhase = -1;
            _forgedSanctionSent = false;
            _sanctionSent = false;
            _sequencesSeen = 0;
            _observed = false;
            _ownMoved = 0f;
            _othersMoved = 0f;
            _otherPositions.Clear();
            _lastOwnPos = actor.transform.position;
            _yaw = actor.transform.eulerAngles.y;
            _currentObservation = null;
        }

        private void Log(string text) => _report.botLog.Add($"R{_botRound} t={_roundTime:0} {text}");

        private void TickInmate(NetSession session, ActorNet actor)
        {
            var client = session.Client;
            var position = actor.transform.position;
            var anchors = SceneAnchors.Instance;
            if (anchors == null) return;
            var mask = client.Match.ActiveRoutesMask;
            bool Active(RouteId r) => (mask & (1 << (int)r)) != 0;

            if (Active(RouteId.Vent)) TickTokenRoute(session, actor, ItemKind.VentToken, InteractableKind.VentPanel, ServerMatch.DoorVentGrate, anchors.ventEntry.position, anchors.ventExit.position, true);
            else if (Active(RouteId.Maint)) TickTokenRoute(session, actor, ItemKind.MaintToken, InteractableKind.MaintStation, ServerMatch.DoorMaint, anchors.maintEntry.position, anchors.maintExit.position, false);
            else if (Active(RouteId.Gate))
            {
                // Wait near the main gate, run out during a delivery window.
                _crouch = false;
                var open = DoorNet.TryGet(ServerMatch.DoorMainGate, out var gate) && gate.IsOpen;
                if (open) MoveTo(actor, anchors.gateExit.position, 0.5f);
                else MoveTo(actor, anchors.gateEntry.position + Vector3.right * 2.5f, 1.2f);
            }
            else MoveTo(actor, new Vector3(-15f, 0f, 20f), 2f);
        }

        private void TickTokenRoute(NetSession session, ActorNet actor, ItemKind tokenKind, InteractableKind stationKind, string doorId, Vector3 entry, Vector3 exit, bool crawl)
        {
            var client = session.Client;
            var position = actor.transform.position;
            var open = DoorNet.TryGet(doorId, out var door) && door.IsOpen;
            var hasToken = client.Inventory != null && client.Inventory.Slots.Any(s => s.Kind == tokenKind);
            var beyond = position.z < entry.z - 0.6f && Mathf.Abs(position.x - entry.x) < 3.5f;
            _crouch = crawl && (beyond || Vector3.Distance(position, entry) < 2.5f);

            if (open)
            {
                var goal = beyond || Vector3.Distance(position, entry) < 0.9f ? exit : entry;
                MoveTo(actor, goal, 0.5f);
                return;
            }
            if (hasToken)
            {
                if (MoveTo(actor, entry, 0.8f))
                {
                    var station = Interactable.All.FirstOrDefault(p => p.Kind == stationKind);
                    if (station != null)
                    {
                        Face(actor, station.transform.position);
                        if (Time.realtimeSinceStartup >= _nextRequest && (RouteState)station.State == RouteState.Available)
                        {
                            _nextRequest = Time.realtimeSinceStartup + 7f;
                            session.RequestInteract(station.NetworkObjectId, Interactable.ActionPrimary);
                            Log("install token request");
                        }
                    }
                }
                return;
            }
            var token = WorldItem.All.Values.Where(w => w != null && w.Kind == tokenKind)
                .OrderBy(w => Vector3.Distance(w.transform.position, position)).FirstOrDefault();
            if (token == null)
            {
                MoveTo(actor, new Vector3(-15f, 0f, 20f), 2f);
                return;
            }
            var flat = new Vector2(token.transform.position.x - position.x, token.transform.position.z - position.z).magnitude;
            if (flat > 1.4f)
            {
                MoveTo(actor, token.transform.position, 1.2f);
                return;
            }
            Face(actor, token.transform.position);
            if (Time.realtimeSinceStartup >= _nextRequest)
            {
                _nextRequest = Time.realtimeSinceStartup + 2f;
                session.RequestInteract(token.NetworkObjectId, Interactable.ActionPrimary);
                Log("pick up token request");
            }
        }

        /// <summary>Walks into the security office (always forbidden for inmates) and waits there.</summary>
        private void TickTrespasser(ActorNet actor)
        {
            _crouch = false;
            if (MoveTo(actor, new Vector3(40f, 0f, 21f), 0.4f)) Face(actor, new Vector3(37f, 0f, 20f));
        }

        private void TickGuard(NetSession session, ActorNet actor)
        {
            var client = session.Client;
            var position = actor.transform.position;
            _crouch = false;

            if (!_forgedSanctionSent)
            {
                _forgedSanctionSent = true;
                session.RequestControl(ControlOp.Sanction, 1, 424242);
                Log("forged sanction sent");
            }

            // Leave the security office first.
            if (DoorNet.TryGet(ServerMatch.DoorSecurity, out var door) && !door.IsOpen && position.z > 17.6f && position.x > 35f && position.x < 42.5f)
            {
                var button = Interactable.All.FirstOrDefault(p => p.name == "DoorButton_Inside");
                if (button != null && MoveTo(actor, button.transform.position + button.transform.forward * 0.9f, 0.5f))
                {
                    Face(actor, button.transform.position);
                    if (Time.realtimeSinceStartup >= _nextRequest)
                    {
                        _nextRequest = Time.realtimeSinceStartup + 2f;
                        session.RequestInteract(button.NetworkObjectId, Interactable.ActionPrimary);
                        Log("open security door");
                    }
                }
                return;
            }

            if (_plan == "hunt")
            {
                // Watch the office, control whoever comes close, sanction discovered evidence once.
                if (MoveTo(actor, new Vector3(37f, 0f, 20f), 0.4f)) Face(actor, new Vector3(40f, 0f, 21f));
                var view = client.Control;
                if (view != null && !view.Closed && view.Evidence.Count > 0 && !_sanctionSent)
                {
                    _sanctionSent = true;
                    session.RequestControl(ControlOp.Sanction, view.TargetActorId, view.Evidence[0].EvidenceId);
                    Log($"sanction request #{view.PrisonerNumber} {view.Evidence[0].Type}");
                }
                if (Time.realtimeSinceStartup >= _nextControl)
                {
                    var near = ActorNet.All.Values.FirstOrDefault(a => a != null && a != actor && a.VisibleRole == Role.Inmate && Vector3.Distance(a.transform.position, actor.transform.position) < 2.4f);
                    if (near != null)
                    {
                        _nextControl = Time.realtimeSinceStartup + 4f;
                        session.RequestInteract(near.NetworkObjectId, Interactable.ActionPrimary);
                        Log($"control request #{near.PrisonerNumber}");
                    }
                }
                return;
            }

            var m = client.Match;
            var index = Array.IndexOf(DaySchedule.Order, m.DayPhase);
            if (client.RollCallPhase == index) _checkedPhase = index;
            if (DaySchedule.IsRollCall(m.DayPhase) && _checkedPhase != index && m.RoundTotalSeconds > 0)
            {
                var day = new DaySchedule(m.RoundTotalSeconds);
                var start = day.StartOf(index);
                var progress = (m.ActiveElapsedAt(session.ServerTimeNow) - start) / (day.EndOf(index) - start);
                var board = Interactable.All.FirstOrDefault(p => p.Kind == InteractableKind.RollCallBoard);
                if (board != null && MoveTo(actor, board.transform.position + board.transform.forward * 1.1f, 0.6f))
                {
                    Face(actor, board.transform.position);
                    if (progress >= 0.45 && Time.realtimeSinceStartup >= _nextRequest)
                    {
                        _nextRequest = Time.realtimeSinceStartup + 7f;
                        session.RequestInteract(board.NetworkObjectId, Interactable.ActionPrimary);
                        Log("roll call check request");
                    }
                }
                return;
            }

            // Control the nearest inmate figure from time to time (opens the private control view).
            if (Time.realtimeSinceStartup >= _nextControl)
            {
                var near = ActorNet.All.Values.FirstOrDefault(a => a != null && a != actor && a.VisibleRole == Role.Inmate && Vector3.Distance(a.transform.position, position) < 2.4f);
                if (near != null)
                {
                    _nextControl = Time.realtimeSinceStartup + 20f;
                    Face(actor, near.transform.position);
                    session.RequestInteract(near.NetworkObjectId, Interactable.ActionPrimary);
                    Log("control request");
                }
            }

            // Patrol the hall and the yard entrance.
            var patrol = new[] { new Vector3(8f, 0f, 15f), new Vector3(30f, 0f, 15f), new Vector3(-6f, 0f, 15f) };
            MoveTo(actor, patrol[(int)(_roundTime / 15f) % patrol.Length], 1.5f);
        }

        /// <summary>NavMesh path following through the normal input path. Returns true on arrival.</summary>
        private bool MoveTo(ActorNet actor, Vector3 goal, float arrive)
        {
            var position = actor.transform.position;
            var flat = new Vector3(goal.x - position.x, 0f, goal.z - position.z);
            if (flat.magnitude <= arrive)
            {
                _move = Vector2.zero;
                return true;
            }
            if (_path.Count == 0 || (_pathGoal - goal).sqrMagnitude > 0.25f)
            {
                _pathGoal = goal;
                _corner = 1;
                _lastProgressPos = position;
                _lastProgressTime = Time.realtimeSinceStartup;
                if (!NavMeshBaker.TryPath(position, goal, _path))
                {
                    _path.Clear();
                    _path.Add(position);
                    _path.Add(goal);
                }
            }
            while (_corner < _path.Count - 1 && new Vector2(_path[_corner].x - position.x, _path[_corner].z - position.z).magnitude < 0.45f) _corner++;
            var corner = _path[Mathf.Min(_corner, _path.Count - 1)];
            var to = new Vector3(corner.x - position.x, 0f, corner.z - position.z);
            if (to.sqrMagnitude > 0.001f) _yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            _move = new Vector2(0f, 1f);

            if ((position - _lastProgressPos).sqrMagnitude > 0.09f)
            {
                _lastProgressPos = position;
                _lastProgressTime = Time.realtimeSinceStartup;
            }
            else if (Time.realtimeSinceStartup - _lastProgressTime > 1.5f)
            {
                _path.Clear();
                _lastProgressTime = Time.realtimeSinceStartup;
                if (!_crouch) _jumpQueued = true;
            }
            return false;
        }

        private void Face(ActorNet actor, Vector3 target)
        {
            var d = target - actor.transform.position;
            if (new Vector2(d.x, d.z).sqrMagnitude > 0.001f) _yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            _move = Vector2.zero;
        }

        private void TrackMovement(ClientState client, ActorNet actor)
        {
            var p = actor.transform.position;
            _ownMoved += new Vector2(p.x - _lastOwnPos.x, p.z - _lastOwnPos.z).magnitude;
            _lastOwnPos = p;
            foreach (var pair in ActorNet.All)
            {
                if (pair.Key == client.Binding.ActorId || pair.Value == null) continue;
                var q = pair.Value.transform.position;
                if (_otherPositions.TryGetValue(pair.Key, out var last)) _othersMoved += new Vector2(q.x - last.x, q.z - last.z).magnitude;
                _otherPositions[pair.Key] = q;
            }
        }

        private void Observe(NetSession session)
        {
            _observed = true;
            var client = session.Client;
            var actors = ActorNet.All.Values.Where(a => a != null).ToList();
            _currentObservation = new RoundObservation
            {
                round = client.Binding.RoundId,
                role = client.MyRole.ToString(),
                ownActorId = client.Binding.ActorId,
                actorsSpawned = actors.Count,
                actorsNotServerOwned = actors.Count(a => a.NetworkObject.OwnerClientId != NetworkManager.ServerClientId),
                distinctPrefabHashes = actors.Select(a => a.NetworkObject.PrefabIdHash).Distinct().Count(),
                distinctComponentLayouts = actors.Select(a => string.Join(",", a.GetComponents<Component>().Select(c => c.GetType().Name)
                    .Concat(a.GetComponentsInChildren<NetworkBehaviour>(true).Select(c => c.GetType().Name)))).Distinct().Count(),
                maxVisualLayoutsPerLook = actors.GroupBy(a => (a.VisibleRole, a.Appearance))
                    .Select(g => g.Select(a => string.Join(",", a.GetComponentsInChildren<Component>(true).Select(c => c.GetType().Name + ":" + c.name))).Distinct().Count())
                    .DefaultIfEmpty(0).Max(),
                playerObjects = session.Network.SpawnManager.SpawnedObjectsList.Count(o => o.IsPlayerObject),
                teamEntries = client.Team.Count,
                teamEntriesThatAreInmateFigures = client.Team.Count(e => ActorNet.TryGet(e.ActorId, out var a) && a.VisibleRole == Role.Inmate),
                worldItems = WorldItem.All.Count,
                lives = client.Self.Lives,
                job = client.Self.Job.ToString(),
                actorIdsSample = actors.Select(a => (int)a.ActorId).OrderBy(x => x).Take(4).ToList(),
            };
            _report.rounds.Add(_currentObservation);
        }

        private void FinalizeObservation(ClientState client)
        {
            var o = _currentObservation;
            if (o == null || client.ResultsRound != o.round) return;
            o.personalOutcome = client.Results.FirstOrDefault(r => r.Name == _name).Outcome.ToString();
            o.roundOutcome = client.ResultsOutcome.ToString();
            o.results = client.Results.Select(r => $"{r.Name}:{r.Role}:#{r.PrisonerNumber}:{r.Outcome}").ToList();
            o.ownMoved = _ownMoved;
            o.othersMoved = _othersMoved;
            o.rollCallAbsent = client.RollCallPhase >= 0 ? client.RollCallAbsent.Count : -1;
            o.controlViews = client.ControlViewsReceived;
            _currentObservation = null;
        }

        // ---------------------------------------------------------------- report

        public Report BuildReport(NetSession session)
        {
            var client = session.Client;
            var r = _report;
            r.name = _name;
            r.isHost = session.IsHost;
            r.phase = client.Match.Phase.ToString();
            r.roundId = client.Match.RoundId;
            r.role = client.MyRole.ToString();
            r.dayPhase = client.Match.DayPhase.ToString();
            r.connection = $"running={session.IsRunning} connecting={session.IsConnecting} reason={session.LastDisconnectReason}";
            r.lobby = client.Lobby?.Members.Select(m => $"{m.Name}:{(m.Ready ? "ready" : "not-ready")}:{m.Preference}{(m.IsYou ? ":you" : "")}").ToList() ?? new List<string>();
            r.roundsSeen = new List<int>(client.RoundsSeen);
            r.resultCounts = client.ResultCounts.Select(kv => $"{kv.Key}={kv.Value}").ToList();
            r.lastNotice = client.LastNotice;
            r.inventoryMessages = client.InventoryMessagesReceived;
            r.controlViews = client.ControlViewsReceived;
            r.spectator = client.IsSpectator;
            r.spectateEntries = client.Spectate.Count;
            var match = session.ServerMatch;
            r.hostStartCheck = match != null ? $"{match.Phase}/{match.ValidateStart()}/members={session.ServerLobby?.Count}/cycle={_cycleActive}:{_cycleRoundsDone}/{_cycleRounds}" : null;
            r.hostRejectedCommands = match?.RejectedHostCommands ?? 0;
            r.hostRejectedSanctions = match?.RejectedSanctions ?? 0;
            r.hostDuplicateRequestsAnswered = match?.DuplicateRequestsAnswered ?? 0;
            r.hostInteractionsExecuted = match?.InteractionsExecuted ?? 0;
            r.hostRoundsCompleted = _cycleRoundsDone;
            r.activeRoutes = string.Join(",", Enum.GetValues(typeof(RouteId)).Cast<RouteId>().Where(x => (client.Match.ActiveRoutesMask & (1 << (int)x)) != 0));
            if (_voice == null) _voice = FindAnyObjectByType<VoiceService>();
            r.voiceFramesSent = _voice != null ? _voice.FramesSent : 0;
            r.voiceFramesReceived = client.VoiceFramesReceived;
            r.voiceSpeakers = client.VoiceFramesBySpeaker.Select(kv => $"{kv.Key}={kv.Value}").ToList();
            r.hostVoiceRelayed = match?.VoiceFramesRelayed ?? 0;
            r.hostVoiceDropped = match?.VoiceFramesDropped ?? 0;
            r.alarmsSeen = _alarmsSeen;
            r.netSim = _netSim;
            r.staleVoiceFramesDropped = client.StaleVoiceFramesDropped;
            if (session.IsRunning && !session.IsHost && session.Network != null && session.Network.NetworkConfig.NetworkTransport != null)
                r.rttMs = (int)session.Network.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId);
#if PP_NETSIM
            var sim = GetComponent<Unity.Multiplayer.Tools.NetworkSimulator.Runtime.NetworkSimulator>();
            r.netSimConnected = sim != null && sim.IsConnected;
#endif
            r.time = DateTime.Now.ToString("HH:mm:ss");
            return r;
        }

        private void WriteReport(NetSession session)
        {
            if (string.IsNullOrEmpty(_reportPath)) return;
            try
            {
                File.WriteAllText(_reportPath, JsonUtility.ToJson(BuildReport(session), true));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[AutoPilot] Report not written: {e.Message}");
            }
        }

        private void OnApplicationQuit()
        {
            if (NetSession.Instance != null) WriteReport(NetSession.Instance);
        }
    }
}
