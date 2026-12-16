using System;
using System.Collections.Generic;
using System.Linq;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Results;
using ProjectPrison.Domain.Rules;
using ProjectPrison.Domain.Schedule;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.World;
using UnityEngine;

namespace ProjectPrison.Services.Round
{
    /// <summary>
    /// Round rules on the host: schedule, hidden violation episodes, observation evidence, roll call, custody,
    /// execution sequence, early end, private status and spectator data.
    /// </summary>
    public sealed partial class ServerMatch
    {
        private const double ObservationInterval = 0.25;
        private const float ObservationRange = 18f;
        private const float ObservationHalfAngle = 55f;
        private const double StatusInterval = 0.5;
        private const double ExecutionSequenceSeconds = 6;
        private const double ReleaseExemptSeconds = 20;

        private readonly List<PresenceSample> _samples = new List<PresenceSample>();
        private readonly List<PresenceEvent> _presenceEvents = new List<PresenceEvent>();
        private readonly List<CustodyRelease> _releases = new List<CustodyRelease>();

        // ---------------------------------------------------------------- tick

        public void Tick(float deltaTime)
        {
            if (_round == null || _round.Schedule == null) return;
            if (Phase == MatchPhase.ExecutionSequence)
            {
                TickExecutionSequence();
                return;
            }
            if (Phase != MatchPhase.Playing) return;

            _round.Clock.Advance(deltaTime);
            var now = ActiveNow;
            TrackDayPhase();

            _round.Npcs.Tick(deltaTime, now);
            TickCustodyMovement();
            foreach (var rt in _round.Runtime.Values)
                if (!rt.Gone && rt.Net) rt.Net.ServerSimulate(deltaTime);

            UpdateZones();
            UpdatePresence(now);
            if (now >= _round.NextObservation)
            {
                _round.NextObservation = now + ObservationInterval;
                CheckObservations(now);
            }
            TickChannels();
            TickRoutes();
            TickPhase2(now);
            CheckExits();
            if (Phase != MatchPhase.Playing || _round == null) return;
            TickCustody(now);
            UpdateDetentionDoor();

            if (_round.PendingExecutions.Count > 0)
            {
                StartExecutionSequence();
                return;
            }
            if (now >= _round.Schedule.TotalSeconds)
            {
                TryEndRound();
                return;
            }
            SendPrivateUpdates(now);
        }

        private void TrackDayPhase()
        {
            var index = _round.Schedule.IndexAt(ActiveNow);
            if (index == _round.PhaseIndex) return;
            _round.PhaseIndex = index;
            BroadcastMatch();
            _round.Npcs.OnPhaseChanged(index, DaySchedule.Order[index], ActiveNow);
        }

        // ---------------------------------------------------------------- presence and evidence

        private void UpdatePresence(double now)
        {
            _samples.Clear();
            foreach (var rt in _round.Runtime.Values)
            {
                if (rt.Gone || rt.Role != Role.Inmate) continue;
                _samples.Add(new PresenceSample
                {
                    ActorId = rt.Id,
                    Zone = rt.Zone,
                    CellIndex = rt.ZoneCell,
                    OwnCellIndex = rt.Cell,
                    Job = rt.Job,
                    Exempt = rt.Record.Terminal != TerminalState.None || _round.Custody.StateOf(rt.Id) != CustodyState.Free || now < rt.ExemptUntil,
                });
            }
            var index = _round.Schedule.IndexAt(now);
            var phase = DaySchedule.Order[index];
            _presenceEvents.Clear();
            _round.Presence.Update(now, phase, _round.Schedule.StartOf(index), _samples, _presenceEvents);
            _round.RollCall.Update(now, index, phase, _samples);

            foreach (var e in _presenceEvents)
            {
                if (e.Kind == PresenceEventKind.Started)
                {
                    var incident = _round.Discipline.OpenIncident(e.ActorId, e.Type, now, e.Zone);
                    _round.OpenPresenceIncident[e.ActorId] = incident.IncidentId;
                }
                else if (_round.OpenPresenceIncident.TryGetValue(e.ActorId, out var id))
                {
                    _round.Discipline.CloseIncident(id, now);
                    _round.OpenPresenceIncident.Remove(e.ActorId);
                }
            }
        }

