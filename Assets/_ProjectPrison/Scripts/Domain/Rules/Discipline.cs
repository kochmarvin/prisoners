using System;
using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Lobby;

namespace ProjectPrison.Domain.Rules
{
    /// <summary>Violation catalogue keys (PEN-01). Values are part of the wire format.</summary>
    public enum ViolationType : byte
    {
        None = 0,
        RoutineMiss = 1,
        UnauthorizedPresence = 2,
        Contraband = 3,
        EscapeAttempt = 4,
        Theft = 5,
        AssaultGuard = 6,
    }

    public enum ConsequenceKind : byte
    {
        Warning = 0,
        Confiscation = 1,
        Detention = 2,
        Solitary = 3,
    }

    public enum EvidenceKind : byte
    {
        Observation = 0,
        Search = 1,
        RollCall = 2,
        Camera = 3,
    }

    public sealed class ViolationDefinition
    {
        public ViolationType Type;
        public string DisplayName;
        public int Lives;
        public ConsequenceKind Consequence;
        public float DetentionSeconds;
        /// <summary>Different values for a repeated light routine violation (first = warning).</summary>
        public int RepeatLives;
        public ConsequenceKind RepeatConsequence;
        public float RepeatDetentionSeconds;
        public bool HasRepeatRule;
    }

    /// <summary>PEN-01 DEFAULT catalogue from GDD 8.1. Configurable values, not final balancing.</summary>
    public static class ViolationCatalog
    {
        private static readonly Dictionary<ViolationType, ViolationDefinition> Definitions = new Dictionary<ViolationType, ViolationDefinition>
        {
            {
                ViolationType.RoutineMiss, new ViolationDefinition
                {
                    Type = ViolationType.RoutineMiss, DisplayName = "Fehlen beim Appell",
                    Lives = 0, Consequence = ConsequenceKind.Warning,
                    HasRepeatRule = true, RepeatLives = 1, RepeatConsequence = ConsequenceKind.Detention, RepeatDetentionSeconds = 20f,
                }
            },
            {
                ViolationType.UnauthorizedPresence, new ViolationDefinition
                {
                    Type = ViolationType.UnauthorizedPresence, DisplayName = "Unerlaubter Aufenthalt",
                    Lives = 1, Consequence = ConsequenceKind.Detention, DetentionSeconds = 15f,
                }
            },
            {
                ViolationType.Contraband, new ViolationDefinition
                {
                    Type = ViolationType.Contraband, DisplayName = "Verbotener Gegenstand",
                    Lives = 1, Consequence = ConsequenceKind.Confiscation,
                }
            },
            {
                ViolationType.Theft, new ViolationDefinition
                {
                    Type = ViolationType.Theft, DisplayName = "Diebstahl",
                    Lives = 1, Consequence = ConsequenceKind.Detention, DetentionSeconds = 20f,
                }
            },
            {
                ViolationType.AssaultGuard, new ViolationDefinition
                {
                    Type = ViolationType.AssaultGuard, DisplayName = "Angriff auf Wärter",
                    Lives = 2, Consequence = ConsequenceKind.Solitary, DetentionSeconds = 45f,
                }
            },
            {
                ViolationType.EscapeAttempt, new ViolationDefinition
                {
                    Type = ViolationType.EscapeAttempt, DisplayName = "Fluchtversuch",
                    Lives = 2, Consequence = ConsequenceKind.Solitary, DetentionSeconds = 45f,
                }
            },
        };

        public static ViolationDefinition Get(ViolationType type) => Definitions[type];
    }

    public sealed class Incident
    {
        public int IncidentId { get; internal set; }
        public ushort ActorId { get; internal set; }
        public ViolationType Type { get; internal set; }
        public ZoneKind Zone { get; internal set; }
        public ushort ItemId { get; internal set; }
        public double StartTime { get; internal set; }
        public double EndTime { get; internal set; } = -1;
        public bool Sanctioned { get; internal set; }
        public bool IsOpen => EndTime < 0;
    }

    public sealed class EvidenceRecord
    {
        public int EvidenceId { get; internal set; }
        public int IncidentId { get; internal set; }
        public ushort ActorId { get; internal set; }
        public ViolationType Type { get; internal set; }
        public EvidenceKind Kind { get; internal set; }
        public ushort DiscoveredByGuard { get; internal set; }
        public double Time { get; internal set; }
    }

