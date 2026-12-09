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
using ProjectPrison.Domain.Networking;
using ProjectPrison.Domain.Rules;
using ProjectPrison.Domain.Schedule;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.World;
using Unity.Netcode;
using UnityEngine;

namespace ProjectPrison.Services.Round
{
    /// <summary>
    /// InteractionSystem, TaskSystem and the guard control flow. Humans arrive through <see cref="HandleInteract"/>,
    /// NPCs through <see cref="TryInteractInternal"/>; both run the same validation (NPC-01, NET-01).
    /// </summary>
    public sealed partial class ServerMatch
    {
        private const float ActorReach = 2.5f;
        private const float ControlReach = 4f;
        private const float ChannelSlack = 0.75f;

        // ---------------------------------------------------------------- entry points

        public InteractionResult HandleInteract(ulong sender, in InteractRequest request)
        {
            var check = _requests.Check(sender, request.RoundId, request.RequestId, out var cached);
            InteractionResult result;
            if (check == RequestCheck.StaleRound) result = InteractionResult.StaleRound;
            else if (check == RequestCheck.Duplicate)
            {
                result = cached;
                DuplicateRequestsAnswered++;
            }
            else
            {
                TryGetSenderRuntime(sender, out var rt);
                result = Interact(rt, request.TargetNetworkObjectId, request.ActionId);
                _requests.Remember(sender, request.RequestId, result);
            }

            var reply = new InteractResultMessage { RequestId = request.RequestId, Result = result };
            _send(NetMsg.InteractResult, sender, w => reply.Write(w));
            return result;
        }

        /// <summary>NPC entry point: same rules as human requests, without the network request envelope.</summary>
        internal InteractionResult TryInteractInternal(ActorRuntime rt, NetworkObject target)
        {
            return target == null ? InteractionResult.UnknownTarget : Interact(rt, target.NetworkObjectId, Interactable.ActionPrimary);
        }

        internal InteractionResult TryInteractInternal(ActorRuntime rt, NetworkObject target, byte actionId)
        {
            return target == null ? InteractionResult.UnknownTarget : Interact(rt, target.NetworkObjectId, actionId);
        }

        private InteractionResult EvaluateUnknownAction(ActorRuntime rt, ulong targetId)
        {
            var ctx = BaseContext(rt);
            ctx.TargetExists = _network.SpawnManager.SpawnedObjects.ContainsKey(targetId);
            ctx.ActionSupported = false;
            return InteractionRules.Validate(ctx);
        }

        private InteractionContext BaseContext(ActorRuntime rt)
        {
            var ctx = new InteractionContext
            {
                Phase = Phase,
                Now = ActiveNow,
                MaxDistance = _balance.InteractRange + _balance.InteractRangeTolerance,
                ActionSupported = true,
                HasLineOfSight = true,
            };
            if (rt != null && _round != null)
            {
                ctx.HasBinding = true;
                ctx.ActorRole = rt.Role;
                ctx.ActorTerminal = rt.Gone && rt.Record.Terminal == TerminalState.None ? TerminalState.Eliminated : rt.Record.Terminal;
                ctx.ActorRestrained = _round.Custody.StateOf(rt.Id) == CustodyState.Cuffed || _round.Combat.IsKnockedOut(rt.Id, ActiveNow);
            }
            return ctx;
        }

