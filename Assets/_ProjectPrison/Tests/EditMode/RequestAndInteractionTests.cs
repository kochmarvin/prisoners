using NUnit.Framework;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Networking;

namespace ProjectPrison.Tests.EditMode
{
    // NET-01, NET-03, QA-30 (domain part)
    public class RequestAndInteractionTests
    {
        private static InteractionContext ValidContext() => new InteractionContext
        {
            Phase = MatchPhase.Playing,
            HasBinding = true,
            ActorTerminal = TerminalState.None,
            ActorRole = Role.Inmate,
            TargetExists = true,
            ActionSupported = true,
            AllowedRoles = RoleMask.Any,
            Distance = 1f,
            MaxDistance = 3f,
            HasLineOfSight = true,
            Now = 10,
            CooldownUntil = 0,
        };

        [Test]
        public void ValidRequest_IsAccepted()
        {
            Assert.AreEqual(InteractionResult.Accepted, InteractionRules.Validate(ValidContext()));
        }

        [Test]
        public void InmateUsingGuardOnlyObject_IsRejected()
        {
            var ctx = ValidContext();
            ctx.AllowedRoles = RoleMask.Guard;
            Assert.AreEqual(InteractionResult.RoleNotPermitted, InteractionRules.Validate(ctx));
            ctx.ActorRole = Role.Guard;
            Assert.AreEqual(InteractionResult.Accepted, InteractionRules.Validate(ctx));
        }

        [Test]
        public void EachFailedCheck_HasItsOwnResult()
        {
            var ctx = ValidContext(); ctx.Phase = MatchPhase.Results;
            Assert.AreEqual(InteractionResult.NotInMatch, InteractionRules.Validate(ctx));
            ctx = ValidContext(); ctx.HasBinding = false;
            Assert.AreEqual(InteractionResult.NoActor, InteractionRules.Validate(ctx));
            ctx = ValidContext(); ctx.ActorTerminal = TerminalState.Escaped;
            Assert.AreEqual(InteractionResult.ActorInactive, InteractionRules.Validate(ctx));
            ctx = ValidContext(); ctx.TargetExists = false;
            Assert.AreEqual(InteractionResult.UnknownTarget, InteractionRules.Validate(ctx));
            ctx = ValidContext(); ctx.ActionSupported = false;
            Assert.AreEqual(InteractionResult.UnknownAction, InteractionRules.Validate(ctx));
            ctx = ValidContext(); ctx.Distance = 3.01f;
            Assert.AreEqual(InteractionResult.OutOfRange, InteractionRules.Validate(ctx));
            ctx = ValidContext(); ctx.HasLineOfSight = false;
            Assert.AreEqual(InteractionResult.NoLineOfSight, InteractionRules.Validate(ctx));
            ctx = ValidContext(); ctx.CooldownUntil = 10.5;
            Assert.AreEqual(InteractionResult.OnCooldown, InteractionRules.Validate(ctx));
        }

        [Test]
        public void RoleNone_IsNeverPermitted()
        {
            var ctx = ValidContext();
            ctx.ActorRole = Role.None;
            Assert.AreEqual(InteractionResult.RoleNotPermitted, InteractionRules.Validate(ctx));
        }

        [Test]
        public void RequestGuard_RejectsOldRound_AndAnswersDuplicatesIdempotently()
        {
            var guard = new RequestGuard<InteractionResult>(5);
            Assert.AreEqual(RequestCheck.StaleRound, guard.Check(1, 4, 1, out _));
            Assert.AreEqual(RequestCheck.Fresh, guard.Check(1, 5, 1, out _));
            guard.Remember(1, 1, InteractionResult.Accepted);

            Assert.AreEqual(RequestCheck.Duplicate, guard.Check(1, 5, 1, out var cached));
            Assert.AreEqual(InteractionResult.Accepted, cached);
            Assert.AreEqual(RequestCheck.Fresh, guard.Check(2, 5, 1, out _), "RequestIds are scoped per sender connection");

            guard.Reset(6);
            Assert.AreEqual(RequestCheck.StaleRound, guard.Check(1, 5, 1, out _), "Replay from the previous round");
            Assert.AreEqual(RequestCheck.Fresh, guard.Check(1, 6, 1, out _));
        }

        [Test]
        public void RequestGuard_RoundZero_IsAlwaysStale()
        {
            var guard = new RequestGuard<InteractionResult>(0);
            Assert.AreEqual(RequestCheck.StaleRound, guard.Check(1, 0, 1, out _));
        }
    }
}