        private void ClosePresence(ushort actorId)
        {
            _presenceEvents.Clear();
            _round.Presence.Forget(actorId, _presenceEvents);
            if (_round.OpenPresenceIncident.TryGetValue(actorId, out var id))
            {
                _round.Discipline.CloseIncident(id, ActiveNow);
                _round.OpenPresenceIncident.Remove(actorId);
            }
        }

        /// <summary>
        /// EVD-01 direct observation: distance, the guard's view direction and line of sight while the violation is
        /// happening. Evidence is recorded silently; the guard decides later in a control whether to act on it.
        /// </summary>
        private void CheckObservations(double now)
        {
            if (_round.OpenPresenceIncident.Count == 0) return;
            var guards = _round.Runtime.Values.Where(g => g.Role == Role.Guard && !g.Gone && g.Net && g.Record.Terminal == TerminalState.None).ToList();
            if (guards.Count == 0 && _round.CameraViewers.Count == 0) return;
            foreach (var pair in _round.OpenPresenceIncident)
            {
                if (_round.Discipline.HasEvidence(pair.Value) || !_round.Runtime.TryGetValue(pair.Key, out var target) || target.Gone || !target.Net) continue;
                var seen = false;
                foreach (var guard in guards)
                {
                    if (!Observes(guard, target)) continue;
                    _round.Discipline.Discover(pair.Value, guard.Id, EvidenceKind.Observation, now);
                    seen = true;
                    break;
                }
                if (seen) continue;
                foreach (var viewer in _round.CameraViewers)
                {
                    if (!CameraSees(viewer.Value, target)) continue;
                    _round.Discipline.Discover(pair.Value, viewer.Key, EvidenceKind.Camera, now);
                    break;
                }
            }
        }

        private static bool Observes(ActorRuntime guard, ActorRuntime target)
        {
            var eye = guard.Net.Motor.EyePosition;
            var chest = target.Net.transform.position + Vector3.up * 1.1f;
            var toTarget = chest - eye;
            var distance = toTarget.magnitude;
            if (distance > ObservationRange || distance < 0.01f) return false;
            var forward = Quaternion.Euler(0f, guard.Net.Motor.Yaw, 0f) * Vector3.forward;
            var flat = new Vector3(toTarget.x, 0f, toTarget.z);
            if (flat.sqrMagnitude > 0.01f && Vector3.Angle(forward, flat) > ObservationHalfAngle) return false;
            var hits = Physics.RaycastAll(eye, toTarget / distance, distance + 0.1f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.transform.IsChildOf(guard.Net.transform)) continue;
                return hit.transform.IsChildOf(target.Net.transform);
            }
            return false;
        }

        /// <summary>EVD-01 roll call: a completed check makes absences available to guards. Absence is not proof of an escape.</summary>
        private void DoRollCallCheck(ActorRuntime guard)
        {
            var now = ActiveNow;
            var index = _round.Schedule.IndexAt(now);
            if (!DaySchedule.IsRollCall(DaySchedule.Order[index]) || !_round.RollCall.TryMarkChecked(index)) return;
            var absent = new List<ushort>();
            foreach (var rt in _round.Runtime.Values)
            {
                if (rt.Role != Role.Inmate || _round.Custody.StateOf(rt.Id) != CustodyState.Free) continue;
                if (rt.Record.Terminal == TerminalState.ExecutionPending || rt.Record.Terminal == TerminalState.Eliminated) continue;
                if (_round.RollCall.WasPresent(index, rt.Id)) continue;
                absent.Add(rt.Record.PrisonerNumber);
                if (rt.Gone || rt.Record.Terminal != TerminalState.None) continue;
                var incident = _round.Discipline.OpenIncident(rt.Id, ViolationType.RoutineMiss, now, ZoneKind.None);
                _round.Discipline.CloseIncident(incident.IncidentId, now);
                _round.Discipline.Discover(incident.IncidentId, guard.Id, EvidenceKind.RollCall, now);
            }
            absent.Sort();
            var phaseIndex = (byte)index;
            foreach (var g in _round.Runtime.Values.Where(r => r.Role == Role.Guard && r.HasConnection))
                _send(NetMsg.RollCall, g.Connection, w =>
                {
                    w.WriteValueSafe(phaseIndex);
                    ListCodec.WriteNumbers(w, absent);
                });
            SendNotice(guard, absent.Count == 0 ? "Appell geprüft: alle anwesend." : $"Appell geprüft: {absent.Count} fehlen.");
        }