        private InteractionResult Interact(ActorRuntime rt, ulong targetId, byte actionId)
        {
            var ctx = BaseContext(rt);
            NetworkObject targetObject = null;
            if (_round != null) _network.SpawnManager.SpawnedObjects.TryGetValue(targetId, out targetObject);
            ctx.TargetExists = targetObject != null;
            if (!ctx.TargetExists || rt == null || !rt.Net) return InteractionRules.Validate(ctx);

            var eye = rt.Net.Motor.EyePosition;
            if (targetObject.TryGetComponent<Interactable>(out var point))
            {
                ctx.AllowedRoles = AllowedRolesFor(point);
                ctx.ActionSupported = point.SupportsAction(actionId);
                var closest = point.ClosestPoint(eye);
                ctx.Distance = Vector3.Distance(eye, closest);
                ctx.HasLineOfSight = HasLineOfSight(eye, closest, rt.Net.transform, point.transform);
                _round.TargetCooldowns.TryGetValue(targetId, out ctx.CooldownUntil);
                var verdict = InteractionRules.Validate(ctx);
                return verdict != InteractionResult.Accepted ? verdict : UsePoint(rt, point, actionId);
            }
            if (targetObject.TryGetComponent<WorldItem>(out var item))
            {
                ctx.AllowedRoles = RoleMask.Inmate;
                ctx.ActionSupported = actionId == Interactable.ActionPrimary;
                var center = item.transform.position;
                ctx.Distance = Vector3.Distance(eye, center);
                ctx.HasLineOfSight = HasLineOfSight(eye, center, rt.Net.transform, item.transform);
                var verdict = InteractionRules.Validate(ctx);
                if (verdict != InteractionResult.Accepted) return verdict;
                if (!_round.Items.HasFreeSlot(rt.Id)) return InteractionResult.NoFreeSlot;
                return TryPickUp(rt, item) ? Executed() : InteractionResult.UnknownTarget;
            }
            if (targetObject.TryGetComponent<ActorNet>(out var other) && _round.Runtime.TryGetValue(other.ActorId, out var target) && target != rt)
            {
                ctx.AllowedRoles = RoleMask.Any;
                ctx.ActionSupported = actionId == Interactable.ActionPrimary || actionId == Interactable.ActionSteal || (actionId >= Interactable.ActionGiveBase && actionId < Interactable.ActionGiveBase + 5);
                var chest = other.transform.position + Vector3.up * 1.1f;
                ctx.Distance = Vector3.Distance(rt.Net.transform.position, other.transform.position);
                ctx.MaxDistance = ActorReach + _balance.InteractRangeTolerance;
                ctx.HasLineOfSight = HasLineOfSight(eye, chest, rt.Net.transform, other.transform);
                var verdict = InteractionRules.Validate(ctx);
                return verdict != InteractionResult.Accepted ? verdict : UseActor(rt, target, actionId);
            }
            ctx.TargetExists = false;
            return InteractionRules.Validate(ctx);
        }

        private InteractionResult Executed()
        {
            InteractionsExecuted++;
            return InteractionResult.Accepted;
        }

        private static RoleMask AllowedRolesFor(Interactable point)
        {
            switch (point.Kind)
            {
                case InteractableKind.Toggle: return point.AllowedRoles;
                case InteractableKind.Task: return point.Task == TaskKind.RollCallCheck || point.Task == TaskKind.FacilityCheck ? RoleMask.Guard : RoleMask.Inmate;
                case InteractableKind.VentPanel: return RoleMask.Any;
                case InteractableKind.CoopSwitch: return RoleMask.Inmate;
                case InteractableKind.MaintStation: return RoleMask.Any;
                case InteractableKind.Stash: return RoleMask.Inmate;
                case InteractableKind.HintBoard: return RoleMask.Any;
                default: return RoleMask.Guard;
            }
        }

        // ---------------------------------------------------------------- interaction points

