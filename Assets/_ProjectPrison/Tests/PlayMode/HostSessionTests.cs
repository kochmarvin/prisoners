using System;
using System.Collections;
using NUnit.Framework;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Infrastructure.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectPrison.Tests.PlayMode
{
    /// <summary>
    /// Single-process host tests (RND-01, NET-03, NET-04, QA-30, QA-31 partial).
    /// A full match needs a second connection; that part is covered by the multi-process smoke test (Docs/TEST_MATRIX.md).
    /// </summary>
    public class HostSessionTests
    {
        private const ushort Port = 7899;

        [UnitySetUp]
        public IEnumerator LoadBootstrap()
        {
            if (NetSession.Instance == null)
            {
                SceneManager.LoadScene(NetSession.BootstrapScene);
                yield return WaitUntil(() => SceneManager.GetActiveScene().name == NetSession.MainMenuScene, 10f);
            }
            Assert.IsNotNull(NetSession.Instance, "Bootstrap must create the persistent session");
        }

        [UnityTearDown]
        public IEnumerator Shutdown()
        {
            if (NetSession.Instance != null && NetSession.Instance.IsRunning) NetSession.Instance.Leave();
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == NetSession.MainMenuScene, 10f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Host_ReachesLobby_AndCannotStartAlone()
        {
            var session = NetSession.Instance;
            Assert.IsTrue(session.StartHost("TestHost", Port));
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Lobby", 10f);

            Assert.AreEqual(1, session.ServerLobby.Count);
            Assert.IsNotNull(session.Client.Lobby, "Host receives its own lobby snapshot");
            Assert.AreEqual(1, session.Client.Lobby.Members.Count);
            Assert.IsTrue(session.Client.Lobby.Members[0].IsYou);
            Assert.IsTrue(session.Client.Lobby.Members[0].IsHost);

            session.RequestLobbyUpdate(true, RolePreference.None);
            yield return null;
            Assert.AreEqual(LobbyStartError.TooFewPlayers, session.ServerMatch.ValidateStart());
            Assert.IsFalse(session.ServerMatch.TryStartMatch(out var error));
            Assert.AreEqual(LobbyStartError.TooFewPlayers, error);
            Assert.AreEqual(MatchPhase.Lobby, session.ServerMatch.Phase);
        }

        [UnityTest]
        public IEnumerator HostCommand_FromOtherConnection_IsRejected()
        {
            var session = NetSession.Instance;
            Assert.IsTrue(session.StartHost("TestHost", Port));
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Lobby", 10f);

            session.ServerMatch.HandleHostCommand(42, HostCommand.StartMatch, 0);
            session.ServerMatch.HandleHostCommand(42, HostCommand.SetAssignmentMode, (byte)RoleAssignmentMode.Preference);
            Assert.AreEqual(2, session.ServerMatch.RejectedHostCommands);
            Assert.AreEqual(MatchPhase.Lobby, session.ServerMatch.Phase);
            Assert.AreEqual(session.LobbySettings.AssignmentMode, session.ServerLobby.Mode, "Mode must not change through a forged command");
        }

        [UnityTest]
        public IEnumerator Interact_OutsideOfRound_IsRejected()
        {
            var session = NetSession.Instance;
            Assert.IsTrue(session.StartHost("TestHost", Port));
            yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Lobby", 10f);

            var stale = session.ServerMatch.HandleInteract(0, new InteractRequest { RoundId = 0, RequestId = 1, TargetNetworkObjectId = 1, ActionId = 1 });
            Assert.AreEqual(InteractionResult.StaleRound, stale);
            var forgedRound = session.ServerMatch.HandleInteract(0, new InteractRequest { RoundId = 5, RequestId = 2, TargetNetworkObjectId = 1, ActionId = 1 });
            Assert.AreEqual(InteractionResult.StaleRound, forgedRound);
        }

        [UnityTest]
        public IEnumerator ThreeHostSessions_StartWithFreshState()
        {
            var session = NetSession.Instance;
            for (var i = 0; i < 3; i++)
            {
                Assert.IsTrue(session.StartHost("TestHost" + i, Port), $"Host start {i}");
                yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Lobby", 10f);
                Assert.AreEqual(1, session.ServerLobby.Count, "No members carried over");
                Assert.AreEqual(0, session.ServerMatch.RoundId, "No round carried over");
                Assert.AreEqual(0, session.ServerMatch.RejectedHostCommands);
                Assert.IsNull(session.ServerMatch.Registry, "No registry outside a round");
                Assert.AreEqual("TestHost" + i, FirstName(session));

                session.Leave();
                yield return WaitUntil(() => SceneManager.GetActiveScene().name == NetSession.MainMenuScene && !session.IsRunning, 10f);
                Assert.IsNull(session.ServerLobby);
                Assert.IsNull(session.ServerMatch);
                Assert.IsNull(session.Client.Lobby);
                Assert.AreEqual(0, session.Client.Match.RoundId);
                yield return null;
            }
        }

        private static string FirstName(NetSession session)
        {
            foreach (var m in session.ServerLobby.MembersInJoinOrder) return m.Name;
            return null;
        }

        private static IEnumerator WaitUntil(Func<bool> condition, float timeoutSeconds)
        {
            var end = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for condition");
                yield return null;
            }
        }
    }
}
