using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Npc;
using ProjectPrison.Domain.Results;
using ProjectPrison.Domain.Rules;
using ProjectPrison.Domain.Schedule;

namespace ProjectPrison.Tests.EditMode
{
    // RND-02, RND-03, QA-11
    public class ScheduleAndAccessTests
    {
        [Test]
        public void Schedule_FollowsGddWeights_AndScales()
        {
            var day = new DaySchedule(25 * 60);
            Assert.AreEqual(DayPhase.MorningRollCall, day.PhaseAt(0));
            Assert.AreEqual(DayPhase.Breakfast, day.PhaseAt(2 * 60 + 1));
            Assert.AreEqual(DayPhase.Work, day.PhaseAt(5 * 60 + 1));
            Assert.AreEqual(DayPhase.FreeTime, day.PhaseAt(13 * 60 + 1));
            Assert.AreEqual(DayPhase.Night, day.PhaseAt(21 * 60 + 1));
            Assert.AreEqual(DayPhase.Night, day.PhaseAt(99999));

            var short20 = new DaySchedule(20 * 60);
            Assert.AreEqual(20 * 60 * 2 / 25.0, short20.EndOf(0), 0.001);
            Assert.AreEqual(20 * 60, short20.EndOf(short20.Count - 1), 0.001);
        }

        [Test]
        public void Clock_StopsWhilePaused()
        {
            var clock = new MatchClock();
            clock.Advance(10);
            clock.Paused = true;
            clock.Advance(5);
            clock.Paused = false;
            clock.Advance(1);
            Assert.AreEqual(11, clock.ActiveElapsed, 0.0001);
        }

        [Test]
        public void AccessMatrix_KeySamples()
        {
            Assert.IsTrue(AccessPolicy.IsAllowed(DayPhase.Breakfast, ZoneKind.Canteen, -1, 0, JobAssignment.None));
            Assert.IsFalse(AccessPolicy.IsAllowed(DayPhase.Night, ZoneKind.Canteen, -1, 0, JobAssignment.Kitchen));
            Assert.IsFalse(AccessPolicy.IsAllowed(DayPhase.Work, ZoneKind.Workshop, -1, 0, JobAssignment.Kitchen));
            Assert.IsTrue(AccessPolicy.IsAllowed(DayPhase.Work, ZoneKind.Workshop, -1, 0, JobAssignment.Workshop));
            Assert.IsTrue(AccessPolicy.IsAllowed(DayPhase.Night, ZoneKind.Cell, 3, 3, JobAssignment.None));
            Assert.IsFalse(AccessPolicy.IsAllowed(DayPhase.Night, ZoneKind.Cell, 4, 3, JobAssignment.None));
            Assert.IsTrue(AccessPolicy.IsAllowed(DayPhase.FreeTime, ZoneKind.Cell, 4, 3, JobAssignment.None));
            foreach (var phase in DaySchedule.Order)
            {
                Assert.IsFalse(AccessPolicy.IsAllowed(phase, ZoneKind.Security, -1, 0, JobAssignment.Workshop));
                Assert.IsFalse(AccessPolicy.IsAllowed(phase, ZoneKind.EscapeArea, -1, 0, JobAssignment.None));
            }
        }

        private static List<PresenceSample> At(ZoneKind zone, bool exempt = false) => new List<PresenceSample>
        {
            new PresenceSample { ActorId = 7, Zone = zone, CellIndex = -1, OwnCellIndex = 0, Exempt = exempt },
        };

        [Test]
        public void Presence_RespectsGraceAndDwell_AndNeverSanctions()
        {
            var tracker = new PresenceTracker { GraceSeconds = 15, DwellSeconds = 3 };
            var events = new List<PresenceEvent>();
            // Phase starts at t=100; actor is in the workshop during breakfast (forbidden).
            for (var t = 100.0; t < 117.9; t += 0.5) tracker.Update(t, DayPhase.Breakfast, 100, At(ZoneKind.Workshop), events);
            Assert.IsEmpty(events, "Grace (15 s) + dwell (3 s) not over yet");
            tracker.Update(118.1, DayPhase.Breakfast, 100, At(ZoneKind.Workshop), events);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(PresenceEventKind.Started, events[0].Kind);
            Assert.AreEqual(ViolationType.UnauthorizedPresence, events[0].Type);

            tracker.Update(119, DayPhase.Breakfast, 100, At(ZoneKind.Canteen), events);
            Assert.AreEqual(PresenceEventKind.Ended, events[1].Kind);
        }