        private InteractionResult UsePoint(ActorRuntime rt, Interactable point, byte actionId)
        {
            if (rt.Channel != null) return InteractionResult.Busy;
            var phase2 = UsePointPhase2(rt, point, actionId);
            if (phase2.HasValue) return phase2.Value;
            switch (point.Kind)
            {
                case InteractableKind.Toggle:
                    point.ServerApply(Interactable.ActionToggle);
                    _round.TargetCooldowns[point.NetworkObjectId] = ActiveNow + _balance.InteractCooldownSeconds;
                    return Executed();

                case InteractableKind.DoorButton:
                    if (!DoorNet.TryGet(point.DoorId, out var door)) return InteractionResult.UnknownTarget;
                    door.ServerSetOpen(!door.IsOpen);
                    point.ServerSetOn(door.IsOpen);
                    _round.TargetCooldowns[point.NetworkObjectId] = ActiveNow + _balance.InteractCooldownSeconds;
                    return Executed();

                case InteractableKind.Task:
                case InteractableKind.RollCallBoard:
                    return StartTask(rt, point, point.Kind == InteractableKind.RollCallBoard ? TaskKind.RollCallCheck : point.Task);

                case InteractableKind.VentPanel:
                    if (rt.Role == Role.Guard)
                    {
                        if (_round.Vent.State == RouteState.TemporarilyBlocked || _round.Vent.State == RouteState.Unavailable) return InteractionResult.AlreadyDone;
                        return StartChannel(rt, point, ChannelKind.BlockVent, TaskKind.None, 3);
                    }
                    if (_round.Vent.State == RouteState.Unavailable) return InteractionResult.NotNow;
                    if (_round.Vent.State == RouteState.TemporarilyBlocked) return InteractionResult.RouteBlocked;
                    if (_round.Vent.State == RouteState.Ready) return InteractionResult.AlreadyDone;
                    if (!_round.Items.Holds(rt.Id, ItemKind.VentToken)) return InteractionResult.MissingItem;
                    return StartChannel(rt, point, ChannelKind.InstallToken, TaskKind.None, 5);

                case InteractableKind.CoopSwitch:
                    if (_round.Coop.State == RouteState.Unavailable) return InteractionResult.NotNow;
                    if (_round.Coop.State == RouteState.TemporarilyBlocked) return InteractionResult.RouteBlocked;
                    return StartChannel(rt, point, ChannelKind.CoopSwitch, TaskKind.None, 4);

                case InteractableKind.SecurityConsole:
                    if (_round.Coop.State == RouteState.TemporarilyBlocked || _round.Coop.State == RouteState.Unavailable) return InteractionResult.AlreadyDone;
                    return StartChannel(rt, point, ChannelKind.CoopReset, TaskKind.None, 3);
            }
            return InteractionResult.UnknownAction;
        }

        private InteractionResult StartTask(ActorRuntime rt, Interactable point, TaskKind task)
        {
            var phase = DayPhaseNow;
            EnsureTaskPhase(rt);
            switch (task)
            {
                case TaskKind.MakeBed:
                    if (phase != DayPhase.MorningRollCall && phase != DayPhase.Breakfast) return InteractionResult.NotNow;
                    if (point.CellIndex != rt.Cell) return InteractionResult.WrongAssignment;
                    break;
                case TaskKind.GetFood:
                    if (!DaySchedule.IsMeal(phase)) return InteractionResult.NotNow;
                    break;
                case TaskKind.Kitchen:
                case TaskKind.Workbench:
                case TaskKind.Clean:
                    if (phase != DayPhase.Work) return InteractionResult.NotNow;
                    if (JobFor(task) != rt.Job) return InteractionResult.WrongAssignment;
                    break;
                case TaskKind.RollCallCheck:
                    if (!DaySchedule.IsRollCall(phase)) return InteractionResult.NotNow;
                    var index = _round.Schedule.IndexAt(ActiveNow);
                    if (_round.RollCall.IsChecked(index)) return InteractionResult.AlreadyDone;
                    var start = _round.Schedule.StartOf(index);
                    var length = _round.Schedule.EndOf(index) - start;
                    if (ActiveNow - start < length * 0.4) return InteractionResult.NotNow;
                    return StartChannel(rt, point, ChannelKind.RollCallCheck, task, 5);
                case TaskKind.FacilityCheck:
                    break;
                default:
                    return InteractionResult.UnknownAction;
            }
            if (rt.Done.Contains(task)) return InteractionResult.AlreadyDone;
            return StartChannel(rt, point, ChannelKind.Task, task, TaskDuration(task));
        }

        public static JobAssignment JobFor(TaskKind task)
        {
            switch (task)
            {
                case TaskKind.Kitchen: return JobAssignment.Kitchen;
                case TaskKind.Workbench: return JobAssignment.Workshop;
                case TaskKind.Clean: return JobAssignment.Cleaning;
                default: return JobAssignment.None;
            }
        }

        public static TaskKind TaskFor(JobAssignment job)
        {
            switch (job)
            {
                case JobAssignment.Kitchen: return TaskKind.Kitchen;
                case JobAssignment.Workshop: return TaskKind.Workbench;
                case JobAssignment.Cleaning: return TaskKind.Clean;
                default: return TaskKind.None;
            }
        }

