using System.Collections.Generic;
using System.Linq;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Npc;
using ProjectPrison.Domain.Schedule;
using ProjectPrison.World;
using UnityEngine;

namespace ProjectPrison.Services.Round
{
    internal enum NpcStepKind : byte
    {
        MoveTo,
        Use,
        Wait,
        PickUp,
        Exit,
    }

    internal sealed class NpcStep
    {
        public NpcStepKind Kind;
        public Vector3 Target;
        public Interactable Point;
        public WorldItem Item;
        public double Seconds;
        public double Until = -1;
        public bool Started;
        public int Attempts;
        public RouteId Route;
        public int ExitStage;
        /// <summary>While waiting: look at this point (group meeting spot), if set.</summary>
        public Vector3? FacePoint;
    }

    /// <summary>Per-NPC state. NPCs have no knowledge of hidden player identities (GDD 6.3).</summary>
    internal sealed class NpcAgent
    {
        public ushort ActorId;
        public NpcPersonality Personality;
        public NpcTraits Traits;
        public System.Random Rng;
        public double HoldUntil;
        public readonly List<NpcStep> Steps = new List<NpcStep>();
        public NpcStep Current;
        public int PlannedPhase = -1;
        public double PlanAt;
        public readonly List<Vector3> Path = new List<Vector3>();
        public int Corner;
        public Vector3 PathGoal = new Vector3(float.NaN, 0, 0);
        public Vector3 LastProgressPos;
        public double LastProgressTime;
        public int Repaths;
        public double NextItemCheck;
        public double NextEscapeCheck;
        public double DropAt = double.MaxValue;
        public float Yaw;
        public double NextLook;
        public ushort RetaliateAgainst;
        public double UnstickUntil;
        public float UnstickSide;
        public bool Hurry;
        public ushort LookAt;

        public void Interrupt(double now)
        {
            Steps.Clear();
            Current = null;
            PlannedPhase = -1;
            PlanAt = now + Rng.NextDouble() * 2;
            Path.Clear();
        }

        /// <summary>Hook for later behaviour (e.g. reactions after a task). Phase 1: the Use step ends on its own.</summary>
        public void OnChannelCompleted(TaskKind task) { }
    }

    /// <summary>
    /// NpcDirector (TEC-02, NPC-01..03): autonomous inmates following the day schedule, using the same task points,
    /// interaction rules, motor and speeds as humans. Personalities change probabilities, not scripts. Decisions are
    /// staggered by random start delays so NPCs do not all move at once.
    /// </summary>
    internal sealed class NpcDirector
    {
        private const float ArriveDistance = 0.7f;
        private const float UseDistance = 1.8f;
        private const float AvoidRadius = 1.6f;
        private const int GiveUpRepaths = 6;
        /// <summary>NPCs with the same group id meet at the same spots in their free time.</summary>
        private const int FriendGroups = 5;

        private readonly List<ServerMatch.ActorRuntime> _everyone = new List<ServerMatch.ActorRuntime>();

        private readonly ServerMatch _match;
        private readonly System.Random _rng;
        private readonly List<NpcPersonality> _personalities;
        private int _assigned;

        public NpcDirector(ServerMatch match, int seed)
        {
            _match = match;
            _rng = new System.Random(seed ^ 0x2c1b3c6d);
            _personalities = NpcPersonalityTable.Assign(64, new System.Random(seed ^ 0x7f4a7c15));
        }

        /// <summary>Creates an agent. A disconnected player's figure always becomes rule-abiding.</summary>
        public NpcAgent CreateAgent(ushort actorId, bool takeOver)
        {
            var personality = takeOver ? NpcPersonality.RuleAbiding : _personalities[_assigned++ % _personalities.Count];
            return new NpcAgent
            {
                ActorId = actorId,
                Personality = personality,
                Traits = NpcPersonalityTable.Get(personality),
                Rng = new System.Random(_rng.Next()),
                PlanAt = _rng.NextDouble() * 3,
            };
        }