        [Test]
        public void Presence_EscapeAreaIsEscapeAttempt_ExemptActorsIgnored()
        {
            var tracker = new PresenceTracker { GraceSeconds = 0, DwellSeconds = 1 };
            var events = new List<PresenceEvent>();
            tracker.Update(0, DayPhase.FreeTime, -100, At(ZoneKind.EscapeArea, true), events);
            tracker.Update(5, DayPhase.FreeTime, -100, At(ZoneKind.EscapeArea, true), events);
            Assert.IsEmpty(events);
            tracker.Update(6, DayPhase.FreeTime, -100, At(ZoneKind.EscapeArea), events);
            tracker.Update(7.5, DayPhase.FreeTime, -100, At(ZoneKind.EscapeArea), events);
            Assert.AreEqual(ViolationType.EscapeAttempt, events.Single().Type);
        }

        [Test]
        public void RollCall_NeedsDwell_AndCanOnlyBeCheckedOnce()
        {
            var log = new RollCallLog { DwellSeconds = 2 };
            var onArea = new List<PresenceSample> { new PresenceSample { ActorId = 1, Zone = ZoneKind.RollCall } };
            log.Update(0, 0, DayPhase.MorningRollCall, onArea);
            log.Update(1, 0, DayPhase.MorningRollCall, onArea);
            Assert.IsFalse(log.WasPresent(0, 1));
            log.Update(2.1, 0, DayPhase.MorningRollCall, onArea);
            Assert.IsTrue(log.WasPresent(0, 1));
            Assert.IsTrue(log.TryMarkChecked(0));
            Assert.IsFalse(log.TryMarkChecked(0));
        }
    }

    // ITM-01, QA-17, QA-18
    public class ItemLedgerTests
    {
        [Test]
        public void SimultaneousPickUp_ProducesExactlyOneOwner()
        {
            var ledger = new ItemLedger();
            ledger.AddWorldItem(10, ItemKind.VentToken);
            Assert.IsTrue(ledger.TryPickUp(1, 10, out _));
            Assert.IsFalse(ledger.TryPickUp(2, 10, out _));
            Assert.IsTrue(ledger.Holds(1, ItemKind.VentToken));
            Assert.IsFalse(ledger.Holds(2, ItemKind.VentToken));
        }

        [Test]
        public void InventoryLimit_Drop_Confiscate_Install()
        {
            var ledger = new ItemLedger(5);
            for (ushort i = 1; i <= 6; i++) ledger.AddWorldItem(i, ItemKind.Broom);
            for (ushort i = 1; i <= 5; i++) Assert.IsTrue(ledger.TryPickUp(1, i, out _));
            Assert.IsFalse(ledger.TryPickUp(1, 6, out _), "Five slots");

            Assert.IsTrue(ledger.TryDrop(1, 2, out var dropped));
            Assert.AreEqual(ItemLocation.World, dropped.Location);
            Assert.IsTrue(ledger.TryPickUp(2, dropped.ItemId, out _), "Hand over by dropping");

            ledger.AddWorldItem(20, ItemKind.VentToken);
            ledger.TryPickUp(3, 20, out _);
            Assert.AreEqual(1, ledger.ForbiddenItemsOf(3).Count);
            Assert.IsTrue(ledger.TryConfiscate(20));
            Assert.IsFalse(ledger.TryConfiscate(20), "Exactly one location");
            Assert.AreEqual(0, ledger.ForbiddenItemsOf(3).Count);

            ledger.AddWorldItem(21, ItemKind.VentToken);
            ledger.TryPickUp(3, 21, out _);
            Assert.IsTrue(ledger.TryInstall(3, ItemKind.VentToken, out var installed));
            Assert.AreEqual(ItemLocation.Installed, installed.Location);
            Assert.IsFalse(ledger.Holds(3, ItemKind.VentToken));
        }

