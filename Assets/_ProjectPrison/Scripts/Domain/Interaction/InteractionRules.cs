using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;

namespace ProjectPrison.Domain.Interaction
{
    /// <summary>Server verdict on a RequestInteract. Values are part of the wire format; append only.</summary>
    public enum InteractionResult : byte
    {
        Accepted = 0,
        StaleRound = 1,
        Duplicate = 2,
        NotInMatch = 3,
        NoActor = 4,
        ActorInactive = 5,
        UnknownTarget = 6,
        OutOfRange = 7,
        NoLineOfSight = 8,
        RoleNotPermitted = 9,
        OnCooldown = 10,
        NotAuthorized = 11,
        UnknownAction = 12,
        Restrained = 13,
        NotNow = 14,
        NoFreeSlot = 15,
        MissingItem = 16,
        WrongAssignment = 17,
        Busy = 18,
        RouteBlocked = 19,
        AlreadyDone = 20,
    }

    /// <summary>All facts the host gathered for one request. The host fills this; nothing comes from the client except the target and action ids.</summary>
    public struct InteractionContext
    {
        public MatchPhase Phase;
        public bool HasBinding;
        public TerminalState ActorTerminal;
        public bool ActorRestrained;
        public Role ActorRole;
        public bool TargetExists;
        public bool ActionSupported;
        public RoleMask AllowedRoles;
        public float Distance;
        public float MaxDistance;
        public bool HasLineOfSight;
        public double Now;
        public double CooldownUntil;
    }

    /// <summary>InteractionSystem validation order (TEC-02, NET-01): phase, binding, actor state, target, action, role, range, line of sight, cooldown.</summary>
    public static class InteractionRules
    {
        public static InteractionResult Validate(in InteractionContext ctx)
        {
            if (ctx.Phase != MatchPhase.Playing) return InteractionResult.NotInMatch;
            if (!ctx.HasBinding) return InteractionResult.NoActor;
            if (ctx.ActorTerminal != TerminalState.None) return InteractionResult.ActorInactive;
            if (ctx.ActorRestrained) return InteractionResult.Restrained;
            if (!ctx.TargetExists) return InteractionResult.UnknownTarget;
            if (!ctx.ActionSupported) return InteractionResult.UnknownAction;
            if (!ctx.AllowedRoles.Allows(ctx.ActorRole)) return InteractionResult.RoleNotPermitted;
            if (ctx.Distance > ctx.MaxDistance) return InteractionResult.OutOfRange;
            if (!ctx.HasLineOfSight) return InteractionResult.NoLineOfSight;
            if (ctx.Now < ctx.CooldownUntil) return InteractionResult.OnCooldown;
            return InteractionResult.Accepted;
        }
    }
}
