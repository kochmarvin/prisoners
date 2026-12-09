using System;
using System.Collections.Generic;

namespace ProjectPrison.Domain.Npc
{
    /// <summary>NPC-02 personality types (Phase 1 subset). Assigned per round, never shown.</summary>
    public enum NpcPersonality : byte
    {
        RuleAbiding = 0,
        Lazy = 1,
        Nervous = 2,
        Rebellious = 3,
        Kleptomaniac = 4,
        EscapeWilling = 5,
    }

    /// <summary>Weighted tendencies, not scripts (NPC-02). Probabilities are per decision, DEFAULT values.</summary>
    public sealed class NpcTraits
    {
        public float SkipRollCallChance;
        public float ForbiddenDetourChance;
        public float PickUpChance;
        public float EscapeChance;
        public float MaxStartDelaySeconds;
        public float LookAroundChance;
    }

    public static class NpcPersonalityTable
    {
        private static readonly Dictionary<NpcPersonality, NpcTraits> Traits = new Dictionary<NpcPersonality, NpcTraits>
        {
            { NpcPersonality.RuleAbiding, new NpcTraits { SkipRollCallChance = 0.02f, ForbiddenDetourChance = 0.02f, PickUpChance = 0f, MaxStartDelaySeconds = 4f, LookAroundChance = 0.05f } },
            { NpcPersonality.Lazy, new NpcTraits { SkipRollCallChance = 0.35f, ForbiddenDetourChance = 0.05f, PickUpChance = 0f, MaxStartDelaySeconds = 20f, LookAroundChance = 0.05f } },
            { NpcPersonality.Nervous, new NpcTraits { SkipRollCallChance = 0.05f, ForbiddenDetourChance = 0.05f, PickUpChance = 0f, MaxStartDelaySeconds = 6f, LookAroundChance = 0.6f } },
            { NpcPersonality.Rebellious, new NpcTraits { SkipRollCallChance = 0.2f, ForbiddenDetourChance = 0.35f, PickUpChance = 0.03f, MaxStartDelaySeconds = 12f, LookAroundChance = 0.1f } },
            { NpcPersonality.Kleptomaniac, new NpcTraits { SkipRollCallChance = 0.08f, ForbiddenDetourChance = 0.1f, PickUpChance = 0.15f, MaxStartDelaySeconds = 8f, LookAroundChance = 0.3f } },
            { NpcPersonality.EscapeWilling, new NpcTraits { SkipRollCallChance = 0.1f, ForbiddenDetourChance = 0.15f, PickUpChance = 0.05f, EscapeChance = 0.25f, MaxStartDelaySeconds = 8f, LookAroundChance = 0.3f } },
        };

        // Weights for the random pick (sum 100).
        private static readonly (NpcPersonality type, int weight)[] Weights =
        {
            (NpcPersonality.RuleAbiding, 45), (NpcPersonality.Lazy, 20), (NpcPersonality.Nervous, 12),
            (NpcPersonality.Rebellious, 10), (NpcPersonality.Kleptomaniac, 8), (NpcPersonality.EscapeWilling, 5),
        };

        public static NpcTraits Get(NpcPersonality personality) => Traits[personality];

        public static bool IsProblematic(NpcPersonality p) => p == NpcPersonality.Rebellious || p == NpcPersonality.Kleptomaniac || p == NpcPersonality.EscapeWilling;

        /// <summary>
        /// NPC-02: weighted personalities with a cap on problematic NPCs so small lobbies are not overloaded.
        /// The cap is roughly one problematic NPC per four NPCs, at least one.
        /// </summary>
        public static List<NpcPersonality> Assign(int count, Random rng)
        {
            var maxProblematic = Math.Max(1, count / 4);
            var problematic = 0;
            var result = new List<NpcPersonality>(count);
            for (var i = 0; i < count; i++)
            {
                var pick = Pick(rng);
                if (IsProblematic(pick))
                {
                    if (problematic >= maxProblematic) pick = NpcPersonality.RuleAbiding;
                    else problematic++;
                }
                result.Add(pick);
            }
            return result;
        }

        private static NpcPersonality Pick(Random rng)
        {
            var roll = rng.Next(100);
            foreach (var (type, weight) in Weights)
            {
                if (roll < weight) return type;
                roll -= weight;
            }
            return NpcPersonality.RuleAbiding;
        }
    }
}