        // ---------------------------------------------------------------- custody

        /// <summary>PEN-02: a cuffed figure walks with its guard (same motor, same speed for humans and NPCs).</summary>
        private void TickCustodyMovement()
        {
            foreach (var record in _round.Custody.Records.ToList())
            {
                if (!_round.Runtime.TryGetValue(record.ActorId, out var target) || target.Gone || !target.Net) continue;
                if (record.State == CustodyState.Detained)
                {
                    if (target.Npc != null) target.Net.Motor.SetInput(new World.MotorInput { Yaw = target.Net.Motor.Yaw });
                    continue;
                }
                if (!_round.Runtime.TryGetValue(record.GuardActorId, out var guard) || guard.Gone || !guard.Net)
                {
                    _round.Custody.TryFree(record.ActorId);
                    target.Net.ServerSetCustody(CustodyState.Free);
                    continue;
                }
                var toGuard = guard.Net.transform.position - target.Net.transform.position;
                toGuard.y = 0f;
                var yaw = toGuard.sqrMagnitude > 0.01f ? Mathf.Atan2(toGuard.x, toGuard.z) * Mathf.Rad2Deg : target.Net.Motor.Yaw;
                var move = toGuard.magnitude > 1.6f ? new Vector2(0f, 1f) : Vector2.zero;
                target.Net.Motor.SetInput(new World.MotorInput { Move = move, Yaw = yaw, Sprint = toGuard.magnitude > 4f });

                if (target.Zone == ZoneKind.Detention && _round.Custody.TryDetain(target.Id, ActiveNow, _round.Schedule.TotalSeconds))
                {
                    target.Net.ServerSetCustody(CustodyState.Detained);
                    _round.Custody.TryGet(target.Id, out var detained);
                    SendNotice(target, $"Du bist in Haft ({Mathf.CeilToInt((float)(detained.DetainedUntil - ActiveNow))} s).");
                    SendNotice(guard, "Transport abgeschlossen.");
                }
            }
        }

        private void TickCustody(double now)
        {
            _releases.Clear();
            _round.Custody.Tick(now, _releases);
            foreach (var release in _releases)
            {
                if (!_round.Runtime.TryGetValue(release.ActorId, out var rt) || rt.Gone) continue;
                rt.Net.ServerSetCustody(CustodyState.Free);
                rt.ExemptUntil = now + ReleaseExemptSeconds;
                rt.Npc?.Interrupt(now);
                SendNotice(rt, release.TransportTimedOut ? "Der Transport wurde abgebrochen. Die Strafe bleibt bestehen." : "Du bist wieder frei.");
                if (release.TransportTimedOut && _round.Runtime.TryGetValue(release.GuardActorId, out var guard))
                    SendNotice(guard, "Transport-Zeitlimit überschritten, Handschellen gelöst.");
            }
        }

        private void UpdateDetentionDoor()
        {
            var anyDetained = false;
            var transportArriving = false;
            foreach (var record in _round.Custody.Records)
            {
                if (record.State == CustodyState.Detained) anyDetained = true;
                else if (_round.Runtime.TryGetValue(record.ActorId, out var rt) && (rt.Zone == ZoneKind.Security || rt.Zone == ZoneKind.Detention)) transportArriving = true;
            }
            SetDoor(DoorDetention, !anyDetained || transportArriving);
        }