        /// <summary>TSK-01 DEFAULT interaction times (without walking).</summary>
        public static float TaskDuration(TaskKind task)
        {
            switch (task)
            {
                case TaskKind.MakeBed: return 4f;
                case TaskKind.GetFood: return 4f;
                case TaskKind.RollCallCheck: return 5f;
                case TaskKind.FacilityCheck: return 5f;
                default: return 6f;
            }
        }

        private void EnsureTaskPhase(ActorRuntime rt)
        {
            if (rt.DonePhase == _round.PhaseIndex) return;
            rt.DonePhase = _round.PhaseIndex;
            rt.Done.Clear();
        }

        private InteractionResult StartChannel(ActorRuntime rt, Interactable point, ChannelKind kind, TaskKind task, float seconds)
        {
            if (IsPointBusy(point, rt)) return InteractionResult.Busy;
            rt.Channel = new Channel
            {
                Kind = kind, Target = point, Task = task, Duration = seconds, End = ActiveNow + seconds,
                Range = _balance.InteractRange + _balance.InteractRangeTolerance + ChannelSlack,
            };
            return InteractionResult.Accepted;
        }

        private bool IsPointBusy(Interactable point, ActorRuntime self)
        {
            foreach (var other in _round.Runtime.Values)
                if (other != self && other.Channel != null && other.Channel.Target == point) return true;
            return false;
        }

        // ---------------------------------------------------------------- actor targets

        private InteractionResult UseActor(ActorRuntime rt, ActorRuntime target, byte actionId)
        {
            if (target.Gone || target.Record.Terminal != TerminalState.None) return InteractionResult.ActorInactive;
            if (actionId != Interactable.ActionPrimary) return UseActorPhase2(rt, target, actionId);
            if (rt.Role == Role.Guard)
            {
                if (target.Role != Role.Inmate) return InteractionResult.UnknownAction;
                OpenControl(rt, target, null);
                return Executed();
            }
            if (rt.Channel != null) return InteractionResult.Busy;
            if (_round.Custody.StateOf(target.Id) != CustodyState.Cuffed) return InteractionResult.UnknownAction;
            rt.Channel = new Channel { Kind = ChannelKind.Free, TargetActor = target, Duration = 3, End = ActiveNow + 3, Range = ActorReach + ChannelSlack + 0.5f };
            return InteractionResult.Accepted;
        }

        // ---------------------------------------------------------------- channels

        private void TickChannels()
        {
            var now = ActiveNow;
            foreach (var rt in _round.Runtime.Values.ToList())
            {
                var channel = rt.Channel;
                if (channel == null) continue;
                if (rt.Gone || rt.Record.Terminal != TerminalState.None || _round.Custody.StateOf(rt.Id) == CustodyState.Cuffed || !InChannelRange(rt, channel))
                {
                    rt.Channel = null;
                    SendNotice(rt, "Abgebrochen.");
                    continue;
                }
                if (now < channel.End) continue;
                rt.Channel = null;
                CompleteChannel(rt, channel);
            }
        }

        private bool InChannelRange(ActorRuntime rt, Channel channel)
        {
            if (!rt.Net) return false;
            if (channel.TargetActor != null)
            {
                var target = channel.TargetActor;
                if (target.Gone || !target.Net) return false;
                return Vector3.Distance(rt.Net.transform.position, target.Net.transform.position) <= channel.Range;
            }
            if (!channel.Target) return false;
            var eye = rt.Net.Motor.EyePosition;
            return Vector3.Distance(eye, channel.Target.ClosestPoint(eye)) <= channel.Range;
        }

