using System;
using System.Collections.Generic;
using System.Linq;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Escapes;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Schedule;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectPrison.Services.Round
{
    /// <summary>World side of the match: zones, items (ItemSystem), routes and exits (EscapeSystem), figures leaving the world.</summary>
    public sealed partial class ServerMatch
    {
        public const string DoorVentGrate = "VentGrate";
        public const string DoorYardGate = "YardGate";
        public const string DoorSecurity = "SecurityDoor";
        public const string DoorDetention = "DetentionDoor";

        private const int TokenCount = 2;
        private const double VentBlockSeconds = 90;
        private const double CoopBlockSeconds = 60;

        // ---------------------------------------------------------------- setup

        /// <summary>GEN-01 (Phase 1 subset): token positions vary per seed; fixed props always spawn.</summary>
        private void SpawnRoundItems(RoundContext round)
        {
            var anchors = Object.FindObjectsByType<ItemAnchor>(FindObjectsInactive.Exclude).OrderBy(a => a.name, StringComparer.Ordinal).ToList();
            // Tokens only for routes that exist this round, so nothing points to an inactive route (ESC-06).
            foreach (var (route, kind) in new[] { (RouteId.Vent, ItemKind.VentToken), (RouteId.Maint, ItemKind.MaintToken) })
            {
                if (!round.ActiveRoutes.Contains(route)) continue;
                var candidates = anchors.Where(a => a.tokenCandidate && a.tokenKind == kind).ToList();
                RoleAssigner.Shuffle(candidates, round.Rng);
                foreach (var anchor in candidates.Take(TokenCount)) SpawnWorldItem(round, kind, anchor.transform.position, 0);
            }
            foreach (var anchor in anchors.Where(a => !a.tokenCandidate && a.fixedKind != ItemKind.None))
                SpawnWorldItem(round, anchor.fixedKind, anchor.transform.position, 0);
        }

        private void ResetWorldState(RoundContext round)
        {
            SetDoor(DoorVentGrate, false);
            SetDoor(DoorYardGate, false);
            SetDoor(DoorSecurity, false);
            SetDoor(DoorDetention, true);
            SetDoor(DoorMainGate, false);
            SetDoor(DoorMaint, false);
            SyncRouteVisuals(round);
        }

        private static void SetDoor(string id, bool open)
        {
            if (DoorNet.TryGet(id, out var door)) door.ServerSetOpen(open);
        }

        // ---------------------------------------------------------------- zones

        private void UpdateZones()
        {
            foreach (var rt in _round.Runtime.Values)
            {
                if (rt.Gone || !rt.Net) continue;
                rt.Zone = ZoneVolume.Resolve(rt.Net.transform.position, out rt.ZoneCell);
            }
        }

        // ---------------------------------------------------------------- items

        private ushort SpawnWorldItem(RoundContext round, ItemKind kind, Vector3 position, ushort existingItemId)
        {
            var itemId = existingItemId;
            if (itemId == 0)
            {
                itemId = round.NextItemId++;
                round.Items.AddWorldItem(itemId, kind);
            }
            var item = Object.Instantiate(_itemPrefab, position + Vector3.up * 0.15f, Quaternion.Euler(0f, (itemId * 47) % 360, 0f));
            item.ServerPrepare(itemId, kind);
            item.NetworkObject.Spawn(true);
            round.WorldItems[itemId] = item;
            return itemId;
        }

        private void DespawnWorldItem(ushort itemId)
        {
            if (!_round.WorldItems.TryGetValue(itemId, out var item)) return;
            _round.WorldItems.Remove(itemId);
            if (item && item.NetworkObject.IsSpawned) item.NetworkObject.Despawn(true);
        }

        internal bool TryPickUp(ActorRuntime rt, WorldItem worldItem)
        {
            if (!rt.Net || worldItem == null || !_round.Items.TryPickUp(rt.Id, worldItem.ItemId, out _)) return false;
            DespawnWorldItem(worldItem.ItemId);
            rt.InventoryDirty = true;
            return true;
        }

        internal bool TryDrop(ActorRuntime rt, int slot)
        {
            if (!rt.Net || !_round.Items.TryDrop(rt.Id, slot, out var item)) return false;
            var position = rt.Net.transform.position + rt.Net.transform.forward * 0.7f;
            SpawnWorldItem(_round, item.Kind, position, item.ItemId);
            rt.InventoryDirty = true;
            return true;
        }

        public void HandleDrop(ulong sender, int roundId, byte slot)
        {
            if (Phase != Domain.Match.MatchPhase.Playing || _round == null || roundId != _round.RoundId) return;
            if (!TryGetSenderRuntime(sender, out var rt) || rt.Record.Terminal != TerminalState.None) return;
            if (_round.Custody.StateOf(rt.Id) == CustodyState.Cuffed) return;
            TryDrop(rt, slot);
        }

        private void SendInventory(ActorRuntime rt)
        {
            if (!rt.HasConnection) return;
            var message = new InventoryMessage { RoundId = _round.RoundId };
            var slots = _round.Items.InventoryOf(rt.Id);
            for (var i = 0; i < _round.Items.SlotCount; i++)
            {
                var item = i < slots.Count ? slots[i] : null;
                message.Slots.Add(new InventorySlotView { ItemId = item?.ItemId ?? 0, Kind = item?.Kind ?? ItemKind.None });
            }
            _send(NetMsg.Inventory, rt.Connection, w => message.Write(w));
            rt.InventoryDirty = false;
        }

        // ---------------------------------------------------------------- routes

        private void TickRoutes()
        {
            var now = ActiveNow;
            var changed = _round.Vent.Tick(now);
            changed |= _round.Coop.Tick(now);
            if (changed) SyncRouteVisuals(_round);
        }

        /// <summary>Visible and physical route state follow the authoritative route state (MAP-02).</summary>
        private void SyncRouteVisuals(RoundContext round)
        {
            SetDoor(DoorVentGrate, round.Vent.IsOpen);
            SetDoor(DoorYardGate, round.Coop.IsOpen);
            SetDoor(DoorMainGate, round.Gate.IsOpen);
            SetDoor(DoorMaint, round.Maint.IsOpen);
            foreach (var point in Interactable.All)
            {
                switch (point.Kind)
                {
                    case InteractableKind.VentPanel:
                        point.ServerSetState((byte)round.Vent.State);
                        point.ServerSetOn(round.Vent.IsOpen);
                        break;
                    case InteractableKind.CoopSwitch:
                        point.ServerSetState((byte)round.Coop.State);
                        point.ServerSetOn(round.Coop.IsOpen);
                        break;
                    case InteractableKind.SecurityConsole:
                        point.ServerSetState((byte)round.Coop.State);
                        point.ServerSetOn(round.Coop.State == RouteState.TemporarilyBlocked);
                        break;
                    case InteractableKind.MaintStation:
                        point.ServerSetState((byte)round.Maint.State);
                        point.ServerSetOn(round.Maint.IsOpen);
                        break;
                    case InteractableKind.GateConsole:
                        point.ServerSetState((byte)round.Gate.State);
                        point.ServerSetOn(round.Gate.IsOpen);
                        break;
                    case InteractableKind.HintBoard:
                        point.ServerSetState(RoutesMask(round.ActiveRoutes));
                        break;
                }
            }
        }

        // ---------------------------------------------------------------- exits

        /// <summary>ESC-01/ESC-05: the host checks every inmate inside an exit trigger atomically in the tick.</summary>
        private void CheckExits()
        {
            foreach (var rt in _round.Runtime.Values.ToList())
            {
                if (rt.Gone || rt.Role != Role.Inmate || !rt.Net) continue;
                foreach (var exit in ExitTrigger.All)
                {
                    if (!exit.Contains(rt.Net.transform.position)) continue;
                    var open = IsRouteOpen(exit.route);
                    var result = ExitRules.Validate(rt.Role, rt.Record.Terminal, _round.Custody.StateOf(rt.Id), open);
                    if (result == ExitResult.Escaped) MarkEscaped(rt);
                    break;
                }
            }
        }

        private void MarkEscaped(ActorRuntime rt)
        {
            if (!_round.Registry.TrySetTerminal(rt.Id, TerminalState.Escaped)) return;
            _round.Items.RemoveAllFrom(rt.Id, ItemLocation.Removed);
            rt.InventoryDirty = true;
            ClosePresence(rt.Id);
            RemoveFigure(rt);
            if (rt.Record.IsHuman)
            {
                // ESC-07: private personal win, no global notification.
                SendNotice(rt, "Du bist entkommen. Du schaust jetzt zu, das Rundenergebnis kommt am Ende.");
                foreach (var viewer in VisibilityPolicy.AffectedTeamViewers(_round.Registry, rt.Id)) SendTeam(viewer);
                RefreshSpectators();
            }
            else
            {
                _round.EscapedNpcs++;
            }
            CheckEarlyEnd();
        }

        /// <summary>The figure leaves the world (escape or elimination). Same handling for humans and NPCs.</summary>
        private void RemoveFigure(ActorRuntime rt)
        {
            if (rt.Gone) return;
            rt.Gone = true;
            rt.Channel = null;
            rt.Npc = null;
            if (_round.Custody.Cancel(rt.Id) && rt.Net) rt.Net.ServerSetCustody(CustodyState.Free);
            CancelChannelsTargeting(rt);
            _round.CameraViewers.Remove(rt.Id);
            _round.Combat.Clear(rt.Id);
            foreach (var key in _round.ControlTargets.Where(kv => kv.Value == rt.Id).Select(kv => kv.Key).ToList()) _round.ControlTargets.Remove(key);
            if (rt.Net && rt.Net.NetworkObject.IsSpawned) rt.Net.NetworkObject.Despawn(true);
            _round.Actors.Remove(rt.Id);
        }

        internal bool IsRouteOpen(RouteId route)
        {
            switch (route)
            {
                case RouteId.Vent: return _round.Vent.IsOpen;
                case RouteId.Coop: return _round.Coop.IsOpen;
                case RouteId.Gate: return _round.Gate.IsOpen;
                case RouteId.Maint: return _round.Maint.IsOpen;
                default: return false;
            }
        }

        private bool TryGetSenderRuntime(ulong sender, out ActorRuntime rt)
        {
            rt = null;
            return _round?.Registry != null && _round.Registry.TryGetBinding(sender, out var binding) && _round.Runtime.TryGetValue(binding.ActorId, out rt);
        }
    }
}