        /// <summary>GRD-03: NPCs react to the alarm according to their personality; rebellious ones may ignore it.</summary>
        public void OnAlarm(double now)
        {
            foreach (var rt in _match.NpcRuntimes())
            {
                var a = rt.Npc;
                if (a.Personality == NpcPersonality.Rebellious && a.Rng.NextDouble() < 0.4) continue;
                a.Steps.Clear();
                a.Current = null;
                a.Path.Clear();
                var bed = OwnBed(rt);
                if (bed != null) a.Steps.Add(new NpcStep { Kind = NpcStepKind.MoveTo, Target = ApproachPoint(bed) });
                a.Steps.Add(new NpcStep { Kind = NpcStepKind.Wait, Seconds = 25 + a.Rng.NextDouble() * 10 });
                a.PlannedPhase = _match.CurrentPhaseIndex;
            }
        }

        public void OnPhaseChanged(int index, DayPhase phase, double now)
        {
            foreach (var rt in _match.NpcRuntimes())
                rt.Npc.PlanAt = now + rt.Npc.Rng.NextDouble() * rt.Npc.Traits.MaxStartDelaySeconds;
        }

        public void Tick(float deltaTime, double now)
        {
            _everyone.Clear();
            _everyone.AddRange(_match.ActiveRuntimes());
            foreach (var rt in _match.NpcRuntimes().ToList())
            {
                var agent = rt.Npc;
                if (_match.CustodyOf(rt.Id) != CustodyState.Free) continue;
                if (now < agent.HoldUntil || now < rt.FrozenUntil || rt.Channel != null)
                {
                    Idle(rt, agent, now);
                    continue;
                }

                if (agent.RetaliateAgainst != 0 && TryRetaliate(rt, agent)) continue;
                if (agent.PlannedPhase != _match.CurrentPhaseIndex && now >= agent.PlanAt) BuildPlan(rt, agent, now);
                CheckOpportunities(rt, agent, now);

                if (agent.Current == null)
                {
                    if (agent.Steps.Count > 0)
                    {
                        agent.Current = agent.Steps[0];
                        agent.Steps.RemoveAt(0);
                    }
                    else agent.Current = WanderStep(rt, agent);
                    agent.Path.Clear();
                    agent.Repaths = 0;
                }
                if (agent.Current != null) Execute(rt, agent, agent.Current, now);
            }
        }

        /// <summary>Hit NPCs sometimes hit back with the same combat rules (CMB-01: NPC brawls).</summary>
        private bool TryRetaliate(ServerMatch.ActorRuntime rt, NpcAgent a)
        {
            var target = _match.RuntimeOf(a.RetaliateAgainst);
            if (target == null || target.Gone || !target.Net || Vector3.Distance(target.Net.transform.position, rt.Net.transform.position) > 2.5f)
            {
                a.RetaliateAgainst = 0;
                return false;
            }
            FaceTowards(rt, target.Net.transform.position);
            var result = _match.Attack(rt, target, ProjectPrison.Domain.Security.AttackKind.Punch);
            if (result != ProjectPrison.Domain.Security.AttackResult.OnCooldown) a.RetaliateAgainst = 0;
            return true;
        }

        // ---------------------------------------------------------------- planning