        private void CompleteChannel(ActorRuntime rt, Channel channel)
        {
            var now = ActiveNow;
            switch (channel.Kind)
            {
                case ChannelKind.Task:
                    EnsureTaskPhase(rt);
                    rt.Done.Add(channel.Task);
                    channel.Target.ServerCountUse();
                    InteractionsExecuted++;
                    break;
                case ChannelKind.InstallToken:
                    if (_round.Vent.State == RouteState.Available && _round.Items.TryInstall(rt.Id, ItemKind.VentToken, out _))
                    {
                        _round.Vent.TryInstall();
                        rt.InventoryDirty = true;
                        SyncRouteVisuals(_round);
                        InteractionsExecuted++;
                    }
                    break;
                case ChannelKind.BlockVent:
                    if (_round.Vent.TryBlock(now, VentBlockSeconds) == RouteActionResult.Ok)
                    {
                        SyncRouteVisuals(_round);
                        SendNotice(rt, "Wartungsklappe gesperrt.");
                        InteractionsExecuted++;
                    }
                    break;
                case ChannelKind.CoopSwitch:
                    if (_round.Coop.TryActivate(channel.Target.SwitchIndex, now) == RouteActionResult.Ok)
                    {
                        channel.Target.ServerCountUse();
                        SyncRouteVisuals(_round);
                        InteractionsExecuted++;
                    }
                    break;
                case ChannelKind.CoopReset:
                    if (_round.Coop.TryReset(now, CoopBlockSeconds) == RouteActionResult.Ok)
                    {
                        SyncRouteVisuals(_round);
                        SendNotice(rt, "Freigabe des Sicherheitsausgangs zurückgesetzt.");
                        InteractionsExecuted++;
                    }
                    break;
                case ChannelKind.RollCallCheck:
                    DoRollCallCheck(rt);
                    InteractionsExecuted++;
                    break;
                case ChannelKind.Free:
                    if (_round.Custody.TryFree(channel.TargetActor.Id))
                    {
                        channel.TargetActor.Net.ServerSetCustody(CustodyState.Free);
                        channel.TargetActor.ExemptUntil = now + 10;
                        SendNotice(channel.TargetActor, "Du wurdest befreit.");
                        InteractionsExecuted++;
                    }
                    break;
                case ChannelKind.Search:
                    DoSearch(rt, channel.TargetActor);
                    InteractionsExecuted++;
                    break;
                default:
                    CompleteChannelPhase2(rt, channel);
                    break;
            }
            rt.Npc?.OnChannelCompleted(channel.Task);
        }

        private void CancelChannelsTargeting(ActorRuntime target)
        {
            foreach (var rt in _round.Runtime.Values)
                if (rt.Channel != null && rt.Channel.TargetActor == target) rt.Channel = null;
        }

        // ---------------------------------------------------------------- guard control (Kontrolle, Durchsuchung, Sanktion)

        public void HandleControlRequest(ulong sender, int roundId, ControlOp op, ushort targetActorId, int evidenceId)
        {
            if (_round == null || roundId != _round.RoundId || !TryGetSenderRuntime(sender, out var guard)) return;
            if (op == ControlOp.Close)
            {
                _round.ControlTargets.Remove(guard.Id);
                return;
            }
            if (!_round.ControlTargets.TryGetValue(guard.Id, out var controlled) || controlled != targetActorId || !_round.Runtime.TryGetValue(targetActorId, out var target))
            {
                SendControlClosed(guard, "Keine aktive Kontrolle.");
                return;
            }
            if (op == ControlOp.Search) StartSearch(guard, target);
            else if (op == ControlOp.Sanction) RequestSanction(guard, target, evidenceId);
        }

        private void OpenControl(ActorRuntime guard, ActorRuntime target, string message)
        {
            _round.ControlTargets[guard.Id] = target.Id;
            if (target.Npc != null) target.FrozenUntil = Math.Max(target.FrozenUntil, ActiveNow + 6);
            SendControlView(guard, target, message);
        }

        private void StartSearch(ActorRuntime guard, ActorRuntime target)
        {
            if (Phase != MatchPhase.Playing || guard.Role != Role.Guard || guard.Channel != null) return;
            if (target.Gone || !target.Net || Vector3.Distance(guard.Net.transform.position, target.Net.transform.position) > ActorReach + ChannelSlack)
            {
                SendControlView(guard, target, "Zu weit weg für eine Durchsuchung.");
                return;
            }
            guard.Channel = new Channel { Kind = ChannelKind.Search, TargetActor = target, Duration = 3, End = ActiveNow + 3, Range = ActorReach + ChannelSlack };
            if (target.Npc != null) target.FrozenUntil = Math.Max(target.FrozenUntil, ActiveNow + 4);
            SendNotice(target, "Du wirst durchsucht.");
        }