        // ---------------------------------------------------------------- execution (PEN-03, placeholder presentation)

        private void StartExecutionSequence()
        {
            if (!_lifecycle.TryBeginExecutionSequence()) return;
            _round.Clock.Paused = true;
            _round.SequenceNumbers = _round.PendingExecutions.Select(id => _round.Runtime[id].Record.PrisonerNumber).ToArray();
            _round.SequenceEndServerTime = ServerNow + ExecutionSequenceSeconds;
            foreach (var rt in _round.Runtime.Values)
            {
                rt.Channel = null;
                if (rt.Net && !rt.Gone) rt.Net.Motor.ClearInput();
            }
            var anchors = SceneAnchors.Instance;
            if (anchors != null && anchors.executionChair != null && _round.Runtime.TryGetValue(_round.PendingExecutions[0], out var first) && first.Net)
            {
                first.Net.ServerTeleport(anchors.executionChair.position, anchors.executionChair.eulerAngles.y);
                if (first.Npc != null) first.Npc.Yaw = anchors.executionChair.eulerAngles.y;
            }
            BroadcastMatch();
        }

        private void TickExecutionSequence()
        {
            if (ServerNow < _round.SequenceEndServerTime) return;
            foreach (var id in _round.PendingExecutions)
            {
                if (!_round.Runtime.TryGetValue(id, out var rt)) continue;
                _round.Registry.TrySetTerminal(id, TerminalState.Eliminated);
                RemoveFigure(rt);
                if (rt.Record.IsHuman)
                {
                    SendNotice(rt, "Du bist ausgeschieden. Du schaust jetzt zu.");
                    foreach (var viewer in VisibilityPolicy.AffectedTeamViewers(_round.Registry, id)) SendTeam(viewer);
                }
            }
            _round.PendingExecutions.Clear();
            _round.SequenceNumbers = Array.Empty<ushort>();
            _round.Clock.Paused = false;
            _lifecycle.TryEndExecutionSequence();
            BroadcastMatch();
            RefreshSpectators();
            CheckEarlyEnd();
        }

        // ---------------------------------------------------------------- end conditions

        /// <summary>RND-01: early end when no human inmate is active any more (only if the round had human inmates).</summary>
        private void CheckEarlyEnd()
        {
            if (_round == null || Phase != MatchPhase.Playing) return;
            if (!_round.Registry.Actors.Any(a => a.IsHuman && a.Role == Role.Inmate)) return;
            var outcome = RoundResultBuilder.EarlyEnd(_round.Registry);
            if (!outcome.HasValue) return;
            if (outcome.Value == Domain.Results.RoundOutcome.Aborted) AbortToLobby("Alle Spieler-Häftlinge haben das Spiel verlassen. Runde abgebrochen.");
            else FinishRound(outcome.Value);
        }

        // ---------------------------------------------------------------- private updates

        private void SendPrivateUpdates(double now)
        {
            var sendStatus = now >= _round.NextStatus;
            if (sendStatus) _round.NextStatus = now + StatusInterval;
            foreach (var rt in _round.Runtime.Values)
            {
                if (!rt.HasConnection) continue;
                if (rt.InventoryDirty) SendInventory(rt);
                if (sendStatus) SendSelfStatus(rt, now);
            }
        }

