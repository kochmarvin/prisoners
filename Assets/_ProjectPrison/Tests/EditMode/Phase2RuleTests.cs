using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Records;
using ProjectPrison.Domain.Security;

namespace ProjectPrison.Tests.EditMode
{
    // GEN-01, ESC-01..05
    public class RoutePlanningTests
    {
        [Test]
        public void Selection_ScalesWithLobby_AlwaysHasSoloRoute_IsDeterministic()
        {
            for (var seed = 0; seed < 1000; seed++)
            {
                foreach (var humans in new[] { 4, 6, 8 })
                {
                    var routes = RoutePlanner.Select(seed, humans);
                    RoutePlanner.TargetRange(humans, out var min, out var max);
                    Assert.That(routes.Count, Is.InRange(min, max));
                    Assert.IsTrue(routes.Any(RoutePlanner.IsSolo), "At least one solo route");
                    Assert.AreEqual(routes.Count, routes.Distinct().Count());
                    CollectionAssert.AreEqual(routes, RoutePlanner.Select(seed, humans), "Same seed, same plan (QA-22)");
                }
            }
        }

        [Test]
        public void Selection_VariesAcrossSeeds()
        {
            var distinct = new HashSet<string>();
            for (var seed = 0; seed < 50; seed++) distinct.Add(string.Join(",", RoutePlanner.Select(seed, 4)));
            Assert.Greater(distinct.Count, 3, "Different seeds give different route sets");
        }

        [Test]
        public void Gate_OpensOnlyInWindow_GuardClosesCurrentWindowOnly()
        {
            var gate = new GateRoute();
            gate.AddWindow(100, 40);
            gate.AddWindow(300, 40);
            Assert.IsFalse(gate.Tick(50));
            Assert.IsFalse(gate.IsOpen);
            gate.Tick(110);
            Assert.IsTrue(gate.IsOpen);
            Assert.AreEqual(RouteActionResult.Ok, gate.TryClose(115));
            gate.Tick(116);
            Assert.IsFalse(gate.IsOpen);
            gate.Tick(200);
            Assert.AreEqual(RouteState.Available, gate.State);
            gate.Tick(305);
            Assert.IsTrue(gate.IsOpen, "Next window opens again");
            Assert.AreEqual(RouteActionResult.WrongState, new GateRoute().TryClose(10), "Nothing to close outside a window");
        }

        [Test]
        public void UnavailableRoutes_CannotBeUsed()
        {
            var maint = new TokenRoute();
            maint.MarkUnavailable();
            Assert.AreEqual(RouteActionResult.WrongState, maint.TryInstall());
            Assert.IsFalse(maint.IsOpen);
            var coop = new CoopRoute();
            coop.MarkUnavailable();
            Assert.AreEqual(RouteActionResult.WrongState, coop.TryActivate(0, 1));
            var gate = new GateRoute();
            gate.MarkUnavailable();
            gate.AddWindow(0, 100);
            gate.Tick(10);
            Assert.IsFalse(gate.IsOpen);
        }
    }

    // GRD-03, CMB-01, COM-01, EVT-01
    public class SecurityRuleTests
    {
        [Test]
        public void Alarm_NoStacking_Cooldown()
        {
            var alarm = new AlarmState { DurationSeconds = 30, CooldownSeconds = 120 };
            Assert.IsTrue(alarm.TryTrigger(10));
            Assert.IsFalse(alarm.TryTrigger(15), "No stacking");
            Assert.IsFalse(alarm.Tick(39));
            Assert.IsTrue(alarm.Tick(40));
            Assert.IsFalse(alarm.TryTrigger(100), "Cooldown");
            Assert.IsTrue(alarm.TryTrigger(161));
        }