        [Test]
        public void EveryItem_HasExactlyOneLocation()
        {
            var ledger = new ItemLedger();
            for (ushort i = 1; i <= 20; i++) ledger.AddWorldItem(i, i % 3 == 0 ? ItemKind.VentToken : ItemKind.Tray);
            var rng = new System.Random(4);
            for (var step = 0; step < 2000; step++)
            {
                var actor = (ushort)rng.Next(1, 5);
                switch (rng.Next(4))
                {
                    case 0: ledger.TryPickUp(actor, (ushort)rng.Next(1, 21), out _); break;
                    case 1: ledger.TryDrop(actor, rng.Next(5), out _); break;
                    case 2: ledger.TryConfiscate((ushort)rng.Next(1, 21)); break;
                    case 3: ledger.TryInstall(actor, ItemKind.VentToken, out _); break;
                }
            }
            var inInventories = new HashSet<ushort>();
            for (ushort a = 1; a < 5; a++)
                foreach (var item in ledger.InventoryOf(a).Where(x => x != null))
                {
                    Assert.IsTrue(inInventories.Add(item.ItemId), "Item in two inventories");
                    Assert.AreEqual(ItemLocation.Inventory, item.Location);
                    Assert.AreEqual(a, item.OwnerActorId);
                }
            foreach (var item in ledger.Items)
                Assert.AreEqual(item.Location == ItemLocation.Inventory, inInventories.Contains(item.ItemId));
        }
    }

    // EVD-01, PEN-01, QA-08, QA-09, QA-10, QA-13
    public class DisciplineTests
    {
        private static SanctionContext GuardCtx() => new SanctionContext
        {
            InMatch = true, RequesterRole = Role.Guard, TargetTerminal = TerminalState.None, Distance = 1, MaxDistance = 4, CuffsAvailable = true,
        };

        [Test]
        public void UndiscoveredIncident_CannotCostLives()
        {
            var log = new DisciplineLog();
            log.RegisterInmate(5, 5);
            var incident = log.OpenIncident(5, ViolationType.UnauthorizedPresence, 0);
            Assert.IsEmpty(log.OpenEvidenceAgainst(5), "No evidence without discovery");
            var outcome = log.TryApplySanction(999, GuardCtx());
            Assert.AreEqual(SanctionResult.UnknownEvidence, outcome.Result);
            Assert.AreEqual(5, log.LivesOf(5));
            Assert.IsFalse(log.HasEvidence(incident.IncidentId));
        }

        [Test]
        public void DiscoveredIncident_SanctionedExactlyOnce_EvenByTwoGuards()
        {
            var log = new DisciplineLog();
            log.RegisterInmate(5, 5);
            var incident = log.OpenIncident(5, ViolationType.UnauthorizedPresence, 0);
            var evidence = log.Discover(incident.IncidentId, 100, EvidenceKind.Observation, 1);
            Assert.AreSame(evidence, log.Discover(incident.IncidentId, 101, EvidenceKind.Observation, 2), "One shared record");

            var first = log.TryApplySanction(evidence.EvidenceId, GuardCtx());
            var second = log.TryApplySanction(evidence.EvidenceId, GuardCtx());
            Assert.AreEqual(SanctionResult.Applied, first.Result);
            Assert.AreEqual(SanctionResult.AlreadySanctioned, second.Result);
            Assert.AreEqual(4, log.LivesOf(5));
            Assert.AreEqual(ConsequenceKind.Detention, first.Consequence);
        }

