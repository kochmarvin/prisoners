using System;
using System.Collections.Generic;
using ProjectPrison.Domain.Lobby;

namespace ProjectPrison.Domain.Characters
{
    /// <summary>GDD 19.2 terminalState. Terminal states are irreversible (except ExecutionPending -> Eliminated, later phase).</summary>
    public enum TerminalState : byte
    {
        None = 0,
        ExecutionPending = 1,
        Eliminated = 2,
        Escaped = 3,
        Disconnected = 4,
    }

    /// <summary>Host-internal actor record. Never sent to clients as a whole (NET-02).</summary>
    public sealed class ActorRecord
    {
        public ushort ActorId { get; }
        public Role Role { get; }
        public bool IsHuman { get; }
        public ulong? PlayerId { get; }
        public ushort PrisonerNumber { get; }
        public TerminalState Terminal { get; internal set; }

        internal ActorRecord(ushort actorId, Role role, bool isHuman, ulong? playerId, ushort prisonerNumber)
        {
            ActorId = actorId;
            Role = role;
            IsHuman = isHuman;
            PlayerId = playerId;
            PrisonerNumber = prisonerNumber;
        }
    }

    /// <summary>Host-internal PrivatePlayerBinding (GDD 19.2). NPCs never have one.</summary>
    public sealed class PrivatePlayerBinding
    {
        public ulong ConnectionId { get; }
        public ulong PlayerId { get; }
        public ushort ActorId { get; }
        public Role Role { get; }
        public string DisplayName { get; }

        internal PrivatePlayerBinding(ulong connectionId, ulong playerId, ushort actorId, Role role, string displayName)
        {
            ConnectionId = connectionId;
            PlayerId = playerId;
            ActorId = actorId;
            Role = role;
            DisplayName = displayName;
        }
    }

    /// <summary>
    /// CharacterRegistry (TEC-02): the only place where ConnectionId -> PlayerId -> ActorId -> IsHuman exists.
    /// One instance per round; a rematch creates a new instance so nothing carries over (RND-01, 17.4).
    /// </summary>
    public sealed class CharacterRegistry
    {
        private readonly Dictionary<ushort, ActorRecord> _actors = new Dictionary<ushort, ActorRecord>();
        private readonly Dictionary<ulong, PrivatePlayerBinding> _byConnection = new Dictionary<ulong, PrivatePlayerBinding>();
        private readonly Dictionary<ulong, PrivatePlayerBinding> _byPlayer = new Dictionary<ulong, PrivatePlayerBinding>();

        public int RoundId { get; }

        public CharacterRegistry(int roundId)
        {
            RoundId = roundId;
        }

        public IEnumerable<ActorRecord> Actors => _actors.Values;
        public IEnumerable<PrivatePlayerBinding> Bindings => _byConnection.Values;
        public int ActorCount => _actors.Count;

        public ActorRecord AddNpc(ushort actorId, Role role, ushort prisonerNumber)
        {
            var record = new ActorRecord(actorId, role, false, null, prisonerNumber);
            AddActor(record);
            return record;
        }

        public PrivatePlayerBinding AddHuman(ushort actorId, Role role, ushort prisonerNumber, ulong connectionId, ulong playerId, string displayName)
        {
            if (_byConnection.ContainsKey(connectionId)) throw new InvalidOperationException($"Connection {connectionId} already bound.");
            if (_byPlayer.ContainsKey(playerId)) throw new InvalidOperationException($"Player {playerId} already bound.");
            AddActor(new ActorRecord(actorId, role, true, playerId, prisonerNumber));
            var binding = new PrivatePlayerBinding(connectionId, playerId, actorId, role, displayName ?? string.Empty);
            _byConnection.Add(connectionId, binding);
            _byPlayer.Add(playerId, binding);
            return binding;
        }

        public bool TryGetBinding(ulong connectionId, out PrivatePlayerBinding binding) => _byConnection.TryGetValue(connectionId, out binding);

        public bool TryGetActor(ushort actorId, out ActorRecord record) => _actors.TryGetValue(actorId, out record);

        /// <summary>Sets a terminal state. Returns false if the actor is unknown or already terminal.</summary>
        public bool TrySetTerminal(ushort actorId, TerminalState state)
        {
            if (state == TerminalState.None) return false;
            if (!_actors.TryGetValue(actorId, out var record)) return false;
            if (record.Terminal != TerminalState.None)
            {
                var allowed = record.Terminal == TerminalState.ExecutionPending && state == TerminalState.Eliminated;
                if (!allowed) return false;
            }
            record.Terminal = state;
            return true;
        }

        public int CountActiveHumans(Role role)
        {
            var count = 0;
            foreach (var record in _actors.Values)
            {
                if (record.IsHuman && record.Role == role && record.Terminal == TerminalState.None) count++;
            }
            return count;
        }

        private void AddActor(ActorRecord record)
        {
            if (_actors.ContainsKey(record.ActorId)) throw new InvalidOperationException($"ActorId {record.ActorId} already used.");
            _actors.Add(record.ActorId, record);
        }
    }
}