    public struct SanctionPreview
    {
        public int Lives;
        public ConsequenceKind Consequence;
        public float DetentionSeconds;
    }

    public enum SanctionResult : byte
    {
        Applied = 0,
        NotInMatch = 1,
        NotAGuard = 2,
        GuardInactive = 3,
        UnknownEvidence = 4,
        AlreadySanctioned = 5,
        TargetInactive = 6,
        OutOfRange = 7,
        NoFreeCuffs = 8,
        StaleRound = 9,
    }

    public struct SanctionOutcome
    {
        public SanctionResult Result;
        public ushort TargetActorId;
        public ViolationType Type;
        public int LivesLost;
        public int LivesLeft;
        public ConsequenceKind Consequence;
        public float DetentionSeconds;
        public bool ExecutionPending;
    }

    /// <summary>Facts the host gathered for RequestApplySanction (GDD 8.2 atomic transaction).</summary>
    public struct SanctionContext
    {
        public bool InMatch;
        public Role RequesterRole;
        public TerminalState RequesterTerminal;
        public bool RequesterRestrained;
        public TerminalState TargetTerminal;
        public float Distance;
        public float MaxDistance;
        public bool CuffsAvailable;
    }

    /// <summary>
    /// IncidentSystem + EvidenceSystem + SanctionSystem (TEC-02) for one round.
    /// Incidents are hidden facts on the host. Evidence exists only after an observation, a search or a checked roll call.
    /// Lives can only be removed through <see cref="TryApplySanction"/> with a discovered, unsanctioned evidence record.
    /// </summary>
    public sealed class DisciplineLog
    {
        private readonly Dictionary<int, Incident> _incidents = new Dictionary<int, Incident>();
        private readonly Dictionary<int, EvidenceRecord> _evidence = new Dictionary<int, EvidenceRecord>();
        private readonly Dictionary<int, int> _evidenceByIncident = new Dictionary<int, int>();
        private readonly Dictionary<ushort, int> _lives = new Dictionary<ushort, int>();
        private readonly Dictionary<ushort, int> _routineMisses = new Dictionary<ushort, int>();
        private int _nextIncident = 1;
        private int _nextEvidence = 1;

        public IEnumerable<Incident> Incidents => _incidents.Values;
        public IEnumerable<EvidenceRecord> Evidence => _evidence.Values;

        public void RegisterInmate(ushort actorId, int lives) => _lives[actorId] = lives;

        public int LivesOf(ushort actorId) => _lives.TryGetValue(actorId, out var l) ? l : 0;

        public Incident OpenIncident(ushort actorId, ViolationType type, double now, ZoneKind zone = ZoneKind.None, ushort itemId = 0)
        {
            var incident = new Incident { IncidentId = _nextIncident++, ActorId = actorId, Type = type, StartTime = now, Zone = zone, ItemId = itemId };
            _incidents.Add(incident.IncidentId, incident);
            return incident;
        }

        /// <summary>Contraband: one episode per possessed item (GDD 8.2). Repeated searches find the same incident.</summary>
        public Incident OpenOrGetContraband(ushort actorId, ushort itemId, double now)
        {
            foreach (var i in _incidents.Values)
                if (i.Type == ViolationType.Contraband && i.ActorId == actorId && i.ItemId == itemId && !i.Sanctioned) return i;
            return OpenIncident(actorId, ViolationType.Contraband, now, ZoneKind.None, itemId);
        }

        public void CloseIncident(int incidentId, double now)
        {
            if (_incidents.TryGetValue(incidentId, out var i) && i.IsOpen) i.EndTime = now;
        }

        public bool TryGetIncident(int incidentId, out Incident incident) => _incidents.TryGetValue(incidentId, out incident);

        /// <summary>Creates the evidence record for an incident, or returns the existing one. Evidence is shared between guards.</summary>
        public EvidenceRecord Discover(int incidentId, ushort guardActorId, EvidenceKind kind, double now)
        {
            if (!_incidents.TryGetValue(incidentId, out var incident)) return null;
            if (_evidenceByIncident.TryGetValue(incidentId, out var existingId)) return _evidence[existingId];
            var record = new EvidenceRecord
            {
                EvidenceId = _nextEvidence++, IncidentId = incidentId, ActorId = incident.ActorId, Type = incident.Type,
                Kind = kind, DiscoveredByGuard = guardActorId, Time = now,
            };
            _evidence.Add(record.EvidenceId, record);
            _evidenceByIncident.Add(incidentId, record.EvidenceId);
            return record;
        }