        [Test]
        public void NonGuard_OrInactiveTarget_IsRejected()
        {
            var log = new DisciplineLog();
            log.RegisterInmate(5, 5);
            var e = log.Discover(log.OpenIncident(5, ViolationType.Contraband, 0).IncidentId, 100, EvidenceKind.Search, 0);
            var ctx = GuardCtx();
            ctx.RequesterRole = Role.Inmate;
            Assert.AreEqual(SanctionResult.NotAGuard, log.TryApplySanction(e.EvidenceId, ctx).Result);
            ctx = GuardCtx();
            ctx.TargetTerminal = TerminalState.Escaped;
            Assert.AreEqual(SanctionResult.TargetInactive, log.TryApplySanction(e.EvidenceId, ctx).Result);
            ctx = GuardCtx();
            ctx.Distance = 10;
            Assert.AreEqual(SanctionResult.OutOfRange, log.TryApplySanction(e.EvidenceId, ctx).Result);
            Assert.AreEqual(5, log.LivesOf(5));
        }

        [Test]
        public void RoutineMiss_FirstWarning_ThenLife()
        {
            var log = new DisciplineLog();
            log.RegisterInmate(5, 5);
            var a = log.Discover(log.OpenIncident(5, ViolationType.RoutineMiss, 0).IncidentId, 100, EvidenceKind.RollCall, 0);
            var b = log.Discover(log.OpenIncident(5, ViolationType.RoutineMiss, 10).IncidentId, 100, EvidenceKind.RollCall, 10);
            var first = log.TryApplySanction(a.EvidenceId, GuardCtx());
            Assert.AreEqual(0, first.LivesLost);
            Assert.AreEqual(ConsequenceKind.Warning, first.Consequence);
            var second = log.TryApplySanction(b.EvidenceId, GuardCtx());
            Assert.AreEqual(1, second.LivesLost);
            Assert.AreEqual(ConsequenceKind.Detention, second.Consequence);
        }

        [Test]
        public void ContrabandRepeatedSearch_IsOneEpisode()
        {
            var log = new DisciplineLog();
            log.RegisterInmate(5, 5);
            var i1 = log.OpenOrGetContraband(5, 77, 0);
            var i2 = log.OpenOrGetContraband(5, 77, 5);
            Assert.AreSame(i1, i2);
        }

        [Test]
        public void LastLife_SetsExecutionPending_AndNoCuffsNeeded()
        {
            var log = new DisciplineLog();
            log.RegisterInmate(5, 2);
            var e = log.Discover(log.OpenIncident(5, ViolationType.EscapeAttempt, 0).IncidentId, 100, EvidenceKind.Observation, 0);
            var ctx = GuardCtx();
            ctx.CuffsAvailable = false;
            var outcome = log.TryApplySanction(e.EvidenceId, ctx);
            Assert.AreEqual(SanctionResult.Applied, outcome.Result, "Execution needs no transport in Phase 1");
            Assert.IsTrue(outcome.ExecutionPending);
            Assert.AreEqual(0, log.LivesOf(5));
        }

        [Test]
        public void DetentionWithoutFreeCuffs_IsRejectedBeforeAnyChange()
        {
            var log = new DisciplineLog();
            log.RegisterInmate(5, 5);
            var e = log.Discover(log.OpenIncident(5, ViolationType.UnauthorizedPresence, 0).IncidentId, 100, EvidenceKind.Observation, 0);
            var ctx = GuardCtx();
            ctx.CuffsAvailable = false;
            Assert.AreEqual(SanctionResult.NoFreeCuffs, log.TryApplySanction(e.EvidenceId, ctx).Result);
            Assert.AreEqual(5, log.LivesOf(5));
            Assert.AreEqual(1, log.OpenEvidenceAgainst(5).Count, "Still open for a later sanction");
        }
    }

    // PEN-02, QA-12
    public class CustodyTests
    {
        [Test]
        public void Cuff_Transport_Detain_Release_ReturnsCuffs()
        {
            var custody = new CustodyLog { CuffsPerGuard = 2, TransportTimeoutSeconds = 60 };
            Assert.IsTrue(custody.TryCuff(100, 5, 0, 15, false));
            Assert.IsFalse(custody.CanCuff(100), "One transport at a time");
            Assert.IsFalse(custody.TryCuff(100, 6, 0, 15, false));
            Assert.IsTrue(custody.TryDetain(5, 10, 1000));
            Assert.AreEqual(CustodyState.Detained, custody.StateOf(5));
            Assert.IsTrue(custody.CanCuff(100), "Cuffs back after detention starts");

            var released = new List<CustodyRelease>();
            custody.Tick(24, released);
            Assert.IsEmpty(released);
            custody.Tick(25, released);
            Assert.AreEqual(5, released.Single().ActorId);
            Assert.AreEqual(CustodyState.Free, custody.StateOf(5));
        }

