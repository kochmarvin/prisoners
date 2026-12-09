using System;
using System.Collections.Generic;
using System.Linq;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Config;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Networking;
using ProjectPrison.Domain.Results;
using ProjectPrison.Domain.Rules;
using ProjectPrison.Domain.Schedule;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.Services.Lobby;
using ProjectPrison.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectPrison.Services.Round
{
    /// <summary>
    /// MatchAuthority (TEC-02), host only. This file: lifecycle, cast and spawn, connections, host commands.
    /// Other parts: ServerMatch.World (zones, items, routes, exits), ServerMatch.Interaction (requests, channels,
    /// control and sanctions), ServerMatch.Rules (schedule, presence, evidence, custody, execution, status).
    /// All round state lives in <see cref="RoundContext"/> and is dropped on rematch or abort (RND-01, 17.4).
    /// </summary>
    public sealed partial class ServerMatch
    {
        public const string LobbyScene = "Lobby";
        public const string PrisonScene = "Prison_Prototype";

        /// <summary>Host-internal per-actor runtime state. Never serialised as a whole (NET-02).</summary>
        internal sealed class ActorRuntime
        {
            public ushort Id;
            public ActorNet Net;
            public ActorRecord Record;
            public Role Role;
            public ulong Connection;
            public bool HasConnection;
            public int Cell = -1;
            public JobAssignment Job;
            public ZoneKind Zone;
            public int ZoneCell = -1;
            public double ExemptUntil;
            public Channel Channel;
            public readonly HashSet<TaskKind> Done = new HashSet<TaskKind>();
            public int DonePhase = -1;
            public NpcAgent Npc;
            public double FrozenUntil;
            public bool Gone;
            public bool InventoryDirty = true;
        }

        internal enum ChannelKind : byte
        {
            Task = 1,
            InstallToken = 2,
            BlockVent = 3,
            CoopSwitch = 4,
            CoopReset = 5,
            RollCallCheck = 6,
            Free = 7,
            Search = 8,
            InstallMaint = 9,
            BlockMaint = 10,
            Steal = 11,
            Repair = 12,
            Alarm = 13,
        }

        internal sealed class Channel
        {
            public ChannelKind Kind;
            public Interactable Target;
            public ActorRuntime TargetActor;
            public TaskKind Task;
            public double End;
            public double Duration;
            public float Range;
        }

        /// <summary>All per-round state. A new instance per round.</summary>
        private sealed class RoundContext
        {
            public int RoundId;
            public int Seed;
            public System.Random Rng;
            public CharacterRegistry Registry;
            public List<HumanSeat> Seats;
            public RoundOutcome Outcome;
            public readonly Dictionary<ushort, ActorNet> Actors = new Dictionary<ushort, ActorNet>();
            public readonly Dictionary<ushort, ActorRuntime> Runtime = new Dictionary<ushort, ActorRuntime>();
            public readonly Dictionary<ulong, uint> LastInputSequence = new Dictionary<ulong, uint>();
            public readonly Dictionary<ulong, double> TargetCooldowns = new Dictionary<ulong, double>();

            public DaySchedule Schedule;
            public readonly MatchClock Clock = new MatchClock();
            public int PhaseIndex = -1;
            public readonly PresenceTracker Presence = new PresenceTracker();
            public readonly RollCallLog RollCall = new RollCallLog();
            public readonly DisciplineLog Discipline = new DisciplineLog();
            public readonly CustodyLog Custody = new CustodyLog();
            public readonly Dictionary<ushort, int> OpenPresenceIncident = new Dictionary<ushort, int>();

            public readonly ItemLedger Items = new ItemLedger(5);
            public readonly Dictionary<ushort, WorldItem> WorldItems = new Dictionary<ushort, WorldItem>();
            public ushort NextItemId = 1;

            public readonly VentRoute Vent = new VentRoute();
            public readonly CoopRoute Coop = new CoopRoute();
            public readonly TokenRoute Maint = new TokenRoute();
            public readonly GateRoute Gate = new GateRoute();
            public List<RouteId> ActiveRoutes = new List<RouteId>();
            public readonly Domain.Security.AlarmState Alarm = new Domain.Security.AlarmState();
            public readonly Domain.Security.CombatRules Combat = new Domain.Security.CombatRules();
            public Domain.Records.RecordSet Records;
            public List<Domain.Security.ScheduledEvent> Events = new List<Domain.Security.ScheduledEvent>();
            public int NextEvent;
            public readonly Dictionary<ushort, int> CameraViewers = new Dictionary<ushort, int>();
            public int CameraOfflineMask;
            public double PowerOutUntil = -1;
            public bool ToiletClogged;
            public readonly HashSet<string> Announced = new HashSet<string>();
            public NpcDirector Npcs;
            public int EscapedNpcs;

            public readonly List<ushort> PendingExecutions = new List<ushort>();
            public double SequenceEndServerTime;
            public ushort[] SequenceNumbers = Array.Empty<ushort>();

            public double NextObservation;
            public double NextStatus;
            public readonly Dictionary<ushort, ushort> ControlTargets = new Dictionary<ushort, ushort>();
            public readonly Dictionary<ushort, List<ItemKind>> SearchResults = new Dictionary<ushort, List<ItemKind>>();
            public List<ResultEntry> Results;
        }

        private readonly NetworkManager _network;
        private readonly ServerLobby _lobby;
        private readonly LobbySettings _settings;
        private readonly BalanceSettings _balance;
        private readonly ActorNet _actorPrefab;
        private readonly WorldItem _itemPrefab;
        private readonly int _npcOverride;
        private readonly Action<string, ulong, Action<FastBufferWriter>> _send;
        private readonly Action<string, Action<FastBufferWriter>> _broadcast;
        private readonly MatchLifecycle _lifecycle = new MatchLifecycle();
        private readonly RequestGuard<InteractionResult> _requests = new RequestGuard<InteractionResult>(0);
        private readonly System.Random _seedSource = new System.Random();

        private RoundContext _round;
        private RoundOutcome _lastOutcome;

        public MatchPhase Phase => _lifecycle.Phase;
        public int RoundId => _lifecycle.RoundId;
        public int RejectedHostCommands { get; private set; }
        /// <summary>Diagnostics: requests answered from the idempotency cache instead of being executed.</summary>
        public int DuplicateRequestsAnswered { get; private set; }
        /// <summary>Diagnostics: interactions actually executed (all rounds of this host session).</summary>
        public int InteractionsExecuted { get; private set; }
        public int RejectedSanctions { get; private set; }

        /// <summary>Host-internal views for diagnostics and tests. Never serialised to clients.</summary>
        public CharacterRegistry Registry => _round?.Registry;
        public IReadOnlyDictionary<ushort, ActorNet> SpawnedActors => _round?.Actors;
        public DisciplineLog Discipline => _round?.Discipline;
        public ItemLedger Items => _round?.Items;
        public CustodyLog Custody => _round?.Custody;
        public VentRoute Vent => _round?.Vent;
        public CoopRoute Coop => _round?.Coop;
        public TokenRoute Maint => _round?.Maint;
        public GateRoute Gate => _round?.Gate;
        public IReadOnlyList<RouteId> ActiveRoutes => _round?.ActiveRoutes;
        public Domain.Security.AlarmState Alarm => _round?.Alarm;
        public Domain.Records.RecordSet Records => _round?.Records;
        public Domain.Security.CombatRules Combat => _round?.Combat;
        public DayPhase DayPhaseNow => _round?.Schedule != null ? _round.Schedule.PhaseAt(_round.Clock.ActiveElapsed) : DayPhase.MorningRollCall;
        public double ActiveElapsed => _round?.Clock.ActiveElapsed ?? 0;
        public int EscapedNpcs => _round?.EscapedNpcs ?? 0;
        public DaySchedule Schedule => _round?.Schedule;

        public event Action StateChanged;

        public ServerMatch(NetworkManager network, ServerLobby lobby, LobbySettings settings, BalanceSettings balance, ActorNet actorPrefab, WorldItem itemPrefab, int npcOverride,
            Action<string, ulong, Action<FastBufferWriter>> send, Action<string, Action<FastBufferWriter>> broadcast)
        {
            _network = network;
            _lobby = lobby;
            _settings = settings;
            _balance = balance;
            _actorPrefab = actorPrefab;
            _itemPrefab = itemPrefab;
            _npcOverride = npcOverride;
            _send = send;
            _broadcast = broadcast;
            _network.SceneManager.OnLoadEventCompleted += OnLoadEventCompleted;
        }

        public void Dispose()
        {
            if (_network.SceneManager != null) _network.SceneManager.OnLoadEventCompleted -= OnLoadEventCompleted;
            _round = null;
        }

        private double ServerNow => _network.ServerTime.Time;
        private double ActiveNow => _round?.Clock.ActiveElapsed ?? 0;

        // ---------------------------------------------------------------- lifecycle

        public LobbyStartError ValidateStart()
        {
            if (Phase != MatchPhase.Lobby) return LobbyStartError.NotInLobby;
            return LobbyRules.ValidateStart(_settings, _lobby.Count, _lobby.ReadyCount);
        }

        public bool TryStartMatch(out LobbyStartError error)
        {
            error = ValidateStart();
            if (error != LobbyStartError.None) return false;

            var members = _lobby.MembersInJoinOrder.ToList();
            var seed = _seedSource.Next();
            var roles = RoleAssigner.Assign(members.Select(m => new RoleCandidate(m.PlayerId, m.Preference)).ToList(), _lobby.Mode, new System.Random(seed), _settings.DevAllowSolo);

            if (!_lifecycle.TryBeginLoading())
            {
                error = LobbyStartError.NotInLobby;
                return false;
            }

            _round = new RoundContext
            {
                RoundId = _lifecycle.RoundId,
                Seed = seed,
                Rng = new System.Random(seed ^ 0x5bd1e995),
                Seats = members.Select(m => new HumanSeat(m.ConnectionId, m.PlayerId, m.Name, roles[m.PlayerId])).ToList(),
            };
            _requests.Reset(0);
            BroadcastMatch();

            var status = _network.SceneManager.LoadScene(PrisonScene, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started)
            {
                Debug.LogWarning($"[Match] Loading {PrisonScene} failed: {status}");
                _lifecycle.TryFailLoading();
                _round = null;
                BroadcastMatch();
                return false;
            }
            return true;
        }

        private void OnLoadEventCompleted(string sceneName, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
        {
            if (Phase != MatchPhase.Loading || sceneName != PrisonScene || _round == null) return;
            if (timedOut != null && timedOut.Count > 0)
            {
                AbortToLobby("Laden fehlgeschlagen: Zeitüberschreitung bei einem Spieler.");
                return;
            }
            BeginRound();
        }

        private void BeginRound()
        {
            var round = _round;
            var connected = new HashSet<ulong>(_network.ConnectedClientsIds);
            var seats = round.Seats.Where(s => connected.Contains(s.ConnectionId)).ToList();
            var soloAllowed = _settings.DevAllowSolo && seats.Count == 1;
            if (seats.Count != round.Seats.Count || (!soloAllowed && (seats.All(s => s.Role != Role.Guard) || seats.All(s => s.Role != Role.Inmate))))
            {
                AbortToLobby("Ein Spieler hat die Verbindung während des Ladens verloren.");
                return;
            }

            var spawnPoints = Object.FindObjectsByType<SpawnPoint>(FindObjectsInactive.Exclude).OrderBy(p => p.name, StringComparer.Ordinal).ToList();
            var inmateSlots = spawnPoints.Where(p => p.role == Role.Inmate).ToList();
            var guardSlots = spawnPoints.Where(p => p.role == Role.Guard).ToList();
            if (inmateSlots.Count == 0 || guardSlots.Count == 0)
            {
                AbortToLobby("Karte unvollständig: Spawnpunkte fehlen.");
                return;
            }

            NavMeshBaker.EnsureBaked();
            round.Schedule = new DaySchedule(_settings.EffectiveRoundDurationSeconds);

            var humans = seats.Count;
            var npcCount = _npcOverride >= 0 ? _npcOverride : RoleQuotaTable.RecommendedNpcInmates(Math.Max(4, humans));
            var plans = RoundCastGenerator.Generate(round.Seed, seats, npcCount, inmateSlots.Count, guardSlots.Count);
            round.Registry = new CharacterRegistry(round.RoundId);
            var slotUse = new Dictionary<SpawnPoint, int>();
            var jobs = new[] { JobAssignment.Kitchen, JobAssignment.Workshop, JobAssignment.Cleaning };
            var jobIndex = round.Rng.Next(jobs.Length);

            foreach (var plan in plans)
            {
                var slot = plan.Role == Role.Guard ? guardSlots[plan.SpawnSlot] : inmateSlots[plan.SpawnSlot];
                slotUse.TryGetValue(slot, out var used);
                slotUse[slot] = used + 1;
                var offset = used == 0 ? Vector3.zero : Quaternion.Euler(0f, used * 137.5f, 0f) * Vector3.forward * (0.7f + 0.2f * used);

                var actor = Object.Instantiate(_actorPrefab, slot.transform.position + offset, slot.transform.rotation);
                actor.ServerPrepare(plan.ActorId, plan.Role, plan.PrisonerNumber, plan.AppearanceIndex, _balance);
                actor.Motor.SetInput(new MotorInput { Yaw = slot.transform.eulerAngles.y });
                actor.NetworkObject.Spawn(true);
                round.Actors.Add(plan.ActorId, actor);

                var runtime = new ActorRuntime { Id = plan.ActorId, Net = actor, Role = plan.Role };
                if (plan.IsHuman)
                {
                    round.Registry.AddHuman(plan.ActorId, plan.Role, plan.PrisonerNumber, plan.Seat.ConnectionId, plan.Seat.PlayerId, plan.Seat.DisplayName);
                    runtime.Connection = plan.Seat.ConnectionId;
                    runtime.HasConnection = true;
                }
                else
                {
                    round.Registry.AddNpc(plan.ActorId, plan.Role, plan.PrisonerNumber);
                }
                round.Registry.TryGetActor(plan.ActorId, out var record);
                runtime.Record = record;
                if (plan.Role == Role.Inmate)
                {
                    runtime.Cell = plan.SpawnSlot / 2;
                    runtime.Job = jobs[jobIndex++ % jobs.Length];
                    round.Discipline.RegisterInmate(plan.ActorId, _settings.StartingPenaltyLives);
                }
                round.Runtime.Add(plan.ActorId, runtime);
            }

            InitPhase2(round, seats.Count, seats.Count(x => x.Role == Role.Guard));
            SpawnRoundItems(round);
            ResetWorldState(round);
            round.Npcs = new NpcDirector(this, round.Seed);
            foreach (var runtime in round.Runtime.Values)
                if (!runtime.HasConnection && runtime.Role == Role.Inmate) runtime.Npc = round.Npcs.CreateAgent(runtime.Id, false);

            _lifecycle.TryBeginPlaying();
            _requests.Reset(round.RoundId);
            round.PhaseIndex = 0;
            BroadcastMatch();
            foreach (var binding in round.Registry.Bindings)
            {
                SendBinding(binding);
                SendTeam(binding.ConnectionId);
            }
            StateChanged?.Invoke();
        }

        /// <summary>Playing/ExecutionSequence -> Results.</summary>
        public bool TryEndRound()
        {
            if ((Phase != MatchPhase.Playing && Phase != MatchPhase.ExecutionSequence) || _round == null) return false;
            FinishRound(RoundOutcomeRules.Resolve(RoundResultBuilder.CountEscapedHumanInmates(_round.Registry)));
            return true;
        }

        private void FinishRound(RoundOutcome outcome)
        {
            _round.Outcome = outcome;
            _lastOutcome = outcome;
            _round.Clock.Paused = true;
            _lifecycle.TryFinish();
            foreach (var actor in _round.Actors.Values) if (actor) actor.Motor.ClearInput();
            _round.Results = RoundResultBuilder.Build(_round.Registry)
                .Select(r => new ResultEntry { Name = r.Name, Role = r.Role, PrisonerNumber = r.PrisonerNumber, Outcome = r.Outcome }).ToList();
            BroadcastMatch();
            var results = _round.Results;
            var roundId = _round.RoundId;
            var escapedNpcs = _round.EscapedNpcs;
            _broadcast(NetMsg.Results, w => ListCodec.WriteResults(w, roundId, outcome, escapedNpcs, results));
            StateChanged?.Invoke();
        }

        /// <summary>Results -> Lobby. Disposes the round context completely (QA-31).</summary>
        public bool TryRematch()
        {
            if (Phase != MatchPhase.Results) return false;
            DisposeRound();
            _lifecycle.TryReturnToLobby();
            _lobby.ResetReady();
            BroadcastMatch();
            _network.SceneManager.LoadScene(LobbyScene, LoadSceneMode.Single);
            StateChanged?.Invoke();
            return true;
        }

        public void AbortToLobby(string reason)
        {
            if (Phase != MatchPhase.Playing && Phase != MatchPhase.Loading && Phase != MatchPhase.ExecutionSequence) return;
            Debug.Log($"[Match] Round {RoundId} aborted: {reason}");
            DisposeRound();
            _lastOutcome = RoundOutcome.Aborted;
            _lifecycle.TryAbort();
            _lobby.ResetReady();
            BroadcastMatch();
            BroadcastNotice(reason);
            _network.SceneManager.LoadScene(LobbyScene, LoadSceneMode.Single);
            StateChanged?.Invoke();
        }

        private void DisposeRound()
        {
            if (_round == null) return;
            foreach (var actor in _round.Actors.Values)
                if (actor && actor.NetworkObject.IsSpawned) actor.NetworkObject.Despawn(true);
            foreach (var item in _round.WorldItems.Values)
                if (item && item.NetworkObject.IsSpawned) item.NetworkObject.Despawn(true);
            if (_round.Registry != null)
            {
                var roundId = _round.RoundId;
                foreach (var binding in _round.Registry.Bindings)
                    _send(NetMsg.Binding, binding.ConnectionId, w => new BindingMessage { RoundId = roundId }.Write(w));
            }
            _round = null;
            _requests.Reset(0);
        }

        // ---------------------------------------------------------------- connections

        public void OnClientDisconnected(ulong connectionId)
        {
            _requests.ForgetSender(connectionId);
            if (_round == null) return;

            if (Phase == MatchPhase.Loading)
            {
                if (_round.Seats.Any(s => s.ConnectionId == connectionId)) AbortToLobby("Ein Spieler hat die Verbindung während des Ladens verloren.");
                return;
            }
            if ((Phase != MatchPhase.Playing && Phase != MatchPhase.ExecutionSequence) || _round.Registry == null) return;
            if (!_round.Registry.TryGetBinding(connectionId, out var binding)) return;

            // NET-04: terminal Disconnected, no escape, no win. The figure keeps acting as an NPC instead of
            // disappearing, which would reveal that it was human (NET-02).
            var wasActive = _round.Registry.TryGetActor(binding.ActorId, out var record) && record.Terminal == TerminalState.None;
            _round.Registry.TrySetTerminal(binding.ActorId, TerminalState.Disconnected);
            if (_round.Runtime.TryGetValue(binding.ActorId, out var runtime))
            {
                runtime.HasConnection = false;
                runtime.Channel = null;
                if (wasActive && runtime.Role == Role.Inmate && !runtime.Gone) runtime.Npc = _round.Npcs.CreateAgent(runtime.Id, true);
            }
            foreach (var viewer in VisibilityPolicy.AffectedTeamViewers(_round.Registry, binding.ActorId)) SendTeam(viewer);
            RefreshSpectators();

            if (_round.Registry.Bindings.Any(b => b.Role == Role.Guard) && _round.Registry.CountActiveHumans(Role.Guard) == 0)
            {
                AbortToLobby("Der letzte Wärter hat das Spiel verlassen. Runde abgebrochen.");
                return;
            }
            CheckEarlyEnd();
        }

        // ---------------------------------------------------------------- host commands

        public void HandleHostCommand(ulong sender, HostCommand command, byte argument)
        {
            if (sender != NetworkManager.ServerClientId)
            {
                RejectedHostCommands++;
                _send(NetMsg.Notice, sender, w => w.WriteValueSafe("Nur der Host darf diese Aktion ausführen."));
                return;
            }
            switch (command)
            {
                case HostCommand.StartMatch:
                    if (!TryStartMatch(out var error)) _send(NetMsg.Notice, sender, w => w.WriteValueSafe(DescribeStartError(error)));
                    break;
                case HostCommand.EndRound: TryEndRound(); break;
                case HostCommand.Rematch: TryRematch(); break;
                case HostCommand.Abort: AbortToLobby("Der Host hat die Runde abgebrochen."); break;
                case HostCommand.SetAssignmentMode:
                    if (Phase == MatchPhase.Lobby && argument <= (byte)RoleAssignmentMode.Preference) _lobby.Mode = (RoleAssignmentMode)argument;
                    StateChanged?.Invoke();
                    break;
            }
        }

        public static string DescribeStartError(LobbyStartError error)
        {
            switch (error)
            {
                case LobbyStartError.NotInLobby: return "Es läuft bereits eine Runde.";
                case LobbyStartError.TooFewPlayers: return "Zu wenige Spieler.";
                case LobbyStartError.TooManyPlayers: return "Zu viele Spieler.";
                case LobbyStartError.NotAllReady: return "Nicht alle Spieler sind bereit.";
                case LobbyStartError.InvalidRoleSplit: return "Keine gültige Rollenverteilung möglich.";
                default: return string.Empty;
            }
        }

        // ---------------------------------------------------------------- development helpers (tests, dev builds)

        /// <summary>Development only: jump the active clock to a point of the day.</summary>
        public void DebugSetActiveElapsed(double seconds)
        {
            if (_round == null || !Debug.isDebugBuild) return;
            _round.Clock.SetElapsed(seconds);
        }

        /// <summary>Development only: move a figure (test setup).</summary>
        public void DebugTeleport(ushort actorId, Vector3 position, float yaw)
        {
            if (_round == null || !Debug.isDebugBuild || !_round.Runtime.TryGetValue(actorId, out var rt) || rt.Gone) return;
            rt.Net.ServerTeleport(position, yaw);
            if (rt.Npc != null) rt.Npc.Yaw = yaw; // idle NPCs keep their stored facing otherwise
        }

        /// <summary>Development only: suspend an NPC's own decisions so a test can place it.</summary>
        public void DebugHoldNpc(ushort actorId, double seconds)
        {
            if (_round == null || !Debug.isDebugBuild || !_round.Runtime.TryGetValue(actorId, out var rt) || rt.Npc == null) return;
            rt.Npc.HoldUntil = ActiveNow + seconds;
        }

        public bool TryGetActorDebug(ushort actorId, out ZoneKind zone, out CustodyState custody, out int lives, out TerminalState terminal)
        {
            zone = ZoneKind.None;
            custody = CustodyState.Free;
            lives = 0;
            terminal = TerminalState.None;
            if (_round == null || !_round.Runtime.TryGetValue(actorId, out var rt)) return false;
            zone = rt.Zone;
            custody = _round.Custody.StateOf(actorId);
            lives = _round.Discipline.LivesOf(actorId);
            terminal = rt.Record.Terminal;
            return true;
        }

        // ---------------------------------------------------------------- outgoing basics

        public MatchSnapshot CurrentSnapshot()
        {
            var inRound = (Phase == MatchPhase.Playing || Phase == MatchPhase.ExecutionSequence || Phase == MatchPhase.Results) && _round?.Schedule != null;
            var snapshot = new MatchSnapshot
            {
                Phase = Phase,
                RoundId = RoundId,
                Outcome = Phase == MatchPhase.Results && _round != null ? _round.Outcome : (Phase == MatchPhase.Lobby ? _lastOutcome : RoundOutcome.None),
                SnapshotServerTime = ServerNow,
                ExecutionNumbers = Array.Empty<ushort>(),
            };
            if (inRound)
            {
                var elapsed = _round.Clock.ActiveElapsed;
                var index = _round.Schedule.IndexAt(elapsed);
                snapshot.DayPhase = DaySchedule.Order[index];
                snapshot.RoundTotalSeconds = _round.Schedule.TotalSeconds;
                snapshot.ActiveElapsed = elapsed;
                snapshot.PhaseEndActive = _round.Schedule.EndOf(index);
                snapshot.ClockPaused = _round.Clock.Paused || Phase != MatchPhase.Playing;
                snapshot.PhaseEndServerTime = ServerNow + (_round.Schedule.TotalSeconds - elapsed);
                snapshot.AlarmActive = _round.Alarm.Active;
                snapshot.AlarmSecondsLeft = _round.Alarm.Active ? (float)(_round.Alarm.EndsAt - elapsed) : 0f;
                snapshot.CameraOfflineMask = (byte)_round.CameraOfflineMask;
                snapshot.PowerOut = _round.PowerOutUntil > elapsed;
                snapshot.ActiveRoutesMask = RoutesMask(_round.ActiveRoutes);
                if (Phase == MatchPhase.ExecutionSequence)
                {
                    snapshot.SequenceEndServerTime = _round.SequenceEndServerTime;
                    snapshot.ExecutionNumbers = _round.SequenceNumbers;
                }
            }
            return snapshot;
        }

        public void SendStateTo(ulong connectionId)
        {
            var snapshot = CurrentSnapshot();
            _send(NetMsg.Match, connectionId, w => snapshot.Write(w));
        }

        private void BroadcastMatch()
        {
            var snapshot = CurrentSnapshot();
            _broadcast(NetMsg.Match, w => snapshot.Write(w));
        }

        private void BroadcastNotice(string text) => _broadcast(NetMsg.Notice, w => w.WriteValueSafe(text));

        private void SendNotice(ActorRuntime rt, string text)
        {
            if (rt != null && rt.HasConnection) _send(NetMsg.Notice, rt.Connection, w => w.WriteValueSafe(text));
        }

        private void SendBinding(PrivatePlayerBinding binding)
        {
            var message = new BindingMessage { RoundId = _round.RoundId, ActorId = binding.ActorId, Role = binding.Role };
            _send(NetMsg.Binding, binding.ConnectionId, w => message.Write(w));
        }

        private void SendTeam(ulong connectionId)
        {
            var entries = VisibilityPolicy.TeamFor(_round.Registry, connectionId);
            var roundId = _round.RoundId;
            _send(NetMsg.Team, connectionId, w =>
            {
                w.WriteValueSafe(roundId);
                w.WriteValueSafe((byte)entries.Count);
                foreach (var e in entries)
                {
                    w.WriteValueSafe(e.ActorId);
                    w.WriteValueSafe(e.DisplayName);
                }
            });
        }
    }
}
