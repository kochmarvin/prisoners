using System;
using System.Collections.Generic;
using ProjectPrison.Domain.Lobby;

namespace ProjectPrison.Domain.Characters
{
    public readonly struct HumanSeat
    {
        public readonly ulong ConnectionId;
        public readonly ulong PlayerId;
        public readonly string DisplayName;
        public readonly Role Role;

        public HumanSeat(ulong connectionId, ulong playerId, string displayName, Role role)
        {
            ConnectionId = connectionId;
            PlayerId = playerId;
            DisplayName = displayName;
            Role = role;
        }
    }

    /// <summary>Host-internal spawn plan for one actor. Converted to a public proxy without IsHuman/controller data.</summary>
    public sealed class ActorSpawnPlan
    {
        public ushort ActorId;
        public Role Role;
        public bool IsHuman;
        public HumanSeat Seat;
        public ushort PrisonerNumber;
        public byte AppearanceIndex;
        public int SpawnSlot;
    }

    /// <summary>
    /// Phase 0 subset of the RoundGenerator (GEN-01, LOB-03): creates in-world identities.
    /// Humans and NPC inmates share one pool for prisoner numbers, appearance and spawn slots,
    /// and the spawn order is shuffled so the network spawn order does not mark humans (NET-02).
    /// </summary>
    public static class RoundCastGenerator
    {
        public const int InmateAppearanceCount = 250;
        public const int GuardAppearanceCount = 250;

        public static List<ActorSpawnPlan> Generate(int seed, IReadOnlyList<HumanSeat> humans, int npcInmates, int inmateSpawnSlots, int guardSpawnSlots)
        {
            if (humans == null) throw new ArgumentNullException(nameof(humans));
            if (npcInmates < 0) throw new ArgumentOutOfRangeException(nameof(npcInmates));

            var rng = new Random(seed);
            var plans = new List<ActorSpawnPlan>();

            foreach (var seat in humans)
            {
                plans.Add(new ActorSpawnPlan { Role = seat.Role, IsHuman = true, Seat = seat });
            }
            for (var i = 0; i < npcInmates; i++)
            {
                plans.Add(new ActorSpawnPlan { Role = Role.Inmate, IsHuman = false });
            }

            var actorIds = UniqueNumbers(rng, plans.Count, 1, ushort.MaxValue);
            var inmateCount = 0;
            foreach (var p in plans) if (p.Role == Role.Inmate) inmateCount++;
            var prisonerNumbers = UniqueNumbers(rng, inmateCount, 1000, 10000);
            var inmateSlots = SlotSequence(rng, inmateCount, inmateSpawnSlots);
            var guardCount = plans.Count - inmateCount;
            var guardSlots = SlotSequence(rng, guardCount, guardSpawnSlots);

            // Identities are drawn in a shuffled order so the order humans were added has no influence.
            var drawOrder = new List<ActorSpawnPlan>(plans);
            RoleAssigner.Shuffle(drawOrder, rng);
            int inmateIndex = 0, guardIndex = 0;
            for (var i = 0; i < drawOrder.Count; i++)
            {
                var plan = drawOrder[i];
                plan.ActorId = (ushort)actorIds[i];
                if (plan.Role == Role.Inmate)
                {
                    plan.PrisonerNumber = (ushort)prisonerNumbers[inmateIndex];
                    plan.SpawnSlot = inmateSlots[inmateIndex];
                    plan.AppearanceIndex = (byte)rng.Next(InmateAppearanceCount);
                    inmateIndex++;
                }
                else
                {
                    plan.PrisonerNumber = 0;
                    plan.SpawnSlot = guardSlots[guardIndex];
                    plan.AppearanceIndex = (byte)rng.Next(GuardAppearanceCount);
                    guardIndex++;
                }
            }

            // Final spawn order: shuffled independently of the draw order.
            RoleAssigner.Shuffle(plans, rng);
            return plans;
        }

        private static List<int> UniqueNumbers(Random rng, int count, int minInclusive, int maxExclusive)
        {
            if (maxExclusive - minInclusive < count) throw new InvalidOperationException("Number range too small.");
            var used = new HashSet<int>();
            var result = new List<int>(count);
            while (result.Count < count)
            {
                var n = rng.Next(minInclusive, maxExclusive);
                if (used.Add(n)) result.Add(n);
            }
            return result;
        }

        /// <summary>Spreads actors over the available slots; slots repeat only when there are more actors than slots.</summary>
        private static List<int> SlotSequence(Random rng, int count, int slotCount)
        {
            var result = new List<int>(count);
            if (count == 0) return result;
            if (slotCount <= 0) throw new InvalidOperationException("No spawn slots available.");
            var round = new List<int>(slotCount);
            while (result.Count < count)
            {
                round.Clear();
                for (var s = 0; s < slotCount; s++) round.Add(s);
                RoleAssigner.Shuffle(round, rng);
                for (var s = 0; s < round.Count && result.Count < count; s++) result.Add(round[s]);
            }
            return result;
        }
    }
}