        private void BuildPlan(ServerMatch.ActorRuntime rt, NpcAgent a, double now)
        {
            a.Steps.Clear();
            a.Current = null;
            a.PlannedPhase = _match.CurrentPhaseIndex;
            var phase = _match.CurrentPhase;
            var t = a.Traits;
            // Some hurry to the next appointment, the lazy ones never do.
            a.Hurry = a.Personality != NpcPersonality.Lazy && a.Rng.NextDouble() < (a.Personality == NpcPersonality.Nervous ? 0.6 : 0.3);
            switch (phase)
            {
                case DayPhase.MorningRollCall:
                    AddUse(a, OwnBed(rt));
                    if (a.Rng.NextDouble() >= t.SkipRollCallChance) AddRollCall(a);
                    break;
                case DayPhase.Breakfast:
                case DayPhase.Lunch:
                    AddUse(a, FreePoint(TaskKind.GetFood, a));
                    AddSpotVisit(a, NpcSpotKind.Canteen, 8, 18);
                    AddSpotVisit(a, NpcSpotKind.Canteen, 8, 18);
                    break;
                case DayPhase.Work:
                    var task = ServerMatch.TaskFor(rt.Job);
                    AddUse(a, FreePoint(task, a));
                    AddSpotVisit(a, rt.Job == JobAssignment.Workshop ? NpcSpotKind.Workshop : rt.Job == JobAssignment.Kitchen ? NpcSpotKind.Canteen : NpcSpotKind.Hall, 6, 14);
                    break;
                case DayPhase.FreeTime:
                    // Friends meet: the same group picks the same spot and stands around it facing each other.
                    if (a.Rng.NextDouble() < 0.55) AddGroupMeeting(a);
                    for (var i = 0; i < 2; i++) AddSpotVisit(a, PickFreeTimeSpot(a), 5, 12);
                    break;
                case DayPhase.EveningRollCall:
                    if (a.Rng.NextDouble() >= t.SkipRollCallChance) AddRollCall(a);
                    AddUse(a, FreePoint(TaskKind.GetFood, a));
                    break;
                case DayPhase.Night:
                    var bed = OwnBed(rt);
                    if (bed != null) a.Steps.Add(new NpcStep { Kind = NpcStepKind.MoveTo, Target = ApproachPoint(bed) });
                    a.Steps.Add(new NpcStep { Kind = NpcStepKind.Wait, Seconds = 600 });
                    break;
            }

            // NPCs must not be perfectly rule-abiding, otherwise every violation would reveal a human (NPC-01).
            if (a.Rng.NextDouble() < t.ForbiddenDetourChance)
            {
                var forbidden = ForbiddenSpot(rt, phase, a);
                if (forbidden.HasValue)
                {
                    var at = a.Rng.Next(0, a.Steps.Count + 1);
                    a.Steps.Insert(at, new NpcStep { Kind = NpcStepKind.Wait, Seconds = 15 + a.Rng.NextDouble() * 20 });
                    a.Steps.Insert(at, new NpcStep { Kind = NpcStepKind.MoveTo, Target = forbidden.Value });
                }
            }
        }

        private void AddUse(NpcAgent a, Interactable point)
        {
            if (point != null) a.Steps.Add(new NpcStep { Kind = NpcStepKind.Use, Point = point });
        }

        private void AddRollCall(NpcAgent a)
        {
            var zone = ZoneVolume.All.FirstOrDefault(z => z.kind == ZoneKind.RollCall);
            if (zone == null) return;
            a.Steps.Add(new NpcStep { Kind = NpcStepKind.MoveTo, Target = zone.RandomPointInside(a.Rng, 1.2f) });
            a.Steps.Add(new NpcStep { Kind = NpcStepKind.Wait, Seconds = 400 });
        }

        private void AddSpotVisit(NpcAgent a, NpcSpotKind kind, double minWait, double maxWait)
        {
            var spots = NpcSpot.All.Where(s => s.kind == kind).ToList();
            if (spots.Count == 0) return;
            var spot = spots[a.Rng.Next(spots.Count)];
            a.Steps.Add(new NpcStep { Kind = NpcStepKind.MoveTo, Target = Jitter(spot.transform.position, a) });
            a.Steps.Add(new NpcStep { Kind = NpcStepKind.Wait, Seconds = minWait + a.Rng.NextDouble() * (maxWait - minWait) });
        }

        private void AddGroupMeeting(NpcAgent a)
        {
            var spots = NpcSpot.All.Where(s => s.kind == NpcSpotKind.Yard || s.kind == NpcSpotKind.Hall).OrderBy(s => s.transform.position.x).ThenBy(s => s.transform.position.z).ToList();
            if (spots.Count == 0) return;
            var group = a.ActorId % FriendGroups;
            var spot = spots[(group * 7 + _match.CurrentPhaseIndex * 3) % spots.Count].transform.position;
            var angle = (float)(a.Rng.NextDouble() * Mathf.PI * 2);
            var place = spot + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (1.1f + (float)a.Rng.NextDouble() * 0.6f);
            a.Steps.Add(new NpcStep { Kind = NpcStepKind.MoveTo, Target = place });
            a.Steps.Add(new NpcStep { Kind = NpcStepKind.Wait, Seconds = 25 + a.Rng.NextDouble() * 35, FacePoint = spot });
        }

        private static NpcSpotKind PickFreeTimeSpot(NpcAgent a)
        {
            var roll = a.Rng.NextDouble();
            return roll < 0.5 ? NpcSpotKind.Yard : roll < 0.8 ? NpcSpotKind.Hall : NpcSpotKind.Showers;
        }