        private void SendSelfStatus(ActorRuntime rt, double now)
        {
            var status = new SelfStatus
            {
                RoundId = _round.RoundId,
                Lives = rt.Role == Role.Inmate ? (byte)_round.Discipline.LivesOf(rt.Id) : (byte)255,
                Custody = _round.Custody.StateOf(rt.Id),
                Personal = RoundResultBuilder.ToOutcome(rt.Record.Terminal),
                Job = rt.Job,
                Cell = (sbyte)rt.Cell,
                SpectatorMode = rt.Record.Terminal == TerminalState.Escaped || rt.Record.Terminal == TerminalState.Eliminated,
                TaskHint = TaskHint(rt, out var dutyTask, out var dutyZone),
                DutyTask = dutyTask,
                DutyZone = dutyZone,
                CameraIndex = _round.CameraViewers.TryGetValue(rt.Id, out var cameraIndex) ? (sbyte)cameraIndex : (sbyte)-1,
                KnockedOut = _round.Combat.IsKnockedOut(rt.Id, now),
            };
            if (_round.Custody.TryGet(rt.Id, out var custody))
                status.CustodySecondsLeft = custody.State == CustodyState.Detained ? (float)(custody.DetainedUntil - now) : (float)(_round.Custody.TransportTimeoutSeconds - (now - custody.CuffedAt));
            if (rt.Channel != null)
            {
                status.ChannelTask = rt.Channel.Task;
                status.ChannelLabel = (byte)rt.Channel.Kind;
                status.ChannelSecondsLeft = (float)(rt.Channel.End - now);
                status.ChannelDuration = (float)rt.Channel.Duration;
            }
            if (rt.Role == Role.Guard)
            {
                status.CuffsFree = (byte)Math.Max(0, _round.Custody.CuffsPerGuard - _round.Custody.CuffsInUse(rt.Id));
                foreach (var record in _round.Custody.Records)
                    if (record.GuardActorId == rt.Id && record.State == CustodyState.Cuffed && _round.Runtime.TryGetValue(record.ActorId, out var t))
                        status.TransportNumber = t.Record.PrisonerNumber;
            }
            _send(NetMsg.Self, rt.Connection, w => status.Write(w));
        }

        /// <summary>
        /// UI-01 "Pflichtaufgabe": the next routine step, no hint about routes or suspicion. The duty target (task point
        /// or zone) lets the own HUD point at that routine step; it never names exits or other actors.
        /// </summary>
        private string TaskHint(ActorRuntime rt, out TaskKind dutyTask, out ZoneKind dutyZone)
        {
            dutyTask = TaskKind.None;
            dutyZone = ZoneKind.None;
            if (rt.Record.Terminal != TerminalState.None) return string.Empty;
            EnsureTaskPhase(rt);
            var index = _round.Schedule.IndexAt(ActiveNow);
            var phase = DaySchedule.Order[index];
            if (rt.Role == Role.Guard)
            {
                if (_round.ToiletClogged)
                {
                    dutyTask = TaskKind.Repair;
                    return "Störung: verstopfte Toilette (Duschraum)";
                }
                if (_round.CameraOfflineMask != 0 || _round.PowerOutUntil > ActiveNow)
                {
                    dutyZone = ZoneKind.Security;
                    return "Störung: Technik im Sicherheitsbüro prüfen (Sicherungskasten)";
                }
                if (DaySchedule.IsRollCall(phase))
                {
                    if (_round.RollCall.IsChecked(index)) return "Patrouille und Kontrollen";
                    dutyTask = TaskKind.RollCallCheck;
                    return "Appell prüfen (Tafel im Hof)";
                }
                if (phase == DayPhase.Work || phase == DayPhase.FreeTime)
                {
                    if (rt.Done.Contains(TaskKind.FacilityCheck)) return "Patrouille und Kontrollen";
                    dutyTask = TaskKind.FacilityCheck;
                    return "Anlage prüfen (Sicherheitsbüro)";
                }
                if (phase == DayPhase.Night) return "Nachtruhe überwachen";
                dutyZone = ZoneKind.Canteen;
                return "Kantine beaufsichtigen";
            }
            var present = _round.RollCall.WasPresent(index, rt.Id);
            switch (phase)
            {
                case DayPhase.MorningRollCall:
                    if (!present)
                    {
                        dutyZone = ZoneKind.RollCall;
                        return "Zum Appell auf den Hof (gelbe Fläche)";
                    }
                    if (rt.Done.Contains(TaskKind.MakeBed)) return "Frei bis zum Frühstück";
                    dutyTask = TaskKind.MakeBed;
                    return $"Bett machen (Zelle {rt.Cell + 1})";
                case DayPhase.Breakfast:
                case DayPhase.Lunch:
                    if (rt.Done.Contains(TaskKind.GetFood))
                    {
                        dutyZone = ZoneKind.Canteen;
                        return "Essen erledigt – bleib in der Kantine";
                    }
                    dutyTask = TaskKind.GetFood;
                    return "Essen abholen (Kantine)";
                case DayPhase.Work:
                    var task = TaskFor(rt.Job);
                    if (rt.Done.Contains(task)) return "Arbeit erledigt – frei bewegen";
                    dutyTask = task;
                    return rt.Job == JobAssignment.Kitchen ? "Arbeit: Küche (Herd in der Kantine)" : rt.Job == JobAssignment.Workshop ? "Arbeit: Werkstatt (Werkbank)" : "Arbeit: Reinigung (Putzstelle)";
                case DayPhase.FreeTime:
                    return "Freizeit – Zeit für Fluchtpläne";
                case DayPhase.EveningRollCall:
                    if (!present)
                    {
                        dutyZone = ZoneKind.RollCall;
                        return "Zum Abendappell auf den Hof (gelbe Fläche)";
                    }
                    if (rt.Done.Contains(TaskKind.GetFood)) return "Abendessen erledigt";
                    dutyTask = TaskKind.GetFood;
                    return "Abendessen abholen (Kantine)";
                default:
                    dutyZone = ZoneKind.Cell;
                    return $"Nachtruhe: in deine Zelle ({rt.Cell + 1})";
            }
        }