        /// <summary>EVD-01 search: the host verifies completion, actual possession and legality. One episode per item.</summary>
        private void DoSearch(ActorRuntime guard, ActorRuntime target)
        {
            if (target.Gone) return;
            var found = _round.Items.InventoryOf(target.Id).Where(i => i != null).Select(i => i.Kind).ToList();
            _round.SearchResults[target.Id] = found;
            foreach (var item in _round.Items.ForbiddenItemsOf(target.Id))
            {
                var incident = _round.Discipline.OpenOrGetContraband(target.Id, item.ItemId, ActiveNow);
                _round.Discipline.Discover(incident.IncidentId, guard.Id, EvidenceKind.Search, ActiveNow);
            }
            if (_round.ControlTargets.TryGetValue(guard.Id, out var controlled) && controlled == target.Id)
                SendControlView(guard, target, found.Count == 0 ? "Durchsuchung: nichts gefunden." : "Durchsuchung abgeschlossen.");
        }

        private void RequestSanction(ActorRuntime guard, ActorRuntime target, int evidenceId)
        {
            var outcome = TryApplySanction(guard, target, evidenceId);
            if (outcome.Result != SanctionResult.Applied)
            {
                RejectedSanctions++;
                SendControlView(guard, target, DescribeSanction(outcome.Result));
                return;
            }
            var def = ViolationCatalog.Get(outcome.Type);
            var text = outcome.ExecutionPending
                ? $"Geahndet: {def.DisplayName}. Keine Strafleben mehr."
                : outcome.Consequence == ConsequenceKind.Warning ? $"Verwarnung: {def.DisplayName}." : $"Geahndet: {def.DisplayName}, -{outcome.LivesLost} Strafleben.";
            if (outcome.ExecutionPending || target.Gone) SendControlClosed(guard, text);
            else SendControlView(guard, target, text);
        }

        /// <summary>
        /// GDD 8.2 atomic ApplySanction: role, active state, discovered evidence, unsanctioned incident, matching target,
        /// allowed consequence. Only then: mark, remove lives, apply item and custody consequences, send role-based feedback.
        /// </summary>
        internal SanctionOutcome TryApplySanction(ActorRuntime guard, ActorRuntime target, int evidenceId)
        {
            if (!_round.Discipline.TryGetEvidence(evidenceId, out var evidence) || evidence.ActorId != target.Id)
                return new SanctionOutcome { Result = SanctionResult.UnknownEvidence };

            var ctx = new SanctionContext
            {
                InMatch = Phase == MatchPhase.Playing,
                RequesterRole = guard.Role,
                RequesterTerminal = guard.Record.Terminal,
                RequesterRestrained = _round.Custody.StateOf(guard.Id) != CustodyState.Free,
                TargetTerminal = target.Gone && target.Record.Terminal == TerminalState.None ? TerminalState.Eliminated : target.Record.Terminal,
                Distance = guard.Net && target.Net ? Vector3.Distance(guard.Net.transform.position, target.Net.transform.position) : float.MaxValue,
                MaxDistance = ControlReach,
                CuffsAvailable = _round.Custody.CanCuff(guard.Id) && _round.Custody.StateOf(target.Id) == CustodyState.Free,
            };
            var outcome = _round.Discipline.TryApplySanction(evidenceId, ctx);
            if (outcome.Result != SanctionResult.Applied) return outcome;

            _round.Discipline.TryGetIncident(evidence.IncidentId, out var incident);
            if (outcome.ExecutionPending)
            {
                _round.Registry.TrySetTerminal(target.Id, TerminalState.ExecutionPending);
                if (_round.Custody.Cancel(target.Id)) target.Net.ServerSetCustody(CustodyState.Free);
                target.Channel = null;
                CancelChannelsTargeting(target);
                ClosePresence(target.Id);
                _round.Items.RemoveAllFrom(target.Id, ItemLocation.Confiscated);
                target.InventoryDirty = true;
                if (!_round.PendingExecutions.Contains(target.Id)) _round.PendingExecutions.Add(target.Id);
            }
            else
            {
                switch (outcome.Consequence)
                {
                    case ConsequenceKind.Confiscation:
                        if (incident != null && incident.ItemId != 0 && _round.Items.TryConfiscate(incident.ItemId)) target.InventoryDirty = true;
                        break;
                    case ConsequenceKind.Detention:
                    case ConsequenceKind.Solitary:
                        if (outcome.Consequence == ConsequenceKind.Solitary)
                        {
                            foreach (var item in _round.Items.ForbiddenItemsOf(target.Id)) _round.Items.TryConfiscate(item.ItemId);
                            target.InventoryDirty = true;
                        }
                        if (_round.Custody.TryCuff(guard.Id, target.Id, ActiveNow, outcome.DetentionSeconds, outcome.Consequence == ConsequenceKind.Solitary))
                        {
                            target.Net.ServerSetCustody(CustodyState.Cuffed);
                            target.Channel = null;
                            ClosePresence(target.Id);
                        }
                        break;
                }
            }

            var def = ViolationCatalog.Get(outcome.Type);
            SendNotice(target, outcome.ExecutionPending
                ? $"Strafe: {def.DisplayName}. Keine Strafleben mehr."
                : outcome.LivesLost == 0 ? $"Verwarnung: {def.DisplayName}." : $"Strafe: {def.DisplayName}. -{outcome.LivesLost} Strafleben, noch {outcome.LivesLeft}.");
            InteractionsExecuted++;
            return outcome;
        }