        [Test]
        public void Combat_PunchesStackToKnockout_BatonKnocksOut_ImmunityPreventsStunlock()
        {
            var combat = new CombatRules();
            Assert.AreEqual(AttackResult.Hit, combat.TryAttack(1, Role.Inmate, true, 2, true, AttackKind.Punch, 1f, 0));
            Assert.AreEqual(AttackResult.OnCooldown, combat.TryAttack(1, Role.Inmate, true, 2, true, AttackKind.Punch, 1f, 0.5));
            Assert.AreEqual(AttackResult.Hit, combat.TryAttack(1, Role.Inmate, true, 2, true, AttackKind.Punch, 1f, 1.1));
            Assert.AreEqual(AttackResult.KnockedOut, combat.TryAttack(1, Role.Inmate, true, 2, true, AttackKind.Punch, 1f, 2.2));
            Assert.IsTrue(combat.IsKnockedOut(2, 3));
            Assert.AreEqual(AttackResult.TargetImmune, combat.TryAttack(3, Role.Guard, true, 2, true, AttackKind.Baton, 1f, 4), "Already down");
            Assert.AreEqual(AttackResult.TargetImmune, combat.TryAttack(3, Role.Guard, true, 2, true, AttackKind.Baton, 1f, 8.5), "Protection after recovery");
            Assert.AreEqual(1, combat.CollectRecovered(6).Count);
            Assert.AreEqual(AttackResult.KnockedOut, combat.TryAttack(3, Role.Guard, true, 2, true, AttackKind.Baton, 1f, 13));

            Assert.AreEqual(AttackResult.NotAllowed, combat.TryAttack(4, Role.Inmate, true, 5, true, AttackKind.Baton, 1f, 0), "Baton is guard equipment");
            Assert.AreEqual(AttackResult.OutOfRange, combat.TryAttack(6, Role.Inmate, true, 5, true, AttackKind.Punch, 3f, 0));
            Assert.AreEqual(AttackResult.Inactive, combat.TryAttack(2, Role.Inmate, true, 5, true, AttackKind.Punch, 1f, 14), "Knocked out actors cannot attack");
        }

        [Test]
        public void Voice_ChannelsAreRoleSeparated()
        {
            Assert.AreEqual(VoiceChannel.Inmates, VoiceRouting.ChannelFor(true, Role.Inmate, TerminalState.None));
            Assert.AreEqual(VoiceChannel.Guards, VoiceRouting.ChannelFor(true, Role.Guard, TerminalState.None));
            Assert.AreEqual(VoiceChannel.Spectators, VoiceRouting.ChannelFor(true, Role.Inmate, TerminalState.Escaped));
            Assert.AreEqual(VoiceChannel.Spectators, VoiceRouting.ChannelFor(true, Role.Inmate, TerminalState.Eliminated));
            Assert.AreEqual(VoiceChannel.None, VoiceRouting.ChannelFor(true, Role.Inmate, TerminalState.Disconnected));
            Assert.AreEqual(VoiceChannel.Lobby, VoiceRouting.ChannelFor(false, Role.Guard, TerminalState.None));
            Assert.IsFalse(VoiceRouting.CanHear(VoiceChannel.Inmates, VoiceChannel.Guards), "No cross-role voice");
            Assert.IsFalse(VoiceRouting.CanHear(VoiceChannel.Spectators, VoiceChannel.Inmates), "Spectators never reach active players");
            Assert.IsTrue(VoiceRouting.CanHear(VoiceChannel.Guards, VoiceChannel.Guards));
        }

        [Test]
        public void Events_LimitedBudget_NoOverlap_NotAtTheEnd()
        {
            for (var seed = 0; seed < 500; seed++)
            {
                var plan = EventPlanner.Plan(seed, 1500, 1, 4);
                Assert.LessOrEqual(plan.Count, 3);
                for (var i = 1; i < plan.Count; i++) Assert.GreaterOrEqual(plan[i].Start - plan[i - 1].Start, 75);
                Assert.IsTrue(plan.All(e => e.Start <= 1500 - 60));
                Assert.AreEqual(plan.Count, plan.Select(e => e.Kind).Distinct().Count(), "Not the same event twice");
            }
        }
    }

    // INV-01, QA-24
    public class RecordTests
    {
        private static List<RecordSubject> Subjects(int humans, int npcs)
        {
            var list = new List<RecordSubject>();
            for (var i = 0; i < humans + npcs; i++)
                list.Add(new RecordSubject { ActorId = (ushort)(100 + i), PrisonerNumber = (ushort)(1000 + i * 7), Cell = i % 24, Job = JobAssignment.Kitchen, IsHuman = i < humans });
            return list;
        }