        private NpcStep WanderStep(ServerMatch.ActorRuntime rt, NpcAgent a)
        {
            var phase = _match.CurrentPhase;
            NpcSpotKind kind;
            switch (phase)
            {
                case DayPhase.MorningRollCall:
                case DayPhase.EveningRollCall: kind = NpcSpotKind.RollCall; break;
                case DayPhase.Breakfast:
                case DayPhase.Lunch: kind = NpcSpotKind.Canteen; break;
                case DayPhase.Work: kind = rt.Job == JobAssignment.Workshop ? NpcSpotKind.Workshop : rt.Job == JobAssignment.Kitchen ? NpcSpotKind.Canteen : NpcSpotKind.Hall; break;
                case DayPhase.Night:
                    return new NpcStep { Kind = NpcStepKind.Wait, Seconds = 30 };
                default: kind = PickFreeTimeSpot(a); break;
            }
            AddSpotVisit(a, kind, 4, 10);
            if (a.Steps.Count == 0) return new NpcStep { Kind = NpcStepKind.Wait, Seconds = 5 };
            var step = a.Steps[0];
            a.Steps.RemoveAt(0);
            return step;
        }

        private Vector3? ForbiddenSpot(ServerMatch.ActorRuntime rt, DayPhase phase, NpcAgent a)
        {
            var candidates = NpcSpot.All.Where(s =>
            {
                var zone = ZoneVolume.Resolve(s.transform.position, out var cell);
                return zone != ZoneKind.None && !AccessPolicy.IsAllowed(phase, zone, cell, rt.Cell, rt.Job);
            }).ToList();
            if (candidates.Count == 0) return null;
            return Jitter(candidates[a.Rng.Next(candidates.Count)].transform.position, a);
        }

        private static Interactable OwnBed(ServerMatch.ActorRuntime rt) =>
            Interactable.All.FirstOrDefault(p => p.Kind == InteractableKind.Task && p.Task == TaskKind.MakeBed && p.CellIndex == rt.Cell);

        private static Interactable FreePoint(TaskKind task, NpcAgent a)
        {
            var points = Interactable.All.Where(p => p.Kind == InteractableKind.Task && p.Task == task).ToList();
            return points.Count == 0 ? null : points[a.Rng.Next(points.Count)];
        }

        private static Vector3 Jitter(Vector3 p, NpcAgent a) =>
            p + new Vector3((float)(a.Rng.NextDouble() - 0.5) * 1.6f, 0f, (float)(a.Rng.NextDouble() - 0.5) * 1.6f);

        private static Vector3 ApproachPoint(Interactable point)
        {
            var p = point.transform.position;
            var forward = point.transform.forward;
            return new Vector3(p.x, 0f, p.z) + new Vector3(forward.x, 0f, forward.z).normalized * 1.0f;
        }

        // ---------------------------------------------------------------- opportunities (items, escape)

        private void CheckOpportunities(ServerMatch.ActorRuntime rt, NpcAgent a, double now)
        {
            var t = a.Traits;
            if (now >= a.DropAt)
            {
                a.DropAt = double.MaxValue;
                var slots = _match.RoundItems.InventoryOf(rt.Id);
                for (var i = 0; i < slots.Count; i++)
                    if (slots[i] != null)
                    {
                        _match.TryDrop(rt, i);
                        break;
                    }
            }

            if (t.PickUpChance > 0 && now >= a.NextItemCheck)
            {
                a.NextItemCheck = now + 5;
                if (a.Rng.NextDouble() < t.PickUpChance && _match.RoundItems.HasFreeSlot(rt.Id))
                {
                    var position = rt.Net.transform.position;
                    var item = WorldItem.All.Values.Where(w => w != null && Vector3.Distance(w.transform.position, position) < 7f)
                        .OrderBy(w => Vector3.Distance(w.transform.position, position)).FirstOrDefault();
                    if (item != null) PushFront(a, new NpcStep { Kind = NpcStepKind.PickUp, Item = item });
                }
            }

            if (t.EscapeChance > 0 && now >= a.NextEscapeCheck)
            {
                a.NextEscapeCheck = now + 10;
                var route = RouteId.None;
                foreach (var candidate in new[] { RouteId.Vent, RouteId.Maint, RouteId.Coop, RouteId.Gate })
                    if (_match.IsRouteOpen(candidate)) { route = candidate; break; }
                if (route != RouteId.None && a.Rng.NextDouble() < t.EscapeChance)
                {
                    a.Steps.Clear();
                    a.Current = new NpcStep { Kind = NpcStepKind.Exit, Route = route };
                    a.Path.Clear();
                }
            }
        }

