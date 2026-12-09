using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Interaction;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Domain.Results;
using ProjectPrison.Domain.Rules;
using ProjectPrison.Domain.Security;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.Presentation.Player;
using ProjectPrison.Services.Round;
using ProjectPrison.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectPrison.Tests.PlayMode
{
    /// <summary>
    /// Phase 2 host logic in one process on the Synty map: records (INV-01), cameras and camera evidence (GRD-02, EVD-01),
    /// alarm (GRD-03), combat (CMB-01), give, steal and stashes (ITM-01), maintenance and gate routes (ESC).
    /// Setup uses development teleports; the multi-process test walks the real way.
    /// </summary>
    public class Phase2RoundTests
    {
        private const ushort Port = 7897;
        private NetSession _session;
        private uint _requestId = 5000;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            if (NetSession.Instance == null)
            {
                SceneManager.LoadScene(NetSession.BootstrapScene);
                yield return Wait(() => SceneManager.GetActiveScene().name == NetSession.MainMenuScene, 10f);
            }
            _session = NetSession.Instance;
            _session.GetComponent<LocalPlayerController>().enabled = false;
            _session.LobbySettings.DevAllowSolo = true;
            _session.LobbySettings.DevAllowShortRounds = true;
            _session.LobbySettings.DevRoundDurationOverrideSeconds = 900;
        }

        [UnityTearDown]
        public IEnumerator Teardown()
        {
            if (_session.IsRunning) _session.Leave();
            yield return Wait(() => SceneManager.GetActiveScene().name == NetSession.MainMenuScene && !_session.IsRunning, 10f);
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
            _session.ServerMatch.DevForcedRoutes = new[] { RouteId.Vent, RouteId.Coop, RouteId.Maint, RouteId.Gate };
            _session.ServerMatch.DevDisableEvents = true;
            Assert.IsTrue(_session.ServerMatch.TryStartMatch(out var error), error.ToString());
            yield return Wait(() => _session.ServerMatch.Phase == MatchPhase.Playing && _session.Client.HasActiveBinding, 15f);
        }

        // ------------------------------------------------------------------ guard tools

        [UnityTest]
        public IEnumerator Guard_Records_CameraEvidence_AndAlarm()
        {
            yield return StartSoloRound(RolePreference.Guard);
            var match = _session.ServerMatch;
            var guard = MyActor;

            // Records: complete list, no hidden flags on the client (INV-01).
            var records = Point(InteractableKind.RecordsTerminal);
            yield return StandAt(guard, records);
            Assert.AreEqual(InteractionResult.Accepted, Interact(records.NetworkObjectId));
            yield return Wait(() => _session.Client.Records != null && _session.Client.RecordsRound == match.RoundId, 5f);
            Assert.AreEqual(match.Registry.Actors.Count(a => a.Role == Role.Inmate), _session.Client.Records.Records.Count);
            Assert.IsEmpty(_session.Client.Records.HostAnomalies, "Hidden anomaly flags never leave the host");

            // Camera monitor: the guard watches camera 3 (canteen) from the security office.
            var terminal = Point(InteractableKind.CameraTerminal);
            yield return StandAt(guard, terminal);
            Assert.AreEqual(InteractionResult.Accepted, Interact(terminal.NetworkObjectId));
            yield return Wait(() => _session.Client.Self.CameraIndex >= 0, 5f);
            match.HandleCameraView(NetworkManager.ServerClientId, match.RoundId, 3);
            yield return Wait(() => _session.Client.Self.CameraIndex == 3, 5f);

            // Morning roll call: the canteen is forbidden. Only the camera can see the NPC there.
            var npc = match.Registry.Actors.First(a => !a.IsHuman && a.Role == Role.Inmate).ActorId;
            match.DebugHoldNpc(npc, 9999);
            match.DebugSetActiveElapsed(match.Schedule.StartOf(0) + 25);
            match.DebugTeleport(npc, new Vector3(9f, 0f, 6f), 0f);
            yield return Wait(() => match.Discipline.Evidence.Any(e => e.ActorId == npc && e.Kind == EvidenceKind.Camera), 10f);

            // Closing the monitor stops camera observation.
            match.HandleCameraView(NetworkManager.ServerClientId, match.RoundId, -1);
            yield return Wait(() => _session.Client.Self.CameraIndex < 0, 5f);

            // Alarm: triggers once, no stacking, then cooldown (GRD-03).
            var alarm = Point(InteractableKind.AlarmTerminal);
            yield return StandAt(guard, alarm);
            Assert.AreEqual(InteractionResult.Accepted, Interact(alarm.NetworkObjectId));
            Assert.IsTrue(match.Alarm.Active);
            yield return Wait(() => _session.Client.Match.AlarmActive, 5f);
            Assert.AreEqual(InteractionResult.OnCooldown, Interact(alarm.NetworkObjectId));
            match.DebugSetActiveElapsed(match.ActiveElapsed + 31);
            yield return Wait(() => !match.Alarm.Active && !_session.Client.Match.AlarmActive, 5f);
            Assert.AreEqual(InteractionResult.OnCooldown, Interact(alarm.NetworkObjectId), "Cooldown after the alarm");
        }

        [UnityTest]
        public IEnumerator Guard_BatonKnocksOut_RecoveryGivesImmunity()
        {
            yield return StartSoloRound(RolePreference.Guard);
            var match = _session.ServerMatch;
            var guard = MyActor;
            var npc = match.Registry.Actors.First(a => !a.IsHuman && a.Role == Role.Inmate).ActorId;
            match.DebugHoldNpc(npc, 9999);
            match.DebugTeleport(guard, new Vector3(10f, 0f, 15f), 90f);
            match.DebugTeleport(npc, new Vector3(11.3f, 0f, 15f), 270f);
            yield return Frames(5);
            var npcNet = match.SpawnedActors[npc];

            // Behind the guard: no hit.
            match.DebugTeleport(guard, new Vector3(10f, 0f, 15f), 270f);
            yield return Frames(3);
            match.HandleAttack(NetworkManager.ServerClientId, match.RoundId, npcNet.NetworkObjectId, AttackKind.Baton);
            Assert.IsFalse(match.Combat.IsKnockedOut(npc, match.ActiveElapsed), "Attacks need the target in front");

            match.DebugTeleport(guard, new Vector3(10f, 0f, 15f), 90f);
            yield return Frames(3);
            match.HandleAttack(NetworkManager.ServerClientId, match.RoundId, npcNet.NetworkObjectId, AttackKind.Baton);
            Assert.IsTrue(match.Combat.IsKnockedOut(npc, match.ActiveElapsed), "Baton knocks out");
            yield return Wait(() => npcNet.IsKnockedOutVisual, 3f);

            match.DebugSetActiveElapsed(match.ActiveElapsed + 4.1);
            yield return Wait(() => !npcNet.IsKnockedOutVisual, 5f);
            match.DebugTeleport(npc, new Vector3(11.3f, 0f, 15f), 270f);
            yield return Frames(3);
            match.HandleAttack(NetworkManager.ServerClientId, match.RoundId, npcNet.NetworkObjectId, AttackKind.Baton);
            Assert.IsFalse(match.Combat.IsKnockedOut(npc, match.ActiveElapsed), "Immunity after recovery prevents stun-lock");
        }

        // ------------------------------------------------------------------ inmate items

        [UnityTest]
        public IEnumerator Inmate_Stash_Give_Steal_KeepOneOwner()
        {
            yield return StartSoloRound(RolePreference.Inmate);
            var match = _session.ServerMatch;
            var me = MyActor;

            var token = WorldItem.All.Values.First(w => w.Kind == ItemKind.VentToken);
            var spot = FreeSpotNear(token.transform.position);
            match.DebugTeleport(me, spot, YawTowards(spot, token.transform.position));
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.Accepted, Interact(token.NetworkObjectId));
            Assert.IsTrue(match.Items.Holds(me, ItemKind.VentToken));
            var slot = SlotOf(me, ItemKind.VentToken);

            // Hide in a stash, then take it back. A search of the inmate would find nothing meanwhile.
            var stash = Interactable.All.First(p => p.Kind == InteractableKind.Stash && p.name == "Stash_Canteen");
            var stashId = (int)(stash.NetworkObjectId & 0x7fffffff);
            yield return StandAt(me, stash);
            Assert.AreEqual(InteractionResult.Accepted, Interact(stash.NetworkObjectId, (byte)(Interactable.ActionHideBase + slot)));
            Assert.IsFalse(match.Items.Holds(me, ItemKind.VentToken));
            Assert.AreEqual(1, match.Items.ItemsInStash(stashId).Count);
            Assert.AreEqual(InteractionResult.Accepted, Interact(stash.NetworkObjectId, Interactable.ActionTake));
            Assert.IsTrue(match.Items.Holds(me, ItemKind.VentToken));
            Assert.AreEqual(0, match.Items.ItemsInStash(stashId).Count);

            // Give to another inmate.
            var npc = match.Registry.Actors.First(a => !a.IsHuman && a.Role == Role.Inmate).ActorId;
            match.DebugHoldNpc(npc, 9999);
            match.DebugTeleport(me, new Vector3(10f, 0f, 15f), 90f);
            match.DebugTeleport(npc, new Vector3(11.3f, 0f, 15f), 270f);
            yield return Frames(5);
            var npcNet = match.SpawnedActors[npc];
            slot = SlotOf(me, ItemKind.VentToken);
            Assert.AreEqual(InteractionResult.Accepted, Interact(npcNet.NetworkObjectId, (byte)(Interactable.ActionGiveBase + slot)));
            Assert.IsTrue(match.Items.Holds(npc, ItemKind.VentToken));
            Assert.IsFalse(match.Items.Holds(me, ItemKind.VentToken));

            // Steal: refused face to face, works from behind after a 2 s channel.
            Assert.AreEqual(InteractionResult.NotNow, Interact(npcNet.NetworkObjectId, Interactable.ActionSteal));
            match.DebugTeleport(npc, new Vector3(11.3f, 0f, 15f), 90f);
            yield return Frames(3);
            Assert.AreEqual(InteractionResult.Accepted, Interact(npcNet.NetworkObjectId, Interactable.ActionSteal));
            yield return Wait(() => match.Items.Holds(me, ItemKind.VentToken), 5f);
            Assert.IsFalse(match.Items.Holds(npc, ItemKind.VentToken));
            Assert.AreEqual(1, match.Items.Items.Count(i => i.Kind == ItemKind.VentToken && i.OwnerActorId == me), "Exactly one owner");
            Assert.IsFalse(match.Discipline.Evidence.Any(e => e.Type == ViolationType.Theft), "Unseen theft gives no evidence");
        }

        // ------------------------------------------------------------------ routes

        [UnityTest]
        public IEnumerator Inmate_GateOpensOnlyInWindow_MaintRouteEscape()
        {
            yield return StartSoloRound(RolePreference.Inmate);
            var match = _session.ServerMatch;
            var me = MyActor;
            var anchors = SceneAnchors.Instance;

            // Main gate: closed outside the announced windows, open inside (ESC Gate).
            Assert.AreEqual(2, match.Gate.Windows.Count);
            Assert.IsFalse(match.Gate.IsOpen);
            match.DebugTeleport(me, anchors.gateExit.position, 270f);
            yield return Frames(10);
            match.TryGetActorDebug(me, out _, out _, out _, out var terminal);
            Assert.AreEqual(TerminalState.None, terminal, "Closed gate is no exit");
            match.DebugTeleport(me, new Vector3(10f, 0f, 15f), 0f);
            var window = match.Gate.Windows[0];
            match.DebugSetActiveElapsed(window.start + 1);
            yield return Wait(() => match.Gate.IsOpen && DoorNet.TryGet(ServerMatch.DoorMainGate, out var gate) && gate.IsOpen, 5f);
            match.DebugSetActiveElapsed(window.end + 1);
            yield return Wait(() => !match.Gate.IsOpen, 5f);

            // Maintenance route: red token at the station opens the maintenance door.
            var station = Point(InteractableKind.MaintStation);
            match.DebugTeleport(me, anchors.maintEntry.position, YawTowards(anchors.maintEntry.position, station.transform.position));
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.MissingItem, Interact(station.NetworkObjectId));
            var token = WorldItem.All.Values.First(w => w.Kind == ItemKind.MaintToken);
            var spot = FreeSpotNear(token.transform.position);
            match.DebugTeleport(me, spot, YawTowards(spot, token.transform.position));
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.Accepted, Interact(token.NetworkObjectId));
            match.DebugTeleport(me, anchors.maintEntry.position, YawTowards(anchors.maintEntry.position, station.transform.position));
            yield return Frames(5);
            Assert.AreEqual(InteractionResult.Accepted, Interact(station.NetworkObjectId));
            yield return Wait(() => match.Maint.State == RouteState.Ready, 8f);
            Assert.IsTrue(DoorNet.TryGet(ServerMatch.DoorMaint, out var door) && door.IsOpen);

            match.DebugTeleport(me, anchors.maintExit.position, 180f);
            yield return Wait(() => match.Phase == MatchPhase.Results, 5f);
            Assert.AreEqual(TerminalState.Escaped, match.Registry.Actors.Single(a => a.IsHuman).Terminal);
            Assert.AreEqual(RoundOutcome.Draw, match.CurrentSnapshot().Outcome);
        }

        [UnityTest]
        public IEnumerator RouteSubset_UnavailableRoutesStayShut()
        {
            Assert.IsTrue(_session.StartHost("Solo", Port));
            yield return Wait(() => SceneManager.GetActiveScene().name == "Lobby", 10f);
            _session.RequestLobbyUpdate(true, RolePreference.Inmate);
            yield return null;
            _session.ServerMatch.DevForcedRoutes = new[] { RouteId.Vent, RouteId.Gate };
            _session.ServerMatch.DevDisableEvents = true;
            Assert.IsTrue(_session.ServerMatch.TryStartMatch(out _));
            yield return Wait(() => _session.ServerMatch.Phase == MatchPhase.Playing && _session.Client.HasActiveBinding, 15f);
            var match = _session.ServerMatch;
            Assert.AreEqual(RouteState.Unavailable, match.Maint.State);
            Assert.AreEqual(RouteState.Unavailable, match.Coop.State);
            Assert.IsFalse(WorldItem.All.Values.Any(w => w.Kind == ItemKind.MaintToken), "No tokens for unavailable routes");
            Assert.IsTrue(WorldItem.All.Values.Any(w => w.Kind == ItemKind.VentToken));
            yield return Wait(() => _session.Client.Match.ActiveRoutesMask == (byte)((1 << (int)RouteId.Vent) | (1 << (int)RouteId.Gate)), 5f);
            var board = Point(InteractableKind.HintBoard);
            Assert.AreEqual(_session.Client.Match.ActiveRoutesMask, board.State, "Notice boards list only this round's routes");
        }

        // ------------------------------------------------------------------ helpers

        private ushort MyActor => _session.Client.Binding.ActorId;

        private static Interactable Point(InteractableKind kind) => Interactable.All.First(p => p.Kind == kind);

        private int SlotOf(ushort actor, ItemKind kind)
        {
            var slots = _session.ServerMatch.Items.InventoryOf(actor);
            for (var i = 0; i < slots.Count; i++) if (slots[i] != null && slots[i].Kind == kind) return i;
            return -1;
        }

        private IEnumerator StandAt(ushort actor, Interactable point)
        {
            var spot = FreeSpotNear(point.transform.position);
            _session.ServerMatch.DebugTeleport(actor, spot, YawTowards(spot, point.transform.position));
            yield return Frames(5);
        }

        private InteractionResult Interact(ulong targetNetworkObjectId, byte action = Interactable.ActionPrimary)
        {
            return _session.ServerMatch.HandleInteract(NetworkManager.ServerClientId, new InteractRequest
            {
                RoundId = _session.ServerMatch.RoundId, RequestId = _requestId++, TargetNetworkObjectId = targetNetworkObjectId, ActionId = action,
            });
        }

        private static Vector3 FreeSpotNear(Vector3 target)
        {
            foreach (var offset in new[] { new Vector3(0, 0, -1.1f), new Vector3(0, 0, 1.1f), new Vector3(1.1f, 0, 0), new Vector3(-1.1f, 0, 0), new Vector3(1.0f, 0, 1.0f), new Vector3(-1.0f, 0, -1.0f), new Vector3(1.0f, 0, -1.0f), new Vector3(-1.0f, 0, 1.0f) })
            {
                var p = new Vector3(target.x, 0f, target.z) + offset;
                var eye = p + Vector3.up * 1.5f;
                var aim = target - eye;
                if (Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.4f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Raycast(eye, aim.normalized, out var hit, aim.magnitude, ~0, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(FindPointRoot(target))) continue;
                return p;
            }
            return new Vector3(target.x, 0f, target.z) + new Vector3(0, 0, -1.1f);
        }

        private static Transform FindPointRoot(Vector3 position)
        {
            Transform best = null;
            var bestDistance = float.MaxValue;
            foreach (var p in Interactable.All)
            {
                var d = (p.transform.position - position).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = p.transform; }
            }
            foreach (var w in WorldItem.All.Values)
            {
                var d = (w.transform.position - position).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = w.transform; }
            }
            return best;
        }

        private static float YawTowards(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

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