        /// <summary>SPC-01: spectators may follow active players; they receive the list only after leaving the round.</summary>
        private void RefreshSpectators()
        {
            if (_round == null) return;
            var active = new List<SpectateEntry>();
            foreach (var binding in _round.Registry.Bindings)
            {
                if (!_round.Registry.TryGetActor(binding.ActorId, out var actor) || actor.Terminal != TerminalState.None) continue;
                active.Add(new SpectateEntry { ActorId = binding.ActorId, Name = binding.DisplayName, Role = binding.Role });
            }
            var roundId = _round.RoundId;
            foreach (var binding in _round.Registry.Bindings)
            {
                if (!_round.Registry.TryGetActor(binding.ActorId, out var actor)) continue;
                if (actor.Terminal != TerminalState.Escaped && actor.Terminal != TerminalState.Eliminated) continue;
                _send(NetMsg.Spectate, binding.ConnectionId, w => ListCodec.WriteSpectate(w, roundId, active));
            }
        }

        // ---------------------------------------------------------------- human input

        public void HandleInput(ulong sender, in InputMessage input)
        {
            if (Phase != MatchPhase.Playing || _round == null || input.RoundId != _round.RoundId) return;
            if (!TryGetSenderRuntime(sender, out var rt) || rt.Gone || rt.Record.Terminal != TerminalState.None) return;
            if (_round.Custody.StateOf(rt.Id) == CustodyState.Cuffed || _round.Combat.IsKnockedOut(rt.Id, ActiveNow)) return;
            if (_round.LastInputSequence.TryGetValue(sender, out var last) && input.Sequence <= last) return;
            _round.LastInputSequence[sender] = input.Sequence;

            rt.Net.Motor.SetInput(new World.MotorInput
            {
                Move = new Vector2(input.MoveX, input.MoveZ),
                Yaw = input.Yaw,
                Pitch = input.Pitch,
                Sprint = (input.Flags & InputMessage.FlagSprint) != 0,
                Crouch = (input.Flags & InputMessage.FlagCrouch) != 0,
                JumpCounter = input.JumpCounter,
            });
        }
    }
}