        private static void PushFront(NpcAgent a, NpcStep step)
        {
            if (a.Current != null) a.Steps.Insert(0, a.Current);
            a.Current = step;
            a.Path.Clear();
            a.Repaths = 0;
        }

        // ---------------------------------------------------------------- execution

        private void Execute(ServerMatch.ActorRuntime rt, NpcAgent a, NpcStep step, double now)
        {
            switch (step.Kind)
            {
                case NpcStepKind.MoveTo:
                    if (MoveTowards(rt, a, step.Target, ArriveDistance, now) || a.Repaths > GiveUpRepaths) Done(a);
                    break;

                case NpcStepKind.Wait:
                    if (step.Until < 0) step.Until = now + step.Seconds;
                    if (step.FacePoint.HasValue && a.LookAt == 0) FaceTowards(rt, step.FacePoint.Value);
                    else Idle(rt, a, now);
                    if (now >= step.Until) Done(a);
                    break;

                case NpcStepKind.Use:
                    if (step.Point == null)
                    {
                        Done(a);
                        break;
                    }
                    if (step.Started)
                    {
                        Done(a); // channel finished (otherwise rt.Channel would still be set and we would idle)
                        break;
                    }
                    var eye = rt.Net.Motor.EyePosition;
                    var closest = step.Point.ClosestPoint(eye);
                    var flat = new Vector3(closest.x - eye.x, 0f, closest.z - eye.z).magnitude;
                    if (flat > UseDistance)
                    {
                        MoveTowards(rt, a, ApproachPoint(step.Point), 0.5f, now);
                        if (a.Repaths > 3) Done(a);
                        break;
                    }
                    FaceTowards(rt, closest);
                    var result = _match.TryInteractInternal(rt, step.Point.NetworkObject);
                    if (result == InteractionResult.Accepted) step.Started = true;
                    else if (result == InteractionResult.Busy && step.Attempts++ < 3) PushFront(a, new NpcStep { Kind = NpcStepKind.Wait, Seconds = 2 + a.Rng.NextDouble() * 2 });
                    else Done(a);
                    break;

                case NpcStepKind.PickUp:
                    if (step.Item == null || !step.Item.IsSpawned)
                    {
                        Done(a);
                        break;
                    }
                    if (!MoveTowards(rt, a, step.Item.transform.position, 1.2f, now))
                    {
                        if (a.Repaths > 3) Done(a);
                        break;
                    }
                    FaceTowards(rt, step.Item.transform.position);
                    if (_match.TryInteractInternal(rt, step.Item.NetworkObject) == InteractionResult.Accepted)
                        a.DropAt = now + 30 + a.Rng.NextDouble() * 60;
                    Done(a);
                    break;

                case NpcStepKind.Exit:
                    var anchors = SceneAnchors.Instance;
                    if (anchors == null || !_match.IsRouteOpen(step.Route))
                    {
                        Done(a);
                        break;
                    }
                    Transform entry, exit;
                    switch (step.Route)
                    {
                        case RouteId.Vent: entry = anchors.ventEntry; exit = anchors.ventExit; break;
                        case RouteId.Maint: entry = anchors.maintEntry; exit = anchors.maintExit; break;
                        case RouteId.Gate: entry = anchors.gateEntry; exit = anchors.gateExit; break;
                        default: entry = anchors.coopGate; exit = anchors.coopExit; break;
                    }
                    if (entry == null || exit == null)
                    {
                        Done(a);
                        break;
                    }
                    var target = step.ExitStage == 0 ? entry.position : exit.position;
                    if (MoveTowards(rt, a, target, 0.6f, now))
                    {
                        if (step.ExitStage == 0)
                        {
                            step.ExitStage = 1;
                            a.Path.Clear();
                        }
                        else Done(a);
                    }
                    if (a.Repaths > 4) Done(a);
                    break;
            }
        }