        public static string DescribeSanction(SanctionResult result)
        {
            switch (result)
            {
                case SanctionResult.UnknownEvidence: return "Kein gültiger Beweis.";
                case SanctionResult.AlreadySanctioned: return "Dieser Verstoß wurde bereits geahndet.";
                case SanctionResult.TargetInactive: return "Der Häftling ist nicht mehr im Spiel.";
                case SanctionResult.OutOfRange: return "Zu weit weg.";
                case SanctionResult.NoFreeCuffs: return "Keine freien Handschellen oder bereits ein Transport.";
                case SanctionResult.NotAGuard: return "Nur Wärter dürfen ahnden.";
                case SanctionResult.GuardInactive: return "Du kannst gerade nicht ahnden.";
                case SanctionResult.NotInMatch: return "Gerade nicht möglich.";
                default: return result.ToString();
            }
        }

        private void SendControlView(ActorRuntime guard, ActorRuntime target, string message)
        {
            if (!guard.HasConnection) return;
            var view = new ControlView
            {
                RoundId = _round.RoundId,
                TargetActorId = target.Id,
                TargetNetworkObjectId = target.Net ? target.Net.NetworkObjectId : 0,
                PrisonerNumber = target.Record.PrisonerNumber,
                Cell = (sbyte)target.Cell,
                Job = target.Job,
                Message = message,
            };
            if (_round.SearchResults.TryGetValue(target.Id, out var found))
            {
                view.Searched = true;
                view.FoundItems.AddRange(found.Where(k => _round.Items.InventoryOf(target.Id).Any(i => i != null && i.Kind == k)));
            }
            foreach (var e in _round.Discipline.OpenEvidenceAgainst(target.Id))
            {
                var preview = _round.Discipline.Preview(e.Type, target.Id);
                view.Evidence.Add(new EvidenceView
                {
                    EvidenceId = e.EvidenceId, Type = e.Type, Kind = e.Kind, Lives = (byte)preview.Lives,
                    Consequence = preview.Consequence, Seconds = preview.DetentionSeconds,
                });
            }
            _send(NetMsg.Control, guard.Connection, w => view.Write(w));
        }

        private void SendControlClosed(ActorRuntime guard, string message)
        {
            _round.ControlTargets.Remove(guard.Id);
            if (!guard.HasConnection) return;
            var view = new ControlView { RoundId = _round.RoundId, Closed = true, Message = message };
            _send(NetMsg.Control, guard.Connection, w => view.Write(w));
        }

        private static bool HasLineOfSight(Vector3 from, Vector3 to, Transform self, Transform target)
        {
            var direction = to - from;
            var distance = direction.magnitude;
            if (distance < 0.01f) return true;
            var hits = Physics.RaycastAll(from, direction / distance, distance + 0.05f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.transform.IsChildOf(target)) return true;
                if (hit.transform.IsChildOf(self)) continue;
                if (hit.collider.GetComponentInParent<ActorNet>() != null) continue; // bodies do not block reaching past them
                return false;
            }
            return true;
        }
    }
}
