using System.Collections.Generic;
using NUnit.Framework;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Results;

namespace ProjectPrison.Tests.EditMode
{
    // RND-01, WIN-01, QA-31 (domain part)
    public class MatchLifecycleTests
    {
        [Test]
        public void FullCycle_FollowsStateDiagram()
        {
            var lifecycle = new MatchLifecycle();
            var seen = new List<MatchPhase>();
            lifecycle.PhaseChanged += (_, next) => seen.Add(next);

            Assert.IsTrue(lifecycle.TryBeginLoading());
            Assert.IsTrue(lifecycle.TryBeginPlaying());
            Assert.IsTrue(lifecycle.TryFinish());
            Assert.IsTrue(lifecycle.TryReturnToLobby());

            CollectionAssert.AreEqual(new[] { MatchPhase.Loading, MatchPhase.Playing, MatchPhase.Results, MatchPhase.Lobby }, seen);
        }

        [Test]
        public void InvalidTransitions_AreRejected()
        {
            var lifecycle = new MatchLifecycle();
            Assert.IsFalse(lifecycle.TryBeginPlaying(), "Lobby -> Playing must go through Loading");
            Assert.IsFalse(lifecycle.TryFinish());
            Assert.IsFalse(lifecycle.TryReturnToLobby());
            Assert.IsFalse(lifecycle.TryAbort());

            lifecycle.TryBeginLoading();
            Assert.IsFalse(lifecycle.TryBeginLoading(), "No second round while loading");
            Assert.IsFalse(lifecycle.TryFinish());
            Assert.AreEqual(MatchPhase.Loading, lifecycle.Phase);
        }

        [Test]
        public void EveryRound_GetsNewRoundId_AcrossRematches()
        {
            var lifecycle = new MatchLifecycle();
            var ids = new HashSet<int>();
            for (var i = 0; i < 4; i++)
            {
                lifecycle.TryBeginLoading();
                Assert.IsTrue(ids.Add(lifecycle.RoundId), "RoundId repeated");
                lifecycle.TryBeginPlaying();
                lifecycle.TryFinish();
                lifecycle.TryReturnToLobby();
            }
            Assert.AreEqual(4, ids.Count);
        }

        [Test]
        public void FailedLoadingAndAbort_ReturnToLobby()
        {
            var lifecycle = new MatchLifecycle();
            lifecycle.TryBeginLoading();
            Assert.IsTrue(lifecycle.TryFailLoading());
            Assert.AreEqual(MatchPhase.Lobby, lifecycle.Phase);

            lifecycle.TryBeginLoading();
            lifecycle.TryBeginPlaying();
            Assert.IsTrue(lifecycle.TryAbort());
            Assert.AreEqual(MatchPhase.Lobby, lifecycle.Phase);
        }

        [TestCase(0, RoundOutcome.GuardWin)]
        [TestCase(1, RoundOutcome.Draw)]
        [TestCase(2, RoundOutcome.InmateWin)]
        [TestCase(7, RoundOutcome.InmateWin)]
        public void Outcome_FollowsWinThreshold(int escapedHumans, RoundOutcome expected)
        {
            Assert.AreEqual(expected, RoundOutcomeRules.Resolve(escapedHumans));
        }
    }
}
