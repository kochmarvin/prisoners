using System.Collections.Generic;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Lobby;

namespace ProjectPrison.Domain.Results
{
    /// <summary>Values are part of the wire format.</summary>
    public enum PersonalOutcome : byte
    {
        Remained = 0,
        Escaped = 1,
        Eliminated = 2,
        Disconnected = 3,
    }

    public struct PersonalResult
    {
        public string Name;
        public Role Role;
        public ushort PrisonerNumber;
        public PersonalOutcome Outcome;
    }

    /// <summary>ResultService (TEC-02): the real result is revealed only at the end of the round (ESC-07, WIN-01).</summary>
    public static class RoundResultBuilder
    {
        public static List<PersonalResult> Build(CharacterRegistry registry)
        {
            var result = new List<PersonalResult>();
            foreach (var binding in registry.Bindings)
            {
                registry.TryGetActor(binding.ActorId, out var actor);
                result.Add(new PersonalResult
                {
                    Name = binding.DisplayName,
                    Role = binding.Role,
                    PrisonerNumber = actor?.PrisonerNumber ?? 0,
                    Outcome = ToOutcome(actor?.Terminal ?? TerminalState.None),
                });
            }
            result.Sort((a, b) => a.Role != b.Role ? a.Role.CompareTo(b.Role) : string.CompareOrdinal(a.Name, b.Name));
            return result;
        }

        public static PersonalOutcome ToOutcome(TerminalState terminal)
        {
            switch (terminal)
            {
                case TerminalState.Escaped: return PersonalOutcome.Escaped;
                case TerminalState.Eliminated:
                case TerminalState.ExecutionPending: return PersonalOutcome.Eliminated;
                case TerminalState.Disconnected: return PersonalOutcome.Disconnected;
                default: return PersonalOutcome.Remained;
            }
        }

        public static int CountEscapedHumanInmates(CharacterRegistry registry)
        {
            var n = 0;
            foreach (var a in registry.Actors)
                if (a.IsHuman && a.Role == Role.Inmate && a.Terminal == TerminalState.Escaped) n++;
            return n;
        }

        /// <summary>RND-01: early end when no human inmate is active any more. Returns Aborted if nobody escaped or was eliminated (NET-04).</summary>
        public static RoundOutcome? EarlyEnd(CharacterRegistry registry)
        {
            var anyActive = false;
            var anyResolved = false;
            foreach (var a in registry.Actors)
            {
                if (!a.IsHuman || a.Role != Role.Inmate) continue;
                if (a.Terminal == TerminalState.None || a.Terminal == TerminalState.ExecutionPending) anyActive = true;
                else if (a.Terminal == TerminalState.Escaped || a.Terminal == TerminalState.Eliminated) anyResolved = true;
            }
            if (anyActive) return null;
            return anyResolved ? RoundOutcomeRules.Resolve(CountEscapedHumanInmates(registry)) : RoundOutcome.Aborted;
        }
    }
}