        private static void Done(NpcAgent a)
        {
            a.Current = null;
            a.Path.Clear();
        }

        private void Idle(ServerMatch.ActorRuntime rt, NpcAgent a, double now)
        {
            if (now >= a.NextLook)
            {
                a.NextLook = now + 2 + a.Rng.NextDouble() * 4;
                a.LookAt = 0;
                var near = NearestOther(rt, 3.5f);
                if (near != null && a.Rng.NextDouble() < 0.35 + a.Traits.LookAroundChance) a.LookAt = near.Id; // eye contact with people passing by
                else if (a.Rng.NextDouble() < a.Traits.LookAroundChance) a.Yaw = Mathf.Repeat(rt.Net.Motor.Yaw + (float)(a.Rng.NextDouble() - 0.5) * 160f, 360f);
                else a.Yaw = rt.Net.Motor.Yaw;
            }
            if (a.LookAt != 0)
            {
                var other = _match.RuntimeOf(a.LookAt);
                if (other != null && !other.Gone && other.Net && Vector3.Distance(other.Net.transform.position, rt.Net.transform.position) < 5f)
                {
                    var d = other.Net.transform.position - rt.Net.transform.position;
                    a.Yaw = Mathf.MoveTowardsAngle(rt.Net.Motor.Yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 120f * Time.deltaTime);
                }
                else a.LookAt = 0;
            }
            rt.Net.Motor.SetInput(new MotorInput { Yaw = a.Yaw, Crouch = NeedsCrouch(rt) });
        }

        private static void FaceTowards(ServerMatch.ActorRuntime rt, Vector3 point)
        {
            var d = point - rt.Net.transform.position;
            var yaw = new Vector2(d.x, d.z).sqrMagnitude > 0.001f ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : rt.Net.Motor.Yaw;
            rt.Net.Motor.SetInput(new MotorInput { Yaw = yaw, Crouch = NeedsCrouch(rt) });
        }

        /// <summary>Follows a NavMesh path with the shared motor. Returns true on arrival.</summary>
        private bool MoveTowards(ServerMatch.ActorRuntime rt, NpcAgent a, Vector3 goal, float arriveDistance, double now)
        {
            var position = rt.Net.transform.position;
            var flatToGoal = new Vector3(goal.x - position.x, 0f, goal.z - position.z);
            if (flatToGoal.magnitude <= arriveDistance)
            {
                rt.Net.Motor.SetInput(new MotorInput { Yaw = rt.Net.Motor.Yaw, Crouch = NeedsCrouch(rt) });
                return true;
            }

            if (a.Path.Count == 0 || (a.PathGoal - goal).sqrMagnitude > 0.25f)
            {
                a.PathGoal = goal;
                a.Corner = 1;
                a.LastProgressPos = position;
                a.LastProgressTime = now;
                if (!NavMeshBaker.TryPath(position, goal, a.Path))
                {
                    a.Path.Clear();
                    a.Path.Add(position);
                    a.Path.Add(goal);
                }
            }

            while (a.Corner < a.Path.Count - 1 && new Vector2(a.Path[a.Corner].x - position.x, a.Path[a.Corner].z - position.z).magnitude < 0.45f) a.Corner++;
            var corner = a.Path[Mathf.Min(a.Corner, a.Path.Count - 1)];
            var toCorner = new Vector3(corner.x - position.x, 0f, corner.z - position.z);
            var yaw = toCorner.sqrMagnitude > 0.001f ? Mathf.Atan2(toCorner.x, toCorner.z) * Mathf.Rad2Deg : rt.Net.Motor.Yaw;
            // Short back-off to the side after getting stuck (door jams, people in the way), else local avoidance.
            var move = now < a.UnstickUntil ? new Vector2(a.UnstickSide, -0.5f) : Avoid(rt, toCorner, new Vector2(0f, 1f));
            var sprint = a.Hurry && move.y > 0.9f && rt.Zone != ZoneKind.Cell && RemainingPath(a, position) > 14f;
            rt.Net.Motor.SetInput(new MotorInput { Move = move, Yaw = yaw, Sprint = sprint, Crouch = NeedsCrouch(rt) });

            if ((position - a.LastProgressPos).sqrMagnitude > 0.09f)
            {
                a.LastProgressPos = position;
                a.LastProgressTime = now;
            }
            else if (now - a.LastProgressTime > 1.5)
            {
                a.Repaths++;
                a.Path.Clear();
                a.LastProgressTime = now;
                a.UnstickUntil = now + 0.5 + a.Rng.NextDouble() * 0.5;
                a.UnstickSide = a.Rng.NextDouble() < 0.5 ? -1f : 1f;
            }
            return false;
        }

