using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectPrison.Domain.Lobby;

namespace ProjectPrison.Tests.EditMode
{
    // LOB-01, LOB-02, QA-01, QA-02 (Phase 0 subset: Random + Preference)
    public class LobbyAndRoleTests
    {
        private static List<RoleCandidate> Candidates(int count, RolePreference pref = RolePreference.None)
        {
            return Enumerable.Range(1, count).Select(i => new RoleCandidate((ulong)i, pref)).ToList();
        }

        [TestCase(4, 1)]
        [TestCase(5, 2)]
        [TestCase(6, 2)]
        [TestCase(8, 2)]
        [TestCase(9, 3)]
        [TestCase(10, 3)]
        [TestCase(12, 3)]
        public void RandomAssignment_UsesRecommendedQuota(int players, int expectedGuards)
        {
            for (var seed = 0; seed < 50; seed++)
            {
                var roles = RoleAssigner.Assign(Candidates(players), RoleAssignmentMode.Random, new Random(seed));
                Assert.AreEqual(players, roles.Count);
                Assert.AreEqual(expectedGuards, roles.Values.Count(r => r == Role.Guard));
                Assert.AreEqual(players - expectedGuards, roles.Values.Count(r => r == Role.Inmate));
            }
        }

        [Test]
        public void RandomAssignment_VariesWhoBecomesGuard()
        {
            var guardsSeen = new HashSet<ulong>();
            for (var seed = 0; seed < 100; seed++)
            {
                var roles = RoleAssigner.Assign(Candidates(4), RoleAssignmentMode.Random, new Random(seed));
                guardsSeen.Add(roles.Single(kv => kv.Value == Role.Guard).Key);
            }
            Assert.AreEqual(4, guardsSeen.Count, "Every player should be able to become the guard");
        }

        [Test]
        public void PreferenceAssignment_HonoursGuardPreferenceWithinQuota()
        {
            var candidates = Candidates(6, RolePreference.Inmate);
            candidates[2] = new RoleCandidate(3, RolePreference.Guard);
            candidates[4] = new RoleCandidate(5, RolePreference.None);
            for (var seed = 0; seed < 50; seed++)
            {
                var roles = RoleAssigner.Assign(candidates, RoleAssignmentMode.Preference, new Random(seed));
                Assert.AreEqual(Role.Guard, roles[3]);
                Assert.AreEqual(Role.Guard, roles[5], "No-preference player fills the second guard seat before inmate-preferring players");
                Assert.AreEqual(2, roles.Values.Count(r => r == Role.Guard));
            }
        }

        [Test]
        public void PreferenceAssignment_NeverLeavesTeamEmpty_WhenEveryoneWantsGuard()
        {
            var roles = RoleAssigner.Assign(Candidates(4, RolePreference.Guard), RoleAssignmentMode.Preference, new Random(1));
            Assert.AreEqual(1, roles.Values.Count(r => r == Role.Guard));
            Assert.AreEqual(3, roles.Values.Count(r => r == Role.Inmate));
        }

        [Test]
        public void Assignment_ThrowsForSinglePlayer()
        {
            Assert.Throws<InvalidOperationException>(() => RoleAssigner.Assign(Candidates(1), RoleAssignmentMode.Random, new Random(1)));
        }

        [Test]
        public void StartValidation_EnforcesPlayerCountAndReady()
        {
            var settings = new LobbySettings();
            Assert.AreEqual(LobbyStartError.TooFewPlayers, LobbyRules.ValidateStart(settings, 3, 3));
            Assert.AreEqual(LobbyStartError.NotAllReady, LobbyRules.ValidateStart(settings, 4, 3));
            Assert.AreEqual(LobbyStartError.None, LobbyRules.ValidateStart(settings, 4, 4));
            Assert.AreEqual(LobbyStartError.TooManyPlayers, LobbyRules.ValidateStart(settings, 13, 13));

            settings.DevAllowSmallLobby = true;
            Assert.AreEqual(LobbyStartError.None, LobbyRules.ValidateStart(settings, 2, 2));
            Assert.AreEqual(LobbyStartError.TooFewPlayers, LobbyRules.ValidateStart(settings, 1, 1));
        }

        [Test]
        public void RoundDuration_IsClampedTo20To30Minutes_UnlessDevOverride()
        {
            var settings = new LobbySettings { RoundDurationSeconds = 5 };
            Assert.AreEqual(LobbySettings.MinRoundSeconds, settings.EffectiveRoundDurationSeconds);
            settings.RoundDurationSeconds = 99999;
            Assert.AreEqual(LobbySettings.MaxRoundSeconds, settings.EffectiveRoundDurationSeconds);

            settings.DevRoundDurationOverrideSeconds = 60;
            Assert.AreEqual(LobbySettings.MaxRoundSeconds, settings.EffectiveRoundDurationSeconds, "Override needs the dev flag");
            settings.DevAllowShortRounds = true;
            Assert.AreEqual(60, settings.EffectiveRoundDurationSeconds);
        }
    }
}