        [Test]
        public void Free_AndTimeout_EndTransport()
        {
            var custody = new CustodyLog { TransportTimeoutSeconds = 60 };
            custody.TryCuff(100, 5, 0, 15, false);
            Assert.IsTrue(custody.TryFree(5));
            Assert.IsTrue(custody.CanCuff(100));

            custody.TryCuff(100, 6, 100, 15, false);
            var released = new List<CustodyRelease>();
            custody.Tick(160, released);
            Assert.IsTrue(released.Single().TransportTimedOut);
            Assert.AreEqual(CustodyState.Free, custody.StateOf(6));
        }

        [Test]
        public void Detention_NeverOutlastsRound()
        {
            var custody = new CustodyLog();
            custody.TryCuff(100, 5, 0, 45, true);
            custody.TryDetain(5, 90, 100);
            custody.TryGet(5, out var record);
            Assert.AreEqual(100, record.DetainedUntil, 0.001);
        }
    }

    // ESC-01..05, QA-19, QA-20
    public class EscapeRouteTests
    {
        [Test]
        public void Vent_InstallOpens_BlockIsTemporary_NoUsageCap()
        {
            var vent = new VentRoute();
            Assert.IsFalse(vent.IsOpen);
            Assert.AreEqual(RouteActionResult.Ok, vent.TryInstall());
            Assert.IsTrue(vent.IsOpen);
            for (var i = 0; i < 10; i++)
                Assert.AreEqual(ExitResult.Escaped, ExitRules.Validate(Role.Inmate, TerminalState.None, CustodyState.Free, vent.IsOpen), "No capacity");

            Assert.AreEqual(RouteActionResult.Ok, vent.TryBlock(100, 90));
            Assert.IsFalse(vent.IsOpen);
            Assert.AreEqual(ExitResult.RouteClosed, ExitRules.Validate(Role.Inmate, TerminalState.None, CustodyState.Free, vent.IsOpen));
            Assert.IsFalse(vent.Tick(150));
            Assert.IsTrue(vent.Tick(190));
            Assert.IsTrue(vent.IsOpen, "Installed token keeps the route ready after the block");
        }

        [Test]
        public void Coop_NeedsBothSwitchesWithinWindow()
        {
            var coop = new CoopRoute { SyncWindowSeconds = 3, OpenSeconds = 20 };
            coop.TryActivate(0, 10);
            Assert.AreEqual(RouteState.Preparing, coop.State);
            coop.TryActivate(1, 14);
            Assert.IsFalse(coop.IsOpen, "4 s apart is too late");
            coop.TryActivate(0, 15);
            Assert.IsTrue(coop.IsOpen);
            Assert.IsFalse(coop.Tick(34));
            Assert.IsTrue(coop.Tick(35.1));
            Assert.IsFalse(coop.IsOpen);

            coop.TryReset(40, 60);
            Assert.AreEqual(RouteActionResult.Blocked, coop.TryActivate(0, 41));
            coop.Tick(100);
            Assert.AreEqual(RouteState.Available, coop.State, "Cooperation possible again");
        }

        [Test]
        public void Exit_RejectsGuardsCuffedAndTerminal()
        {
            Assert.AreEqual(ExitResult.NotAnInmate, ExitRules.Validate(Role.Guard, TerminalState.None, CustodyState.Free, true));
            Assert.AreEqual(ExitResult.Restrained, ExitRules.Validate(Role.Inmate, TerminalState.None, CustodyState.Cuffed, true));
            Assert.AreEqual(ExitResult.Inactive, ExitRules.Validate(Role.Inmate, TerminalState.Escaped, CustodyState.Free, true));
        }
    }

