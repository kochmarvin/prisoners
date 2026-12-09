using System;
using System.Collections.Generic;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Lobby;

namespace ProjectPrison.Domain.Security
{
    /// <summary>
    /// GRD-03 simple alarm: one global alarm with siren, red light and a standard return instruction.
    /// No stacking, cooldown after the end, no punishment, no reveal, no lockdown.
    /// </summary>
    public sealed class AlarmState
    {
        public double DurationSeconds { get; set; } = 30;
        public double CooldownSeconds { get; set; } = 120;

        public bool Active { get; private set; }
        public double EndsAt { get; private set; }
        public double CooldownUntil { get; private set; }
        public bool FalseAlarm { get; private set; }

        public bool CanTrigger(double now) => !Active && now >= CooldownUntil;

        public bool TryTrigger(double now, bool falseAlarm = false)
        {
            if (!CanTrigger(now)) return false;
            Active = true;
            FalseAlarm = falseAlarm;
            EndsAt = now + DurationSeconds;
            return true;
        }

        /// <summary>Returns true when the alarm just ended.</summary>
        public bool Tick(double now)
        {
            if (!Active || now < EndsAt) return false;
            Active = false;
            CooldownUntil = now + CooldownSeconds;
            return true;
        }
    }

    public enum AttackKind : byte
    {
        Punch = 1,
        Push = 2,
        Baton = 3,
    }

    public enum AttackResult : byte
    {
        Hit = 0,
        KnockedOut = 1,
        OnCooldown = 2,
        OutOfRange = 3,
        TargetImmune = 4,
        NotAllowed = 5,
        Inactive = 6,
    }

    /// <summary>
    /// CMB-01 humorous combat: short disruption, never permanent. Knockout 2–5 s (DEFAULT 3.5 s), then 3 s protection
    /// against chain knockouts. Punches stack up to a knockout, the guard baton knocks out at once. No lives change here.
    /// </summary>
    public sealed class CombatRules
    {
        public float Range { get; set; } = 1.9f;
        public double PunchCooldown { get; set; } = 1.0;
        public double BatonCooldown { get; set; } = 4.0;
        public double KnockoutSeconds { get; set; } = 3.5;
        public double ImmunitySeconds { get; set; } = 3.0;
        public int PunchesToKnockout { get; set; } = 3;
        public double PunchWindowSeconds { get; set; } = 8.0;

        private readonly Dictionary<ushort, double> _cooldownUntil = new Dictionary<ushort, double>();
        private readonly Dictionary<ushort, double> _knockedOutUntil = new Dictionary<ushort, double>();
        private readonly Dictionary<ushort, double> _immuneUntil = new Dictionary<ushort, double>();
        private readonly Dictionary<ushort, List<double>> _recentHits = new Dictionary<ushort, List<double>>();

        public bool IsKnockedOut(ushort actorId, double now) => _knockedOutUntil.TryGetValue(actorId, out var until) && now < until;

        public AttackResult TryAttack(ushort attacker, Role attackerRole, bool attackerActive, ushort target, bool targetActive, AttackKind kind, float distance, double now)
        {
            if (!attackerActive || IsKnockedOut(attacker, now)) return AttackResult.Inactive;
            if (kind == AttackKind.Baton && attackerRole != Role.Guard) return AttackResult.NotAllowed;
            if (!targetActive || attacker == target) return AttackResult.Inactive;
            if (_cooldownUntil.TryGetValue(attacker, out var cd) && now < cd) return AttackResult.OnCooldown;
            if (distance > Range) return AttackResult.OutOfRange;

            _cooldownUntil[attacker] = now + (kind == AttackKind.Baton ? BatonCooldown : PunchCooldown);
            if (IsKnockedOut(target, now) || (_immuneUntil.TryGetValue(target, out var immune) && now < immune)) return AttackResult.TargetImmune;
            if (kind == AttackKind.Push) return AttackResult.Hit;

            var knockout = kind == AttackKind.Baton;
            if (!knockout)
            {
                if (!_recentHits.TryGetValue(target, out var hits)) _recentHits[target] = hits = new List<double>();
                hits.RemoveAll(t => now - t > PunchWindowSeconds);
                hits.Add(now);
                knockout = hits.Count >= PunchesToKnockout;
            }
            if (!knockout) return AttackResult.Hit;

            _recentHits.Remove(target);
            _knockedOutUntil[target] = now + KnockoutSeconds;
            _immuneUntil[target] = now + KnockoutSeconds + ImmunitySeconds;
            return AttackResult.KnockedOut;
        }

