using System.Collections.Generic;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Results;
using ProjectPrison.Infrastructure.Networking;

namespace ProjectPrison.Services
{
    /// <summary>
    /// What this client has been told by the host. Holds only data the host chose to send to this connection.
    /// The Presentation layer reads from here and never changes domain state.
    /// </summary>
    public sealed class ClientState
    {
        public LobbySnapshot Lobby { get; private set; }
        public MatchSnapshot Match { get; private set; }
        public BindingMessage Binding { get; private set; }
        public IReadOnlyList<TeamEntry> Team => _team;
        public int TeamRoundId { get; private set; }

        public string LastNotice { get; private set; }
        public double LastNoticeTime { get; private set; }
        public InteractResultMessage LastInteractResult { get; private set; }
        public double LastInteractResultTime { get; private set; }

        /// <summary>Count of interaction results by type, for diagnostics and the Phase 0 smoke test.</summary>
        public readonly Dictionary<InteractionResult, int> ResultCounts = new Dictionary<InteractionResult, int>();
        public readonly List<int> RoundsSeen = new List<int>();

        private readonly List<TeamEntry> _team = new List<TeamEntry>();
        private uint _nextRequestId;

        // Phase 1 private data (only what the host sent to this connection).
        public SelfStatus Self { get; private set; }
        public double SelfReceivedAt { get; private set; }
        public InventoryMessage Inventory { get; private set; }
        public ControlView Control { get; private set; }
        public double ControlReceivedAt { get; private set; }
        public int RollCallPhase { get; private set; } = -1;
        public List<ushort> RollCallAbsent { get; private set; } = new List<ushort>();
        public int SpectateRound { get; private set; }
        public List<SpectateEntry> Spectate { get; private set; } = new List<SpectateEntry>();
        public int ResultsRound { get; private set; }
        public RoundOutcome ResultsOutcome { get; private set; }
        public int ResultsEscapedNpcs { get; private set; }
        public List<ResultEntry> Results { get; private set; } = new List<ResultEntry>();
        public int InventoryMessagesReceived { get; private set; }
        public int ControlViewsReceived { get; private set; }

        public Domain.Records.RecordSet Records { get; private set; }
        public int RecordsRound { get; private set; }
        public readonly Dictionary<ulong, int> VoiceFramesBySpeaker = new Dictionary<ulong, int>();
        public int VoiceFramesReceived { get; private set; }

        public void SetRecords(int roundId, Domain.Records.RecordSet set)
        {
            RecordsRound = roundId;
            Records = set;
        }

        public void CloseRecords() => Records = null;

        public int StaleVoiceFramesDropped { get; private set; }
        public void CountStaleVoiceFrame() => StaleVoiceFramesDropped++;

        /// <summary>Same rule as the host's routing (COM-01), from what this client knows about itself.</summary>
        public Domain.Security.VoiceChannel MyVoiceChannel
        {
            get
            {
                if (Match.Phase != MatchPhase.Playing && Match.Phase != MatchPhase.ExecutionSequence) return Domain.Security.VoiceChannel.Lobby;
                if (IsSpectator) return Domain.Security.VoiceChannel.Spectators;
                if (Binding.ActorId == 0 || Binding.RoundId != Match.RoundId) return Domain.Security.VoiceChannel.None;
                return Domain.Security.VoiceRouting.ChannelFor(true, Binding.Role, Domain.Characters.TerminalState.None);
            }
        }

        public void CountVoiceFrame(ulong speaker)
        {
            VoiceFramesReceived++;
            VoiceFramesBySpeaker.TryGetValue(speaker, out var n);
            VoiceFramesBySpeaker[speaker] = n + 1;
        }

        public bool IsSpectator => Self.SpectatorMode && Self.RoundId == Match.RoundId && Match.RoundId != 0;

        public void SetSelf(SelfStatus self, double time)
        {
            Self = self;
            SelfReceivedAt = time;
        }

        public void SetInventory(InventoryMessage inventory)
        {
            Inventory = inventory;
            InventoryMessagesReceived++;
        }

        public void SetControl(ControlView view, double time)
        {
            Control = view;
            ControlReceivedAt = time;
            ControlViewsReceived++;
            if (!string.IsNullOrEmpty(view.Message)) SetNotice(view.Message, time);
        }

        public void CloseControl() => Control = null;

        public void SetRollCall(int phaseIndex, List<ushort> absent)
        {
            RollCallPhase = phaseIndex;
            RollCallAbsent = absent;
        }

        public void SetSpectate(int roundId, List<SpectateEntry> entries)
        {
            SpectateRound = roundId;
            Spectate = entries;
        }

        public void SetResults(int roundId, RoundOutcome outcome, int escapedNpcs, List<ResultEntry> entries)
        {
            ResultsRound = roundId;
            ResultsOutcome = outcome;
            ResultsEscapedNpcs = escapedNpcs;
            Results = entries;
        }

        public bool HasActiveBinding => Binding.ActorId != 0 && Binding.RoundId == Match.RoundId && (Match.Phase == MatchPhase.Playing || Match.Phase == MatchPhase.ExecutionSequence) && !IsSpectator;
        public Role MyRole => HasActiveBinding ? Binding.Role : Role.None;

        public uint NextRequestId() => ++_nextRequestId;

        public void SetLobby(LobbySnapshot lobby) => Lobby = lobby;

        public void SetMatch(MatchSnapshot match)
        {
            Match = match;
            if (match.RoundId != 0 && !RoundsSeen.Contains(match.RoundId)) RoundsSeen.Add(match.RoundId);
            if (match.Phase == MatchPhase.Lobby)
            {
                Binding = default;
                _team.Clear();
                ClearRound();
            }
        }

        public void SetBinding(BindingMessage binding)
        {
            Binding = binding;
            if (binding.ActorId == 0) _team.Clear();
        }

        public void SetTeam(int roundId, List<TeamEntry> entries)
        {
            TeamRoundId = roundId;
            _team.Clear();
            _team.AddRange(entries);
        }

        public bool TryGetTeamName(ushort actorId, out string name)
        {
            if (TeamRoundId == Match.RoundId)
            {
                foreach (var e in _team)
                {
                    if (e.ActorId == actorId)
                    {
                        name = e.DisplayName;
                        return true;
                    }
                }
            }
            name = null;
            return false;
        }

        public void SetNotice(string text, double time)
        {
            LastNotice = text;
            LastNoticeTime = time;
        }

        public void SetInteractResult(InteractResultMessage result, double time)
        {
            LastInteractResult = result;
            LastInteractResultTime = time;
            ResultCounts.TryGetValue(result.Result, out var n);
            ResultCounts[result.Result] = n + 1;
        }

        private void ClearRound()
        {
            Self = default;
            Inventory = null;
            Control = null;
            RollCallPhase = -1;
            RollCallAbsent = new List<ushort>();
            Spectate = new List<SpectateEntry>();
            Records = null;
        }

        public void Clear()
        {
            ClearRound();
            Results = new List<ResultEntry>();
            InventoryMessagesReceived = 0;
            ControlViewsReceived = 0;
            Lobby = null;
            Match = default;
            Binding = default;
            _team.Clear();
            TeamRoundId = 0;
            LastNotice = null;
            ResultCounts.Clear();
            RoundsSeen.Clear();
        }
    }
}