    // NPC-02, WIN-01, RND-01, PEN-03
    public class NpcResultAndLifecycleTests
    {
        [Test]
        public void Personalities_CapProblematicNpcs()
        {
            for (var seed = 0; seed < 200; seed++)
            {
                var list = NpcPersonalityTable.Assign(15, new System.Random(seed));
                Assert.AreEqual(15, list.Count);
                Assert.LessOrEqual(list.Count(NpcPersonalityTable.IsProblematic), 3);
            }
        }

        [Test]
        public void ExecutionSequence_PausesBetweenPlayingStates()
        {
            var lifecycle = new MatchLifecycle();
            lifecycle.TryBeginLoading();
            lifecycle.TryBeginPlaying();
            Assert.IsTrue(lifecycle.TryBeginExecutionSequence());
            Assert.IsFalse(lifecycle.TryBeginExecutionSequence());
            Assert.IsTrue(lifecycle.TryEndExecutionSequence());
            Assert.IsTrue(lifecycle.TryBeginExecutionSequence());
            Assert.IsTrue(lifecycle.TryFinish(), "Last target eliminated during the sequence");
        }

        [Test]
        public void EarlyEnd_OnlyWithoutActiveHumanInmates_NpcEscapesDoNotCount()
        {
            var registry = new CharacterRegistry(1);
            registry.AddHuman(1, Role.Inmate, 1001, 10, 100, "A");
            registry.AddHuman(2, Role.Inmate, 1002, 11, 101, "B");
            registry.AddHuman(3, Role.Guard, 0, 12, 102, "G");
            registry.AddNpc(4, Role.Inmate, 1003);
            registry.TrySetTerminal(4, TerminalState.Escaped);
            registry.TrySetTerminal(1, TerminalState.Escaped);
            Assert.IsNull(RoundResultBuilder.EarlyEnd(registry), "B still active");
            registry.TrySetTerminal(2, TerminalState.ExecutionPending);
            Assert.IsNull(RoundResultBuilder.EarlyEnd(registry), "Wait for the pending sequence");
            registry.TrySetTerminal(2, TerminalState.Eliminated);
            Assert.AreEqual(RoundOutcome.Draw, RoundResultBuilder.EarlyEnd(registry), "1 human escaped, NPC escape ignored");

            var results = RoundResultBuilder.Build(registry);
            Assert.AreEqual(3, results.Count, "Only humans are listed");
            Assert.AreEqual(PersonalOutcome.Escaped, results.Single(r => r.Name == "A").Outcome);
            Assert.AreEqual(PersonalOutcome.Eliminated, results.Single(r => r.Name == "B").Outcome);
        }

        [Test]
        public void EarlyEnd_AllDisconnected_IsAborted()
        {
            var registry = new CharacterRegistry(1);
            registry.AddHuman(1, Role.Inmate, 1001, 10, 100, "A");
            registry.AddHuman(3, Role.Guard, 0, 12, 102, "G");
            registry.TrySetTerminal(1, TerminalState.Disconnected);
            Assert.AreEqual(RoundOutcome.Aborted, RoundResultBuilder.EarlyEnd(registry));
        }

        [Test]
        public void SoloDevLobby_AssignsPreferredRole()
        {
            var settings = new LobbySettings { DevAllowSolo = true };
            Assert.AreEqual(LobbyStartError.None, LobbyRules.ValidateStart(settings, 1, 1));
            var roles = RoleAssigner.Assign(new[] { new RoleCandidate(1, RolePreference.Guard) }, RoleAssignmentMode.Random, new System.Random(1), true);
            Assert.AreEqual(Role.Guard, roles[1]);
            roles = RoleAssigner.Assign(new[] { new RoleCandidate(1, RolePreference.None) }, RoleAssignmentMode.Random, new System.Random(1), true);
            Assert.AreEqual(Role.Inmate, roles[1]);
            Assert.AreEqual(LobbyStartError.TooFewPlayers, LobbyRules.ValidateStart(new LobbySettings(), 1, 1), "Off by default");
        }
    }
}