        /// <summary>
        /// Simple local avoidance: people ahead push the walker sideways (both keep right when meeting head-on) and
        /// slow it down when very close, so two NPCs in a doorway pass each other instead of pushing forever.
        /// </summary>
        private Vector2 Avoid(ServerMatch.ActorRuntime rt, Vector3 heading, Vector2 move)
        {
            if (heading.sqrMagnitude < 0.001f) return move;
            var forward = heading.normalized;
            var right = new Vector3(forward.z, 0f, -forward.x);
            var position = rt.Net.transform.position;
            var side = 0f;
            var slow = 1f;
            foreach (var other in _everyone)
            {
                if (other == rt || !other.Net) continue;
                var d = other.Net.transform.position - position;
                d.y = 0f;
                var dist = d.magnitude;
                if (dist > AvoidRadius || dist < 0.01f) continue;
                var ahead = Vector3.Dot(d, forward);
                if (ahead < 0f) continue;
                var lateral = Vector3.Dot(d, right);
                var weight = 1f - dist / AvoidRadius;
                side += (Mathf.Abs(lateral) < 0.25f ? 1f : -Mathf.Sign(lateral)) * weight;
                if (dist < 0.9f && ahead > 0.3f) slow = Mathf.Min(slow, 0.35f);
            }
            if (side == 0f && slow >= 1f) return move;
            return new Vector2(Mathf.Clamp(side, -1f, 1f) * 0.8f, move.y * slow);
        }

        private static float RemainingPath(NpcAgent a, Vector3 position)
        {
            var total = 0f;
            var from = position;
            for (var i = Mathf.Max(1, a.Corner); i < a.Path.Count; i++)
            {
                total += Vector3.Distance(from, a.Path[i]);
                from = a.Path[i];
            }
            return total;
        }

        private ServerMatch.ActorRuntime NearestOther(ServerMatch.ActorRuntime rt, float range)
        {
            ServerMatch.ActorRuntime best = null;
            var bestD = range;
            var position = rt.Net.transform.position;
            foreach (var other in _everyone)
            {
                if (other == rt || !other.Net) continue;
                var dist = Vector3.Distance(other.Net.transform.position, position);
                if (dist < bestD)
                {
                    bestD = dist;
                    best = other;
                }
            }
            return best;
        }

        private static bool NeedsCrouch(ServerMatch.ActorRuntime rt)
        {
            if (rt.Zone == ZoneKind.EscapeArea) return true;
            var anchors = SceneAnchors.Instance;
            return anchors != null && anchors.ventEntry != null && Vector3.Distance(rt.Net.transform.position, anchors.ventEntry.position) < 2.5f;
        }
    }

    public sealed partial class ServerMatch
    {
        // Narrow internal surface for the NpcDirector.
        internal IEnumerable<ActorRuntime> NpcRuntimes()
        {
            foreach (var rt in _round.Runtime.Values)
                if (rt.Npc != null && !rt.Gone && rt.Net) yield return rt;
        }

        internal IEnumerable<ActorRuntime> ActiveRuntimes()
        {
            foreach (var rt in _round.Runtime.Values)
                if (!rt.Gone && rt.Net) yield return rt;
        }

        internal int CurrentPhaseIndex => _round.PhaseIndex;
        internal DayPhase CurrentPhase => DaySchedule.Order[Mathf.Clamp(_round.PhaseIndex, 0, DaySchedule.Order.Length - 1)];
        internal CustodyState CustodyOf(ushort actorId) => _round.Custody.StateOf(actorId);
        internal ItemLedger RoundItems => _round.Items;
        internal ActorRuntime RuntimeOf(ushort actorId) => _round.Runtime.TryGetValue(actorId, out var rt) ? rt : null;
    }
}
