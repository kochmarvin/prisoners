using System.Collections.Generic;
using ProjectPrison.Domain.Rules;
using ProjectPrison.Domain.Schedule;

namespace ProjectPrison.Domain.Access
{
    public struct PresenceSample
    {
        public ushort ActorId;
        public ZoneKind Zone;
        public int CellIndex;
        public int OwnCellIndex;
        public JobAssignment Job;
        /// <summary>Guards, detained or cuffed actors and terminal actors are not checked.</summary>
        public bool Exempt;
    }

    public enum PresenceEventKind : byte
    {
        Started,
        Ended,
    }

    public struct PresenceEvent
    {
        public PresenceEventKind Kind;
        public ushort ActorId;
        public ViolationType Type;
        public ZoneKind Zone;
    }

    /// <summary>
    /// RND-03 / QA-11: turns actual locations into hidden violation episodes. An episode starts only after the
    /// phase-change grace period and a short dwell time, and lasts while the actor stays somewhere forbidden.
    /// Being in the escape area is an escape attempt, any other forbidden zone is unauthorised presence.
    /// No sanction happens here; episodes are only registered (EVD-01).
    /// </summary>
    public sealed class PresenceTracker
    {
        private sealed class State
        {
            public ViolationType CandidateType;
            public ZoneKind CandidateZone;
            public double CandidateSince;
            public bool EpisodeOpen;
        }

        private readonly Dictionary<ushort, State> _states = new Dictionary<ushort, State>();

        public double GraceSeconds { get; set; } = 15;
        public double DwellSeconds { get; set; } = 3;

        public void Update(double now, DayPhase phase, double phaseStartTime, IReadOnlyList<PresenceSample> samples, List<PresenceEvent> events)
        {
            foreach (var s in samples)
            {
                if (!_states.TryGetValue(s.ActorId, out var state))
                {
                    state = new State();
                    _states.Add(s.ActorId, state);
                }

                var type = ViolationType.None;
                if (!s.Exempt && !AccessPolicy.IsAllowed(phase, s.Zone, s.CellIndex, s.OwnCellIndex, s.Job))
                    type = s.Zone == ZoneKind.EscapeArea ? ViolationType.EscapeAttempt : ViolationType.UnauthorizedPresence;

                if (type != state.CandidateType)
                {
                    if (state.EpisodeOpen)
                    {
                        events.Add(new PresenceEvent { Kind = PresenceEventKind.Ended, ActorId = s.ActorId, Type = state.CandidateType, Zone = state.CandidateZone });
                        state.EpisodeOpen = false;
                    }
                    state.CandidateType = type;
                    state.CandidateZone = s.Zone;
                    state.CandidateSince = now;
                }

                if (type == ViolationType.None || state.EpisodeOpen) continue;

                var countFrom = state.CandidateSince > phaseStartTime + GraceSeconds ? state.CandidateSince : phaseStartTime + GraceSeconds;
                if (now - countFrom >= DwellSeconds)
                {
                    state.EpisodeOpen = true;
                    events.Add(new PresenceEvent { Kind = PresenceEventKind.Started, ActorId = s.ActorId, Type = type, Zone = state.CandidateZone });
                }
            }
        }

        /// <summary>Ends a running episode without a new one starting (e.g. the actor became exempt or terminal).</summary>
        public void Forget(ushort actorId, List<PresenceEvent> events)
        {
            if (!_states.TryGetValue(actorId, out var state)) return;
            if (state.EpisodeOpen) events.Add(new PresenceEvent { Kind = PresenceEventKind.Ended, ActorId = actorId, Type = state.CandidateType, Zone = state.CandidateZone });
            _states.Remove(actorId);
        }
    }

    /// <summary>Roll-call attendance per day phase (EVD-01 "bestätigtes Fehlen beim Appell"). Presence needs a short dwell on the roll-call area.</summary>
    public sealed class RollCallLog
    {
        private readonly Dictionary<int, HashSet<ushort>> _present = new Dictionary<int, HashSet<ushort>>();
        private readonly Dictionary<ushort, double> _onAreaSince = new Dictionary<ushort, double>();
        private readonly HashSet<int> _checked = new HashSet<int>();

        public double DwellSeconds { get; set; } = 2;

        public void Update(double now, int phaseIndex, DayPhase phase, IReadOnlyList<PresenceSample> samples)
        {
            if (!DaySchedule.IsRollCall(phase))
            {
                _onAreaSince.Clear();
                return;
            }
            if (!_present.TryGetValue(phaseIndex, out var set))
            {
                set = new HashSet<ushort>();
                _present.Add(phaseIndex, set);
            }
            foreach (var s in samples)
            {
                if (s.Zone != ZoneKind.RollCall)
                {
                    _onAreaSince.Remove(s.ActorId);
                    continue;
                }
                if (!_onAreaSince.TryGetValue(s.ActorId, out var since))
                {
                    _onAreaSince[s.ActorId] = now;
                    continue;
                }
                if (now - since >= DwellSeconds) set.Add(s.ActorId);
            }
        }

        public bool WasPresent(int phaseIndex, ushort actorId) => _present.TryGetValue(phaseIndex, out var set) && set.Contains(actorId);

        /// <summary>Marks the roll call of this phase as checked. Returns false if it was already checked (one check per roll call).</summary>
        public bool TryMarkChecked(int phaseIndex) => _checked.Add(phaseIndex);
        public bool IsChecked(int phaseIndex) => _checked.Contains(phaseIndex);
    }
}
