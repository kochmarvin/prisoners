using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Lobby;

namespace ProjectPrison.Tests.EditMode
{
    // NET-02, INF-01, INF-02, INM-02, LOB-03, QA-06, QA-07 (domain part)
    public class IdentityPrivacyTests
    {
        // Connection 0 is the host (guard), 1-3 are inmates.
        private static readonly HumanSeat[] Seats =
        {
            new HumanSeat(0, 100, "Host", Role.Guard),
            new HumanSeat(1, 101, "Ana", Role.Inmate),
            new HumanSeat(2, 102, "Ben", Role.Inmate),
            new HumanSeat(3, 103, "Cem", Role.Inmate),
        };

        private static CharacterRegistry BuildRegistry(int seed, IReadOnlyList<HumanSeat> seats, int npcs)
        {
            var plans = RoundCastGenerator.Generate(seed, seats, npcs, 12, 2);
            var registry = new CharacterRegistry(1);
            foreach (var p in plans)
            {
                if (p.IsHuman) registry.AddHuman(p.ActorId, p.Role, p.PrisonerNumber, p.Seat.ConnectionId, p.Seat.PlayerId, p.Seat.DisplayName);
                else registry.AddNpc(p.ActorId, p.Role, p.PrisonerNumber);
            }
            return registry;
        }

        [Test]
        public void Guard_ReceivesNoInmateMapping()
        {
            var registry = BuildRegistry(42, Seats, 8);
            var guardView = VisibilityPolicy.TeamFor(registry, 0);
            Assert.IsEmpty(guardView, "Solo guard has no teammates and must not learn which inmates are human");
        }

        [Test]
        public void Guards_SeeOnlyGuardTeammates()
        {
            var seats = new List<HumanSeat>(Seats) { new HumanSeat(4, 104, "Dan", Role.Guard) };
            var registry = BuildRegistry(7, seats, 8);
            var view = VisibilityPolicy.TeamFor(registry, 0);
            Assert.AreEqual(1, view.Count);
            Assert.IsTrue(registry.TryGetActor(view[0].ActorId, out var actor));
            Assert.AreEqual(Role.Guard, actor.Role);
        }

        [Test]
        public void Inmate_SeesOtherHumanInmates_ButNoNpcs()
        {
            var registry = BuildRegistry(42, Seats, 8);
            var view = VisibilityPolicy.TeamFor(registry, 1);
            CollectionAssert.AreEquivalent(new[] { "Ben", "Cem" }, view.Select(e => e.DisplayName));
            foreach (var entry in view)
            {
                Assert.IsTrue(registry.TryGetActor(entry.ActorId, out var actor));
                Assert.IsTrue(actor.IsHuman);
                Assert.AreEqual(Role.Inmate, actor.Role);
            }
        }

        [Test]
        public void UnknownConnection_ReceivesNothing()
        {
            var registry = BuildRegistry(42, Seats, 8);
            Assert.IsEmpty(VisibilityPolicy.TeamFor(registry, 99));
        }

        [Test]
        public void TerminalActors_DropOutOfTeamViews()
        {
            var registry = BuildRegistry(42, Seats, 8);
            Assert.IsTrue(registry.TryGetBinding(2, out var ben));
            Assert.IsTrue(registry.TrySetTerminal(ben.ActorId, TerminalState.Disconnected));
            CollectionAssert.AreEquivalent(new[] { "Cem" }, VisibilityPolicy.TeamFor(registry, 1).Select(e => e.DisplayName));
            Assert.IsEmpty(VisibilityPolicy.TeamFor(registry, 2), "A disconnected player gets no team data");
            CollectionAssert.AreEquivalent(new ulong[] { 1, 3 }, VisibilityPolicy.AffectedTeamViewers(registry, ben.ActorId));
        }

        [Test]
        public void TerminalState_IsIrreversible()
        {
            var registry = BuildRegistry(42, Seats, 0);
            registry.TryGetBinding(1, out var ana);
            Assert.IsTrue(registry.TrySetTerminal(ana.ActorId, TerminalState.Escaped));
            Assert.IsFalse(registry.TrySetTerminal(ana.ActorId, TerminalState.Disconnected));
            Assert.IsFalse(registry.TrySetTerminal(ana.ActorId, TerminalState.Eliminated));
            registry.TryGetActor(ana.ActorId, out var actor);
            Assert.AreEqual(TerminalState.Escaped, actor.Terminal);
        }

        [Test]
        public void CastGenerator_IsDeterministicPerSeed()
        {
            var a = RoundCastGenerator.Generate(1234, Seats, 8, 12, 2);
            var b = RoundCastGenerator.Generate(1234, Seats, 8, 12, 2);
            Assert.AreEqual(a.Count, b.Count);
            for (var i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].ActorId, b[i].ActorId);
                Assert.AreEqual(a[i].IsHuman, b[i].IsHuman);
                Assert.AreEqual(a[i].PrisonerNumber, b[i].PrisonerNumber);
                Assert.AreEqual(a[i].SpawnSlot, b[i].SpawnSlot);
            }
        }

        [Test]
        public void CastGenerator_IdsAndPrisonerNumbersUnique_GuardsHaveNoNumber()
        {
            for (var seed = 0; seed < 200; seed++)
            {
                var plans = RoundCastGenerator.Generate(seed, Seats, 15, 12, 2);
                Assert.AreEqual(plans.Count, plans.Select(p => p.ActorId).Distinct().Count());
                var inmates = plans.Where(p => p.Role == Role.Inmate).ToList();
                Assert.AreEqual(inmates.Count, inmates.Select(p => p.PrisonerNumber).Distinct().Count());
                Assert.IsTrue(inmates.All(p => p.PrisonerNumber >= 1000 && p.PrisonerNumber < 10000));
                Assert.IsTrue(plans.Where(p => p.Role == Role.Guard).All(p => p.PrisonerNumber == 0));
            }
        }

        [Test]
        public void CastGenerator_SpawnOrderDoesNotMarkHumans()
        {
            // Over many seeds, humans must not systematically occupy the first spawn positions.
            var humanInFirstThree = 0;
            const int rounds = 2000;
            for (var seed = 0; seed < rounds; seed++)
            {
                var plans = RoundCastGenerator.Generate(seed, Seats, 12, 12, 2);
                var inmatesInOrder = plans.Where(p => p.Role == Role.Inmate).ToList();
                humanInFirstThree += inmatesInOrder.Take(3).Count(p => p.IsHuman);
            }
            // 3 humans among 15 inmates: expected 3 * 3/15 = 0.6 per round.
            var average = humanInFirstThree / (double)rounds;
            Assert.That(average, Is.InRange(0.5, 0.7), $"Average humans in first three inmate spawns: {average}");
        }

        [Test]
        public void CastGenerator_ActorIdsDoNotRevealHumans()
        {
            // Humans should not cluster at low or high ActorIds.
            double humanRankSum = 0;
            const int rounds = 2000;
            for (var seed = 0; seed < rounds; seed++)
            {
                var inmates = RoundCastGenerator.Generate(seed, Seats, 12, 12, 2)
                    .Where(p => p.Role == Role.Inmate).OrderBy(p => p.ActorId).ToList();
                for (var rank = 0; rank < inmates.Count; rank++)
                    if (inmates[rank].IsHuman) humanRankSum += rank / (double)(inmates.Count - 1);
            }
            var averageRank = humanRankSum / (rounds * 3);
            Assert.That(averageRank, Is.InRange(0.45, 0.55), $"Average normalised ActorId rank of humans: {averageRank}");
        }
    }
}
