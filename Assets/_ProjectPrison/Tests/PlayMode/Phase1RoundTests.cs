using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Results;
using ProjectPrison.Domain.Rules;
using ProjectPrison.Domain.Schedule;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.Presentation.Player;
using ProjectPrison.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectPrison.Tests.PlayMode
{
    /// <summary>
    /// Phase 1 acceptance logic in one process: a development-only solo host plays against the NPCs.
    /// Covers escape and exit validation (ESC-01, ESC-05, WIN-01), evidence and sanctions (EVD-01, PEN-01),
    /// custody (PEN-02), execution (PEN-03), roll call (EVD-01) and rematch reset (QA-31).
    /// Test setup moves figures with development teleports; the multi-process test walks the real way.
    /// </summary>
    public class Phase1RoundTests
    {
        private const ushort Port = 7898;
        private NetSession _session;
        private uint _requestId = 1000;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            if (NetSession.Instance == null)
            {
                SceneManager.LoadScene(NetSession.BootstrapScene);
                yield return Wait(() => SceneManager.GetActiveScene().name == NetSession.MainMenuScene, 10f);
            }
            _session = NetSession.Instance;
            // Test drives the host directly; the local first-person controller would overwrite the facing.
            _session.GetComponent<LocalPlayerController>().enabled = false;
            _session.LobbySettings.DevAllowSolo = true;
            _session.LobbySettings.DevAllowShortRounds = true;
            _session.LobbySettings.DevRoundDurationOverrideSeconds = 600;
        }

        [UnityTearDown]
        public IEnumerator Teardown()
        {
            if (_session.IsRunning) _session.Leave();
            yield return Wait(() => SceneManager.GetActiveScene().name == NetSession.MainMenuScene && !_session.IsRunning, 10f);
            _session.LobbySettings.DevAllowSolo = false;
            _session.LobbySettings.DevRoundDurationOverrideSeconds = 0;
            _session.GetComponent<LocalPlayerController>().enabled = true;
            yield return null;
        }

        private IEnumerator StartSoloRound(RolePreference preference)
        {
            Assert.IsTrue(_session.StartHost("Solo", Port));
            yield return Wait(() => SceneManager.GetActiveScene().name == "Lobby", 10f);
            _session.RequestLobbyUpdate(true, preference);
            yield return null;
            // Phase 2 picks a route subset per round; these Phase 1 tests need every route and no random events.
            _session.ServerMatch.DevForcedRoutes = new[] { RouteId.Vent, RouteId.Coop, RouteId.Maint, RouteId.Gate };
            _session.ServerMatch.DevDisableEvents = true;
            Assert.IsTrue(_session.ServerMatch.TryStartMatch(out var error), error.ToString());
            yield return Wait(() => _session.ServerMatch.Phase == MatchPhase.Playing && _session.Client.HasActiveBinding, 15f);
        }

        private InteractionResult Interact(ulong targetNetworkObjectId)
        {
            return _session.ServerMatch.HandleInteract(NetworkManager.ServerClientId, new InteractRequest
            {
                RoundId = _session.ServerMatch.RoundId, RequestId = _requestId++, TargetNetworkObjectId = targetNetworkObjectId, ActionId = Interactable.ActionPrimary,
            });
        }

        private ushort MyActor => _session.Client.Binding.ActorId;

        private static Vector3 FreeSpotNear(Vector3 target)
        {
            foreach (var offset in new[] { new Vector3(1.1f, 0, 0), new Vector3(-1.1f, 0, 0), new Vector3(0, 0, 1.1f), new Vector3(0, 0, -1.1f), new Vector3(1.4f, 0, 1.4f), new Vector3(-1.4f, 0, -1.4f) })
            {
                var p = new Vector3(target.x, 0f, target.z) + offset;
                if (!Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.6f, 0.36f, ~0, QueryTriggerInteraction.Ignore)) return p;
            }
            return new Vector3(target.x, 0f, target.z) + new Vector3(1.5f, 0, 0);
        }

        private static float YawTowards(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

        // ------------------------------------------------------------------ escape

        [UnityTest]
        public IEnumerator SoloInmate_EscapesThroughVent_RouteValidatedByHost_RoundEndsAsDraw_ThenRematchResets()
        {
            yield return StartSoloRound(RolePreference.Inmate);
            var match = _session.ServerMatch;
            Assert.AreEqual(Role.Inmate, _session.Client.MyRole);
            Assert.AreEqual(5, match.Discipline.LivesOf(MyActor));
            var firstRound = match.RoundId;

            // Exit without an open route does nothing (ESC-01).
            var anchors = SceneAnchors.Instance;
            match.DebugTeleport(MyActor, anchors.ventExit.position, 180f);
            yield return Frames(10);
            match.TryGetActorDebug(MyActor, out _, out _, out _, out var terminal);
            Assert.AreEqual(TerminalState.None, terminal, "Closed route must not count as escape");

            // Without the token the panel refuses.
            var panel = Interactable.All.Single(p => p.Kind == InteractableKind.VentPanel);
            match.DebugTeleport(MyActor, anchors.ventEntry.position, YawTowards(anchors.ventEntry.position, panel.transform.position));
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.MissingItem, Interact(panel.NetworkObjectId));

            // Pick up a token.
            var token = WorldItem.All.Values.First(w => w.Kind == ItemKind.VentToken);
            var spot = FreeSpotNear(token.transform.position);
            match.DebugTeleport(MyActor, spot, YawTowards(spot, token.transform.position));
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.Accepted, Interact(token.NetworkObjectId));
            Assert.IsTrue(match.Items.Holds(MyActor, ItemKind.VentToken));
            yield return Wait(() => _session.Client.Inventory != null && _session.Client.Inventory.Slots.Any(s => s.Kind == ItemKind.VentToken), 5f);

            // Install at the vent panel (5 s channel).
            match.DebugTeleport(MyActor, anchors.ventEntry.position, YawTowards(anchors.ventEntry.position, panel.transform.position));
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.Accepted, Interact(panel.NetworkObjectId));
            yield return Wait(() => match.Vent.State == RouteState.Ready, 8f);
            Assert.IsFalse(match.Items.Holds(MyActor, ItemKind.VentToken), "Token is installed, not duplicated");
            Assert.IsTrue(DoorNet.TryGet("VentGrate", out var grate) && grate.IsOpen, "Grate opens with the route");

            // Exit trigger with open route: escape decided by the host.
            match.DebugTeleport(MyActor, anchors.ventExit.position, 180f);
            yield return Wait(() => match.Phase == MatchPhase.Results, 5f);
            Assert.AreEqual(RoundOutcome.Draw, match.CurrentSnapshot().Outcome, "1 escaped human = draw");
            Assert.AreEqual(TerminalState.Escaped, match.Registry.Actors.Single(a => a.IsHuman).Terminal);
            yield return Wait(() => _session.Client.ResultsRound == firstRound, 5f);
            Assert.AreEqual(PersonalOutcome.Escaped, _session.Client.Results.Single().Outcome);

            // Rematch: fresh round state (QA-31).
            Assert.IsTrue(match.TryRematch());
            yield return Wait(() => SceneManager.GetActiveScene().name == "Lobby" && match.Phase == MatchPhase.Lobby, 10f);
            _session.RequestLobbyUpdate(true, RolePreference.Inmate);
            yield return null;
            Assert.IsTrue(match.TryStartMatch(out _));
            yield return Wait(() => match.Phase == MatchPhase.Playing && _session.Client.HasActiveBinding, 15f);
            Assert.AreNotEqual(firstRound, match.RoundId);
            Assert.AreEqual(RouteState.Available, match.Vent.State);
            Assert.AreEqual(2, WorldItem.All.Values.Count(w => w.Kind == ItemKind.VentToken), "Both tokens back in the world");
            Assert.AreEqual(5, match.Discipline.LivesOf(MyActor));
            Assert.IsEmpty(match.Discipline.Evidence);
            Assert.IsTrue(DoorNet.TryGet("VentGrate", out grate) && !grate.IsOpen);
        }

        // ------------------------------------------------------------------ evidence, sanctions, custody, execution

        [UnityTest]
        public IEnumerator Guard_NeedsEvidence_ObservedNpcViolation_Detention_ThenExecution()
        {
            yield return StartSoloRound(RolePreference.Guard);
            var match = _session.ServerMatch;
            Assert.AreEqual(Role.Guard, _session.Client.MyRole);
            var guard = MyActor;
            var npc = match.Registry.Actors.First(a => !a.IsHuman && a.Role == Role.Inmate).ActorId;
            match.DebugHoldNpc(npc, 9999);

            // Work phase, grace period over: the security office is forbidden for every inmate.
            match.DebugSetActiveElapsed(match.Schedule.StartOf(2) + 20);
            var guardPos = new Vector3(37f, 0f, 20f);
            var npcPos = new Vector3(40f, 0f, 20f);
            match.DebugTeleport(guard, guardPos, 90f);
            match.DebugTeleport(npc, new Vector3(10f, 0f, 15f), 0f); // hall: allowed
            yield return Frames(5);
            var npcNet = match.SpawnedActors[npc];

            // No control open, forged evidence id: nothing happens (QA-08).
            match.HandleControlRequest(NetworkManager.ServerClientId, match.RoundId, ControlOp.Sanction, npc, 999);
            Assert.AreEqual(5, match.Discipline.LivesOf(npc));

            // Violation observed by the guard (EVD-01 observation).
            match.DebugTeleport(npc, npcPos, 270f);
            yield return Wait(() => match.Discipline.Evidence.Any(e => e.ActorId == npc && e.Kind == EvidenceKind.Observation), 8f);
            var evidence = match.Discipline.Evidence.First(e => e.ActorId == npc);
            Assert.AreEqual(ViolationType.UnauthorizedPresence, evidence.Type);

            // Sanction requires an open control on that inmate.
            Assert.AreEqual(InteractionResult.Accepted, Interact(npcNet.NetworkObjectId));
            yield return Wait(() => _session.Client.Control != null && _session.Client.Control.TargetActorId == npc, 5f);
            Assert.AreEqual(1, _session.Client.Control.Evidence.Count, "Control view lists the discovered evidence");

            var rejectedBefore = match.RejectedSanctions;
            match.HandleControlRequest(NetworkManager.ServerClientId, match.RoundId, ControlOp.Sanction, npc, 999);
            Assert.AreEqual(rejectedBefore + 1, match.RejectedSanctions, "Unknown evidence rejected");
            Assert.AreEqual(5, match.Discipline.LivesOf(npc));

            match.HandleControlRequest(NetworkManager.ServerClientId, match.RoundId, ControlOp.Sanction, npc, evidence.EvidenceId);
            Assert.AreEqual(4, match.Discipline.LivesOf(npc));
            Assert.AreEqual(CustodyState.Cuffed, match.Custody.StateOf(npc));
            match.HandleControlRequest(NetworkManager.ServerClientId, match.RoundId, ControlOp.Sanction, npc, evidence.EvidenceId);
            Assert.AreEqual(4, match.Discipline.LivesOf(npc), "Same violation only once (QA-10)");

            // Transport into detention, then release (PEN-02).
            match.DebugTeleport(guard, new Vector3(44.5f, 0f, 20f), 90f);
            match.DebugTeleport(npc, new Vector3(46.5f, 0f, 20f), 270f);
            yield return Wait(() => match.Custody.StateOf(npc) == CustodyState.Detained, 5f);
            Assert.IsTrue(match.Custody.CanCuff(guard), "Cuffs return when detention starts");
            Assert.AreEqual(CustodyState.Detained, npcNet.VisibleCustody);
            match.DebugSetActiveElapsed(match.ActiveElapsed + 16);
            yield return Wait(() => match.Custody.StateOf(npc) == CustodyState.Free, 5f);

            // Last life: next sanction leads to the execution sequence (PEN-03).
            match.Discipline.RegisterInmate(npc, 1);
            match.DebugSetActiveElapsed(match.ActiveElapsed + 21); // past the post-release exemption, still in the work phase
            match.DebugTeleport(npc, new Vector3(10f, 0f, 15f), 0f);
            match.DebugTeleport(guard, guardPos, 90f);
            yield return Frames(10);
            match.DebugTeleport(npc, npcPos, 270f);
            yield return Wait(() => match.Discipline.OpenEvidenceAgainst(npc).Count > 0, 30f);
            var second = match.Discipline.OpenEvidenceAgainst(npc).First();
            Assert.AreEqual(InteractionResult.Accepted, Interact(npcNet.NetworkObjectId));
            match.HandleControlRequest(NetworkManager.ServerClientId, match.RoundId, ControlOp.Sanction, npc, second.EvidenceId);
            yield return Wait(() => match.Phase == MatchPhase.ExecutionSequence, 3f);
            var pausedAt = match.ActiveElapsed;
            Assert.AreEqual(InteractionResult.NotInMatch, Interact(npcNet.NetworkObjectId), "Requests rejected during the sequence (QA-14)");
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(pausedAt, match.ActiveElapsed, 0.0001, "Active clock paused");
            yield return Wait(() => match.Phase == MatchPhase.Playing, 10f);
            match.TryGetActorDebug(npc, out _, out _, out _, out var terminal);
            Assert.AreEqual(TerminalState.Eliminated, terminal);
            Assert.IsFalse(match.SpawnedActors.ContainsKey(npc), "Figure removed after the sequence");
        }

        // ------------------------------------------------------------------ search, confiscation, vent block

        [UnityTest]
        public IEnumerator Guard_SearchFindsContraband_SanctionConfiscates_AndBlocksVent()
        {
            yield return StartSoloRound(RolePreference.Guard);
            var match = _session.ServerMatch;
            var guard = MyActor;
            var npc = match.Registry.Actors.First(a => !a.IsHuman && a.Role == Role.Inmate).ActorId;
            match.DebugHoldNpc(npc, 9999);

            // Test setup: the NPC carries a token (the ledger is the authority; the world object is not involved here).
            var token = match.Items.Items.First(i => i.Kind == ItemKind.VentToken && i.Location == ItemLocation.World);
            Assert.IsTrue(match.Items.TryPickUp(npc, token.ItemId, out _));

            match.DebugTeleport(npc, new Vector3(10f, 0f, 15f), 0f);
            match.DebugTeleport(guard, new Vector3(10f, 0f, 16.7f), 180f);
            yield return Frames(5);
            var npcNet = match.SpawnedActors[npc];
            Assert.AreEqual(InteractionResult.Accepted, Interact(npcNet.NetworkObjectId));
            yield return Wait(() => _session.Client.Control != null && _session.Client.Control.TargetActorId == npc, 5f);
            Assert.IsEmpty(_session.Client.Control.Evidence, "Carrying alone is not evidence before a search");

            match.HandleControlRequest(NetworkManager.ServerClientId, match.RoundId, ControlOp.Search, npc, 0);
            yield return Wait(() => _session.Client.Control.Searched && _session.Client.Control.Evidence.Count == 1, 6f);
            CollectionAssert.Contains(_session.Client.Control.FoundItems, ItemKind.VentToken);
            var evidence = _session.Client.Control.Evidence[0];
            Assert.AreEqual(ViolationType.Contraband, evidence.Type);

            match.HandleControlRequest(NetworkManager.ServerClientId, match.RoundId, ControlOp.Search, npc, 0);
            yield return new WaitForSeconds(3.5f);
            Assert.AreEqual(1, match.Discipline.Evidence.Count(e => e.ActorId == npc), "Repeated search: still one episode");

            match.HandleControlRequest(NetworkManager.ServerClientId, match.RoundId, ControlOp.Sanction, npc, evidence.EvidenceId);
            Assert.AreEqual(4, match.Discipline.LivesOf(npc));
            Assert.AreEqual(ItemLocation.Confiscated, token.Location);
            Assert.IsFalse(match.Items.Holds(npc, ItemKind.VentToken));
            Assert.AreEqual(CustodyState.Free, match.Custody.StateOf(npc), "Confiscation needs no transport");

            // Guard blocks the vent panel (temporary block).
            var panel = Interactable.All.Single(p => p.Kind == InteractableKind.VentPanel);
            var anchors = SceneAnchors.Instance;
            match.DebugTeleport(guard, anchors.ventEntry.position, YawTowards(anchors.ventEntry.position, panel.transform.position));
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.Accepted, Interact(panel.NetworkObjectId));
            yield return Wait(() => match.Vent.State == RouteState.TemporarilyBlocked, 5f);
            Assert.AreEqual((byte)RouteState.TemporarilyBlocked, panel.State, "Visible panel state follows the route");
            Assert.AreEqual(InteractionResult.AlreadyDone, Interact(panel.NetworkObjectId));
        }

        // ------------------------------------------------------------------ roll call

        [UnityTest]
        public IEnumerator RollCallCheck_ListsAbsentees_ForGuardsOnly_OncePerRollCall()
        {
            yield return StartSoloRound(RolePreference.Guard);
            var match = _session.ServerMatch;
            var guard = MyActor;
            var evening = Array.IndexOf(DaySchedule.Order, DayPhase.EveningRollCall);
            var start = match.Schedule.StartOf(evening);
            var length = match.Schedule.EndOf(evening) - start;

            var board = Interactable.All.Single(p => p.Kind == InteractableKind.RollCallBoard);
            var spot = FreeSpotNear(board.transform.position);
            match.DebugTeleport(guard, spot, YawTowards(spot, board.transform.position));
            match.DebugSetActiveElapsed(start + length * 0.2);
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.NotNow, Interact(board.NetworkObjectId), "Too early in the roll call");

            match.DebugSetActiveElapsed(start + length * 0.5);
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.Accepted, Interact(board.NetworkObjectId));
            yield return Wait(() => _session.Client.RollCallPhase == evening, 8f);
            var npcsOnArea = match.Registry.Actors.Count(a => !a.IsHuman && a.Role == Role.Inmate && match.TryGetActorDebug(a.ActorId, out var z, out _, out _, out _) && z == ZoneKind.RollCall);
            Assert.Greater(_session.Client.RollCallAbsent.Count, 0, "Teleported clock: most NPCs could not reach the roll call");
            Assert.IsTrue(match.Discipline.Evidence.Any(e => e.Kind == EvidenceKind.RollCall));
            Assert.AreEqual(InteractionResult.AlreadyDone, Interact(board.NetworkObjectId), "One check per roll call");
            Debug.Log($"Roll call: {_session.Client.RollCallAbsent.Count} absent, {npcsOnArea} NPCs on the area");
        }

        // ------------------------------------------------------------------ helpers

        private static IEnumerator Frames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds)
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