        public bool HasEvidence(int incidentId) => _evidenceByIncident.ContainsKey(incidentId);

        public bool TryGetEvidence(int evidenceId, out EvidenceRecord record) => _evidence.TryGetValue(evidenceId, out record);

        /// <summary>Unsanctioned evidence against one actor, for the guard's control view.</summary>
        public List<EvidenceRecord> OpenEvidenceAgainst(ushort actorId)
        {
            var result = new List<EvidenceRecord>();
            foreach (var e in _evidence.Values)
                if (e.ActorId == actorId && !_incidents[e.IncidentId].Sanctioned) result.Add(e);
            result.Sort((a, b) => a.EvidenceId.CompareTo(b.EvidenceId));
            return result;
        }

        public SanctionPreview Preview(ViolationType type, ushort actorId)
        {
            var def = ViolationCatalog.Get(type);
            var repeated = def.HasRepeatRule && _routineMisses.TryGetValue(actorId, out var n) && n > 0;
            return repeated
                ? new SanctionPreview { Lives = def.RepeatLives, Consequence = def.RepeatConsequence, DetentionSeconds = def.RepeatDetentionSeconds }
                : new SanctionPreview { Lives = def.Lives, Consequence = def.Consequence, DetentionSeconds = def.DetentionSeconds };
        }

        public static SanctionResult Validate(in SanctionContext ctx)
        {
            if (!ctx.InMatch) return SanctionResult.NotInMatch;
            if (ctx.RequesterRole != Role.Guard) return SanctionResult.NotAGuard;
            if (ctx.RequesterTerminal != TerminalState.None || ctx.RequesterRestrained) return SanctionResult.GuardInactive;
            if (ctx.TargetTerminal != TerminalState.None) return SanctionResult.TargetInactive;
            if (ctx.Distance > ctx.MaxDistance) return SanctionResult.OutOfRange;
            return SanctionResult.Applied;
        }

        /// <summary>
        /// Atomic sanction (GDD 8.2): checks the evidence, marks the incident, removes lives once.
        /// Context checks (role, range, target state, cuffs) come from <see cref="Validate"/> and are passed in.
        /// </summary>
        public SanctionOutcome TryApplySanction(int evidenceId, in SanctionContext ctx)
        {
            var outcome = new SanctionOutcome { Result = Validate(ctx) };
            if (outcome.Result != SanctionResult.Applied) return outcome;
            if (!_evidence.TryGetValue(evidenceId, out var evidence))
            {
                outcome.Result = SanctionResult.UnknownEvidence;
                return outcome;
            }
            var incident = _incidents[evidence.IncidentId];
            outcome.TargetActorId = incident.ActorId;
            outcome.Type = incident.Type;
            if (incident.Sanctioned)
            {
                outcome.Result = SanctionResult.AlreadySanctioned;
                return outcome;
            }
            if (!_lives.TryGetValue(incident.ActorId, out var lives) || lives <= 0)
            {
                outcome.Result = SanctionResult.TargetInactive;
                return outcome;
            }

            var preview = Preview(incident.Type, incident.ActorId);
            var needsCuffs = (preview.Consequence == ConsequenceKind.Detention || preview.Consequence == ConsequenceKind.Solitary) && lives - preview.Lives > 0;
            if (needsCuffs && !ctx.CuffsAvailable)
            {
                outcome.Result = SanctionResult.NoFreeCuffs;
                return outcome;
            }

            incident.Sanctioned = true;
            if (incident.Type == ViolationType.RoutineMiss)
            {
                _routineMisses.TryGetValue(incident.ActorId, out var n);
                _routineMisses[incident.ActorId] = n + 1;
            }
            var left = Math.Max(0, lives - preview.Lives);
            _lives[incident.ActorId] = left;

            outcome.LivesLost = lives - left;
            outcome.LivesLeft = left;
            outcome.Consequence = preview.Consequence;
            outcome.DetentionSeconds = preview.DetentionSeconds;
            outcome.ExecutionPending = left == 0;
            return outcome;
        }
    }
}