        [Test]
        public void SomeSeedsHaveNoClue_ClueOnlyOnHumans_AndOnlyWithBothReferences()
        {
            int withoutClue = 0, withClue = 0;
            for (var seed = 0; seed < 400; seed++)
            {
                var subjects = Subjects(3, 15);
                var set = RecordGenerator.Generate(seed, subjects);
                var matches = set.Records.Where(r => RecordGenerator.MatchesClue(r, set.Register.Single(e => e.PrisonerNumber == r.PrisonerNumber))).ToList();
                foreach (var m in matches) Assert.IsTrue(subjects.Single(s => s.ActorId == m.ActorId).IsHuman, "A full clue always points to a human");
                Assert.AreEqual(matches.Count, set.HostAnomalies.Count(kv => kv.Value == AnomalyKind.IdentityClue));
                if (matches.Count == 0) withoutClue++; else withClue++;
                Assert.LessOrEqual(matches.Count, 2);
            }
            Assert.That(withoutClue / 400.0, Is.InRange(0.25, 0.45), "About 35 % of rounds without clue");
            Assert.Greater(withClue, 0);
        }

        [Test]
        public void HalfMatchesAndHarmlessErrors_AppearOnNpcs()
        {
            var npcHalfMatches = 0;
            for (var seed = 0; seed < 200; seed++)
            {
                var subjects = Subjects(3, 15);
                var set = RecordGenerator.Generate(seed, subjects);
                foreach (var r in set.Records)
                {
                    var entry = set.Register.Single(e => e.PrisonerNumber == r.PrisonerNumber);
                    var half = (r.Remark == RecordGenerator.ClueRemark) ^ (entry.Status == RecordGenerator.ClueStatus);
                    if (half && !subjects.Single(s => s.ActorId == r.ActorId).IsHuman) npcHalfMatches++;
                }
            }
            Assert.Greater(npcHalfMatches, 50, "A single reference alone is not proof");
        }

        [Test]
        public void Records_ContainNoHiddenFlags_AndAreDeterministic()
        {
            var a = RecordGenerator.Generate(7, Subjects(3, 15));
            var b = RecordGenerator.Generate(7, Subjects(3, 15));
            Assert.AreEqual(a.Records.Select(r => r.Name + r.Remark + r.DisplayedCell), b.Records.Select(r => r.Name + r.Remark + r.DisplayedCell));
            var fields = typeof(InmateRecord).GetFields().Select(f => f.Name.ToLowerInvariant());
            Assert.IsFalse(fields.Any(f => f.Contains("human") || f.Contains("anomaly")), "Displayed record type has no identity fields");
        }
    }

    // ITM-01, QA-18
    public class InventoryExchangeTests
    {
        [Test]
        public void Hide_IsInvisibleToSearch_AnyoneCanRetrieve()
        {
            var ledger = new ItemLedger();
            ledger.AddWorldItem(1, ItemKind.MaintToken);
            ledger.TryPickUp(10, 1, out var slot);
            Assert.IsTrue(ledger.TryHide(10, slot, 3, out _));
            Assert.IsEmpty(ledger.ForbiddenItemsOf(10), "Hidden items are not in the inventory");
            Assert.AreEqual(1, ledger.ItemsInStash(3).Count);
            Assert.IsTrue(ledger.TryTakeFromStash(20, 3, out var taken));
            Assert.AreEqual(20, taken.OwnerActorId);
            Assert.IsEmpty(ledger.ItemsInStash(3));
        }

        [Test]
        public void Give_AndSteal_KeepExactlyOneOwner()
        {
            var ledger = new ItemLedger(2);
            ledger.AddWorldItem(1, ItemKind.Tray);
            ledger.AddWorldItem(2, ItemKind.Broom);
            ledger.AddWorldItem(3, ItemKind.VentToken);
            ledger.TryPickUp(10, 1, out var s1);
            Assert.IsTrue(ledger.TryGive(10, s1, 20, out _));
            Assert.IsFalse(ledger.Holds(10, ItemKind.Tray));
            Assert.IsTrue(ledger.Holds(20, ItemKind.Tray));

            ledger.TryPickUp(20, 2, out _);
            Assert.IsFalse(ledger.TryGive(10, 0, 20, out _), "Nothing in that slot");
            ledger.TryPickUp(30, 3, out var s3);
            Assert.IsFalse(ledger.TryGive(30, s3, 20, out _), "Receiver full");

            Assert.IsTrue(ledger.TrySteal(30, 20, new System.Random(1), out var stolen) || !ledger.HasFreeSlot(30));
            var owners = ledger.Items.Where(i => i.Location == ItemLocation.Inventory).GroupBy(i => i.ItemId).All(g => g.Count() == 1);
            Assert.IsTrue(owners);
        }
    }
}
