using System;
using System.Collections.Generic;
using System.Linq;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Records;
using ProjectPrison.Domain.Rules;
using ProjectPrison.Domain.Schedule;
using ProjectPrison.Domain.Security;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.World;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.Services.Round
{
    /// <summary>
    /// Phase 2 host systems: route subset and gate windows (GEN-01, ESC), alarm (GRD-03), combat (CMB-01),
    /// item exchange, theft and stashes (ITM-01), records (INV-01), cameras (GRD-02), events (EVT-01), voice relay (COM-01).
    /// </summary>
    public sealed partial class ServerMatch
    {
        public const string DoorMainGate = "MainGate";
        public const string DoorMaint = "MaintDoor";

        private const float CameraTerminalReach = 3.2f;
        private const double GateWindowSeconds = 40;
        private const double AnnounceLead = 20;

        /// <summary>Development and tests: fixed route set instead of the seeded subset. Null = normal selection.</summary>
        public RouteId[] DevForcedRoutes { get; set; }
        /// <summary>Development and tests: no random events (camera failure, power outage, ...).</summary>
        public bool DevDisableEvents { get; set; }

        public int VoiceFramesRelayed { get; private set; }
        public int VoiceFramesDropped { get; private set; }

        // ---------------------------------------------------------------- setup

        private void InitPhase2(RoundContext round, int humans, int guards)
        {
            round.ActiveRoutes = DevForcedRoutes != null ? DevForcedRoutes.ToList() : RoutePlanner.Select(round.Seed, Math.Max(4, humans));
            if (!round.ActiveRoutes.Contains(RouteId.Vent)) round.Vent.MarkUnavailable();
            if (!round.ActiveRoutes.Contains(RouteId.Coop)) round.Coop.MarkUnavailable();
            if (!round.ActiveRoutes.Contains(RouteId.Maint)) round.Maint.MarkUnavailable();
            if (!round.ActiveRoutes.Contains(RouteId.Gate)) round.Gate.MarkUnavailable();
            else
            {
                // Two announced delivery windows: during work time and during free time.
                foreach (var phase in new[] { DayPhase.Work, DayPhase.FreeTime })
                {
                    var index = Array.IndexOf(DaySchedule.Order, phase);
                    var start = round.Schedule.StartOf(index);
                    var length = round.Schedule.EndOf(index) - start;
                    round.Gate.AddWindow(start + length * (0.25 + 0.4 * round.Rng.NextDouble()), Math.Min(GateWindowSeconds, length * 0.5));
                }
            }

            var subjects = new List<RecordSubject>();
            foreach (var rt in round.Runtime.Values)
            {
                if (rt.Role != Role.Inmate) continue;
                subjects.Add(new RecordSubject
                {
                    ActorId = rt.Id, PrisonerNumber = rt.Record.PrisonerNumber, Cell = rt.Cell, Job = rt.Job,
                    Appearance = 0, IsHuman = rt.Record.IsHuman,
                });
            }
            round.Records = RecordGenerator.Generate(round.Seed, subjects);
            round.Events = DevDisableEvents ? new List<ScheduledEvent>() : EventPlanner.Plan(round.Seed, round.Schedule.TotalSeconds, Math.Max(1, guards), SecurityCamera.All.Count);
        }

        private static byte RoutesMask(IReadOnlyList<RouteId> routes)
        {
            byte mask = 0;
            if (routes != null) foreach (var r in routes) mask |= (byte)(1 << (int)r);
            return mask;
        }

        // ---------------------------------------------------------------- tick

        private void TickPhase2(double now)
        {
            var round = _round;
            var changed = round.Maint.Tick(now);
            changed |= round.Gate.Tick(now);
            if (changed) SyncRouteVisuals(round);

            if (round.ActiveRoutes.Contains(RouteId.Gate))
            {
                foreach (var w in round.Gate.Windows)
                {
                    var key = "gate" + w.start.ToString("F0");
                    if (now >= w.start - AnnounceLead && now < w.start && round.Announced.Add(key))
                        BroadcastNotice("Durchsage: Lieferverkehr am Haupttor. Das Tor ist gleich für kurze Zeit offen.");
                }
            }

            if (round.Alarm.Tick(now)) BroadcastMatch();

            foreach (var id in round.Combat.CollectRecovered(now))
            {
                if (!round.Runtime.TryGetValue(id, out var rt) || rt.Gone) continue;
                rt.Net.ServerSetKnockedOut(false);
                rt.Net.Motor.Disabled = false;
                rt.Npc?.Interrupt(now);
            }

            while (round.NextEvent < round.Events.Count && now >= round.Events[round.NextEvent].Start)
                StartEvent(round.Events[round.NextEvent++], now);
            if (round.PowerOutUntil > 0 && now >= round.PowerOutUntil)
            {
                round.PowerOutUntil = -1;
                BroadcastMatch();
            }

            // Camera viewers must stay at a camera terminal (it costs attention and position, GDD 5.2).
            foreach (var pair in round.CameraViewers.ToList())
            {
                if (!round.Runtime.TryGetValue(pair.Key, out var guard) || guard.Gone || !guard.Net || !NearKind(guard, InteractableKind.CameraTerminal, CameraTerminalReach))
                    round.CameraViewers.Remove(pair.Key);
            }
        }

        private bool NearKind(ActorRuntime rt, InteractableKind kind, float reach)
        {
            var eye = rt.Net.Motor.EyePosition;
            foreach (var p in Interactable.All)
                if (p.Kind == kind && Vector3.Distance(eye, p.ClosestPoint(eye)) <= reach) return true;
            return false;
        }

        private void StartEvent(ScheduledEvent e, double now)
        {
            switch (e.Kind)
            {
                case EventKind.CameraBroken:
                    _round.CameraOfflineMask |= 1 << e.Target;
                    break;
                case EventKind.ToiletClogged:
                    _round.ToiletClogged = true;
                    break;
                case EventKind.FalseAlarm:
                    if (_round.Alarm.TryTrigger(now, true)) OnAlarmStarted(Vector3.zero);
                    break;
                case EventKind.PowerOutage:
                    _round.PowerOutUntil = now + e.Duration;
                    break;
            }
            BroadcastMatch();
        }

        // ---------------------------------------------------------------- interaction points

        private InteractionResult? UsePointPhase2(ActorRuntime rt, Interactable point, byte actionId)
        {
            var now = ActiveNow;
            switch (point.Kind)
            {
                case InteractableKind.RecordsTerminal:
                    SendRecords(rt);
                    return Executed();

                case InteractableKind.CameraTerminal:
                    var first = SecurityCamera.All.OrderBy(c => c.index).Select(c => c.index).DefaultIfEmpty(-1).First();
                    if (first < 0) return InteractionResult.NotNow;
                    _round.CameraViewers[rt.Id] = first;
                    return Executed();

                case InteractableKind.AlarmTerminal:
                    if (!_round.Alarm.CanTrigger(now)) return InteractionResult.OnCooldown;
                    _round.Alarm.TryTrigger(now);
                    OnAlarmStarted(point.transform.position);
                    return Executed();

                case InteractableKind.GateConsole:
                    if (_round.Gate.State == RouteState.Unavailable) return InteractionResult.NotNow;
                    if (_round.Gate.TryClose(now) != RouteActionResult.Ok) return InteractionResult.AlreadyDone;
                    SyncRouteVisuals(_round);
                    SendNotice(rt, "Haupttor für dieses Lieferfenster geschlossen.");
                    return Executed();

                case InteractableKind.MaintStation:
                    if (_round.Maint.State == RouteState.Unavailable) return InteractionResult.NotNow;
                    if (rt.Role == Role.Guard)
                    {
                        if (_round.Maint.State == RouteState.TemporarilyBlocked) return InteractionResult.AlreadyDone;
                        return StartChannel(rt, point, ChannelKind.BlockMaint, TaskKind.None, 3);
                    }
                    if (_round.Maint.State == RouteState.TemporarilyBlocked) return InteractionResult.RouteBlocked;
                    if (_round.Maint.State == RouteState.Ready) return InteractionResult.AlreadyDone;
                    if (!_round.Items.Holds(rt.Id, ItemKind.MaintToken)) return InteractionResult.MissingItem;
                    return StartChannel(rt, point, ChannelKind.InstallMaint, TaskKind.None, 5);

                case InteractableKind.HintBoard:
                    return InteractionResult.Accepted;

                case InteractableKind.Stash:
                    var stashId = (int)(point.NetworkObjectId & 0x7fffffff);
                    if (actionId == Interactable.ActionTake)
                    {
                        if (!_round.Items.HasFreeSlot(rt.Id)) return InteractionResult.NoFreeSlot;
                        if (!_round.Items.TryTakeFromStash(rt.Id, stashId, out _)) return InteractionResult.MissingItem;
                        rt.InventoryDirty = true;
                        return Executed();
                    }
                    if (actionId >= Interactable.ActionHideBase && actionId < Interactable.ActionHideBase + 5)
                    {
                        if (!_round.Items.TryHide(rt.Id, actionId - Interactable.ActionHideBase, stashId, out _)) return InteractionResult.MissingItem;
                        rt.InventoryDirty = true;
                        return Executed();
                    }
                    return InteractionResult.UnknownAction;

                case InteractableKind.RepairPoint:
                    if (!_round.ToiletClogged) return InteractionResult.AlreadyDone;
                    return StartChannel(rt, point, ChannelKind.Repair, TaskKind.Repair, 6);

                case InteractableKind.FuseBox:
                    if (_round.CameraOfflineMask == 0 && _round.PowerOutUntil < 0) return InteractionResult.AlreadyDone;
                    return StartChannel(rt, point, ChannelKind.Repair, TaskKind.Repair, 6);
            }
            return null;
        }

        private void CompleteChannelPhase2(ActorRuntime rt, Channel channel)
        {
            var now = ActiveNow;
            switch (channel.Kind)
            {
                case ChannelKind.InstallMaint:
                    if (_round.Maint.State == RouteState.Available && _round.Items.TryInstall(rt.Id, ItemKind.MaintToken, out _))
                    {
                        _round.Maint.TryInstall();
                        rt.InventoryDirty = true;
                        SyncRouteVisuals(_round);
                        InteractionsExecuted++;
                    }
                    break;
                case ChannelKind.BlockMaint:
                    if (_round.Maint.TryBlock(now, VentBlockSeconds) == RouteActionResult.Ok)
                    {
                        SyncRouteVisuals(_round);
                        SendNotice(rt, "Wartungsstation deaktiviert.");
                        InteractionsExecuted++;
                    }
                    break;
                case ChannelKind.Repair:
                    if (channel.Target != null && channel.Target.Kind == InteractableKind.RepairPoint) _round.ToiletClogged = false;
                    else
                    {
                        _round.CameraOfflineMask = 0;
                        _round.PowerOutUntil = -1;
                    }
                    channel.Target?.ServerCountUse();
                    BroadcastMatch();
                    SendNotice(rt, "Störung behoben.");
                    InteractionsExecuted++;
                    break;
                case ChannelKind.Steal:
                    CompleteSteal(rt, channel.TargetActor);
                    break;
            }
        }

        // ---------------------------------------------------------------- actors: give, steal

        private InteractionResult UseActorPhase2(ActorRuntime rt, ActorRuntime target, byte actionId)
        {
            if (rt.Role != Role.Inmate || target.Role != Role.Inmate) return InteractionResult.RoleNotPermitted;
            if (actionId >= Interactable.ActionGiveBase && actionId < Interactable.ActionGiveBase + 5)
            {
                if (!_round.Items.HasFreeSlot(target.Id)) return InteractionResult.NoFreeSlot;
                if (!_round.Items.TryGive(rt.Id, actionId - Interactable.ActionGiveBase, target.Id, out var item)) return InteractionResult.MissingItem;
                rt.InventoryDirty = true;
                target.InventoryDirty = true;
                SendNotice(target, $"Du hast etwas bekommen: {ItemCatalog.Name(item.Kind)}.");
                return Executed();
            }
            if (actionId == Interactable.ActionSteal)
            {
                if (rt.Channel != null) return InteractionResult.Busy;
                // Only from behind: the victim faces away from the thief.
                var toThief = rt.Net.transform.position - target.Net.transform.position;
                toThief.y = 0f;
                if (Vector3.Angle(target.Net.transform.forward, toThief) < 110f) return InteractionResult.NotNow;
                if (!_round.Items.HasFreeSlot(rt.Id)) return InteractionResult.NoFreeSlot;
                rt.Channel = new Channel { Kind = ChannelKind.Steal, TargetActor = target, Duration = 2, End = ActiveNow + 2, Range = ActorReach + ChannelSlack };
                return InteractionResult.Accepted;
            }
            return InteractionResult.UnknownAction;
        }

        private void CompleteSteal(ActorRuntime thief, ActorRuntime victim)
        {
            if (victim == null || victim.Gone || !_round.Items.TrySteal(thief.Id, victim.Id, _round.Rng, out var item)) return;
            thief.InventoryDirty = true;
            victim.InventoryDirty = true;
            InteractionsExecuted++;
            // EVD-01: theft is a violation; it becomes evidence only if a guard or camera actually sees the thief now.
            var incident = _round.Discipline.OpenIncident(thief.Id, ViolationType.Theft, ActiveNow);
            _round.Discipline.CloseIncident(incident.IncidentId, ActiveNow);
            DiscoverIfObserved(incident.IncidentId, thief);
            if (victim.HasConnection && _round.Rng.NextDouble() < 0.5) SendNotice(victim, "Dir fehlt etwas.");
        }

        // ---------------------------------------------------------------- combat

        public void HandleAttack(ulong sender, int roundId, ulong targetNetworkObjectId, AttackKind kind)
        {
            if (Phase != MatchPhase.Playing || _round == null || roundId != _round.RoundId) return;
            if (!TryGetSenderRuntime(sender, out var attacker)) return;
            if (!_network.SpawnManager.SpawnedObjects.TryGetValue(targetNetworkObjectId, out var obj) || !obj.TryGetComponent<ActorNet>(out var net)) return;
            if (!_round.Runtime.TryGetValue(net.ActorId, out var target)) return;
            Attack(attacker, target, kind);
        }

        internal AttackResult Attack(ActorRuntime attacker, ActorRuntime target, AttackKind kind)
        {
            var now = ActiveNow;
            if (attacker.Gone || target.Gone || !attacker.Net || !target.Net) return AttackResult.Inactive;
            var attackerActive = attacker.Record.Terminal == TerminalState.None && _round.Custody.StateOf(attacker.Id) == CustodyState.Free;
            var targetActive = target.Record.Terminal == TerminalState.None;
            var toTarget = target.Net.transform.position - attacker.Net.transform.position;
            toTarget.y = 0f;
            var facing = Quaternion.Euler(0f, attacker.Net.Motor.Yaw, 0f) * Vector3.forward;
            if (toTarget.sqrMagnitude > 0.01f && Vector3.Angle(facing, toTarget) > 70f) return AttackResult.OutOfRange;

            var result = _round.Combat.TryAttack(attacker.Id, attacker.Role, attackerActive, target.Id, targetActive, kind, toTarget.magnitude, now);
            if (result != AttackResult.Hit && result != AttackResult.KnockedOut) return result;

            var direction = toTarget.sqrMagnitude > 0.01f ? toTarget.normalized : attacker.Net.transform.forward;
            target.Net.Motor.AddImpulse(direction * (kind == AttackKind.Push ? 4.5f : 2f));
            BroadcastFx(result == AttackResult.KnockedOut ? FxKind.KnockOut : FxKind.Hit, target.Net.transform.position + Vector3.up * 1.2f);

            if (result == AttackResult.KnockedOut)
            {
                target.Net.ServerSetKnockedOut(true);
                target.Net.Motor.Disabled = true;
                target.Channel = null;
                CancelChannelsTargeting(target);
                var slots = _round.Items.InventoryOf(target.Id);
                var held = Enumerable.Range(0, slots.Count).Where(i => slots[i] != null).ToList();
                if (held.Count > 0) TryDrop(target, held[_round.Rng.Next(held.Count)]);
                SendNotice(target, "Du bist kurz bewusstlos.");
            }

            if (attacker.Role == Role.Inmate && target.Role == Role.Guard)
            {
                // The attacked guard experienced it directly: that is observed evidence (EVD-01).
                var incident = _round.Discipline.OpenIncident(attacker.Id, ViolationType.AssaultGuard, now);
                _round.Discipline.CloseIncident(incident.IncidentId, now);
                _round.Discipline.Discover(incident.IncidentId, target.Id, EvidenceKind.Observation, now);
            }

            if (target.Npc != null && attacker.Role == Role.Inmate && _round.Rng.NextDouble() < 0.4) target.Npc.RetaliateAgainst = attacker.Id;
            InteractionsExecuted++;
            return result;
        }

        // ---------------------------------------------------------------- alarm

        private void OnAlarmStarted(Vector3 at)
        {
            BroadcastMatch();
            BroadcastFx(FxKind.Alarm, at);
            BroadcastNotice("Alarm: Alle Häftlinge sofort in ihre Zellen.");
            _round.Npcs.OnAlarm(ActiveNow);
        }

        // ---------------------------------------------------------------- observation helpers

        /// <summary>Discovers an incident if any active guard or a watched camera sees the actor right now.</summary>
        private bool DiscoverIfObserved(int incidentId, ActorRuntime actor)
        {
            foreach (var guard in _round.Runtime.Values)
            {
                if (guard.Role != Role.Guard || guard.Gone || !guard.Net || guard.Record.Terminal != TerminalState.None) continue;
                if (Observes(guard, actor))
                {
                    _round.Discipline.Discover(incidentId, guard.Id, EvidenceKind.Observation, ActiveNow);
                    return true;
                }
            }
            foreach (var pair in _round.CameraViewers)
            {
                if (CameraSees(pair.Value, actor))
                {
                    _round.Discipline.Discover(incidentId, pair.Key, EvidenceKind.Camera, ActiveNow);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Observation through a security camera that a guard is actively watching (EVD-01 "Beobachtung über Sicherheitskamera").</summary>
        private bool CameraSees(int cameraIndex, ActorRuntime target)
        {
            if ((_round.CameraOfflineMask & (1 << cameraIndex)) != 0 || _round.PowerOutUntil > ActiveNow) return false;
            var cam = SecurityCamera.ByIndex(cameraIndex);
            if (cam == null || target.Gone || !target.Net) return false;
            var from = cam.transform.position;
            var chest = target.Net.transform.position + Vector3.up * 1.1f;
            var to = chest - from;
            var distance = to.magnitude;
            if (distance > cam.range || Vector3.Angle(cam.transform.forward, to) > cam.fieldOfView * 0.5f) return false;
            var hits = Physics.RaycastAll(from, to / distance, distance + 0.1f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits) return hit.transform.IsChildOf(target.Net.transform);
            return false;
        }

        public void HandleCameraView(ulong sender, int roundId, int cameraIndex)
        {
            if (_round == null || roundId != _round.RoundId || !TryGetSenderRuntime(sender, out var guard) || guard.Role != Role.Guard) return;
            if (cameraIndex < 0 || cameraIndex > 31 || SecurityCamera.ByIndex(cameraIndex) == null)
            {
                _round.CameraViewers.Remove(guard.Id);
                return;
            }
            if (_round.CameraViewers.ContainsKey(guard.Id)) _round.CameraViewers[guard.Id] = cameraIndex;
        }

        // ---------------------------------------------------------------- outgoing

        private void SendRecords(ActorRuntime guard)
        {
            if (!guard.HasConnection || _round.Records == null) return;
            var set = _round.Records;
            var roundId = _round.RoundId;
            _send(NetMsg.Records, guard.Connection, w => RecordsCodec.Write(w, roundId, set));
        }

        private void BroadcastFx(FxKind kind, Vector3 position) => _broadcast(NetMsg.Fx, w =>
        {
            w.WriteValueSafe((byte)kind);
            w.WriteValueSafe(position);
        });

        // ---------------------------------------------------------------- voice (COM-01)

        internal void CountVoice(bool relayed)
        {
            if (relayed) VoiceFramesRelayed++;
            else VoiceFramesDropped++;
        }

        /// <summary>COM-01: the host decides the channel from the authoritative role and terminal state.</summary>
        public VoiceChannel VoiceChannelOf(ulong connection)
        {
            var inRound = (Phase == MatchPhase.Playing || Phase == MatchPhase.ExecutionSequence) && _round?.Registry != null;
            if (!inRound) return VoiceChannel.Lobby;
            if (!_round.Registry.TryGetBinding(connection, out var binding) || !_round.Registry.TryGetActor(binding.ActorId, out var actor)) return VoiceChannel.None;
            return VoiceRouting.ChannelFor(true, binding.Role, actor.Terminal);
        }
    }
}