        /// <summary>Actors whose knockout ended since the last call.</summary>
        public List<ushort> CollectRecovered(double now)
        {
            var result = new List<ushort>();
            foreach (var pair in _knockedOutUntil) if (now >= pair.Value) result.Add(pair.Key);
            foreach (var id in result) _knockedOutUntil.Remove(id);
            return result;
        }

        public void Clear(ushort actorId)
        {
            _knockedOutUntil.Remove(actorId);
            _recentHits.Remove(actorId);
        }
    }

    public enum VoiceChannel : byte
    {
        None = 0,
        Lobby = 1,
        Inmates = 2,
        Guards = 3,
        Spectators = 4,
    }

    /// <summary>
    /// COM-01: three separate in-round channels (active inmates, active guards, spectators), no proximity voice,
    /// no cross-role chat. Between rounds everyone shares the lobby channel. The host routes; clients never pick.
    /// </summary>
    public static class VoiceRouting
    {
        public static VoiceChannel ChannelFor(bool inRound, Role role, TerminalState terminal)
        {
            if (!inRound) return VoiceChannel.Lobby;
            if (terminal == TerminalState.Disconnected) return VoiceChannel.None;
            if (terminal != TerminalState.None) return VoiceChannel.Spectators;
            switch (role)
            {
                case Role.Inmate: return VoiceChannel.Inmates;
                case Role.Guard: return VoiceChannel.Guards;
                default: return VoiceChannel.None;
            }
        }

        public static bool CanHear(VoiceChannel speaker, VoiceChannel listener) => speaker != VoiceChannel.None && speaker == listener;
    }

    public enum EventKind : byte
    {
        None = 0,
        CameraBroken = 1,
        ToiletClogged = 2,
        FalseAlarm = 3,
        PowerOutage = 4,
    }

    public struct ScheduledEvent
    {
        public EventKind Kind;
        public double Start;
        public double Duration;
        public int Target;
    }

    /// <summary>
    /// EVT-01 limited events: 0–3 small events, never overlapping, budget grows with the number of guards,
    /// never in the last minute and never decisive. Deterministic per seed (GEN-01 separate stream).
    /// </summary>
    public static class EventPlanner
    {
        public static List<ScheduledEvent> Plan(int seed, double roundSeconds, int guards, int cameraCount)
        {
            var rng = new Random(seed ^ 0x6a09e667);
            var budget = Math.Min(3, 1 + Math.Max(0, guards - 1) + rng.Next(0, 2));
            if (rng.NextDouble() < 0.15) budget = 0;
            var events = new List<ScheduledEvent>();
            var earliest = roundSeconds * 0.12;
            var latest = roundSeconds - 60;
            var kinds = new List<EventKind> { EventKind.CameraBroken, EventKind.ToiletClogged, EventKind.FalseAlarm, EventKind.PowerOutage };
            for (var attempt = 0; attempt < 40 && events.Count < budget; attempt++)
            {
                if (latest <= earliest) break;
                var start = earliest + rng.NextDouble() * (latest - earliest);
                var kind = kinds[rng.Next(kinds.Count)];
                var duration = kind == EventKind.PowerOutage ? 30 : kind == EventKind.FalseAlarm ? 0 : 90;
                if (events.Exists(e => Math.Abs(e.Start - start) < 75)) continue;
                if (kind == EventKind.CameraBroken && cameraCount == 0) continue;
                events.Add(new ScheduledEvent { Kind = kind, Start = start, Duration = duration, Target = kind == EventKind.CameraBroken ? rng.Next(cameraCount) : 0 });
                kinds.Remove(kind);
            }
            events.Sort((a, b) => a.Start.CompareTo(b.Start));
            return events;
        }
    }
}
