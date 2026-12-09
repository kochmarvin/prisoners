using System;
using System.Collections.Generic;

namespace ProjectPrison.Domain.Items
{
    /// <summary>Item definitions (ITM-01). Values are part of the wire format. No recipes, no crafting, no currency.</summary>
    public enum ItemKind : byte
    {
        None = 0,
        Broom = 1,
        Tray = 2,
        VentToken = 3,
        Note = 4,
        MaintToken = 5,
    }

    public enum ItemLegality : byte
    {
        Legal = 0,
        ForbiddenForInmates = 1,
    }

    public sealed class ItemDefinition
    {
        public ItemKind Kind { get; }
        public string DisplayName { get; }
        public ItemLegality Legality { get; }

        public ItemDefinition(ItemKind kind, string displayName, ItemLegality legality)
        {
            Kind = kind;
            DisplayName = displayName;
            Legality = legality;
        }
    }

    /// <summary>Static content (PROPOSAL items from GDD 4.3). Legality is data, not code paths.</summary>
    public static class ItemCatalog
    {
        private static readonly Dictionary<ItemKind, ItemDefinition> Definitions = new Dictionary<ItemKind, ItemDefinition>
        {
            { ItemKind.Broom, new ItemDefinition(ItemKind.Broom, "Besen", ItemLegality.Legal) },
            { ItemKind.Tray, new ItemDefinition(ItemKind.Tray, "Tablett", ItemLegality.Legal) },
            { ItemKind.VentToken, new ItemDefinition(ItemKind.VentToken, "Blaue Wartungsmarke", ItemLegality.ForbiddenForInmates) },
            { ItemKind.Note, new ItemDefinition(ItemKind.Note, "Zettel", ItemLegality.Legal) },
            { ItemKind.MaintToken, new ItemDefinition(ItemKind.MaintToken, "Rote Wartungsmarke", ItemLegality.ForbiddenForInmates) },
        };

        public static ItemDefinition Get(ItemKind kind) => Definitions.TryGetValue(kind, out var d) ? d : null;
        public static string Name(ItemKind kind) => Get(kind)?.DisplayName ?? kind.ToString();
        public static bool IsForbiddenForInmates(ItemKind kind) => Get(kind)?.Legality == ItemLegality.ForbiddenForInmates;
    }

    /// <summary>GDD 19.2: an item has exactly one location.</summary>
    public enum ItemLocation : byte
    {
        World = 0,
        Inventory = 1,
        Confiscated = 2,
        Installed = 3,
        Removed = 4,
        /// <summary>In a hiding place; not part of any inventory, so searches do not find it (ITM-01).</summary>
        Hidden = 5,
    }

    public sealed class ItemInstance
    {
        public ushort ItemId { get; }
        public ItemKind Kind { get; }
        public ItemLocation Location { get; internal set; }
        public ushort OwnerActorId { get; internal set; }
        public int Slot { get; internal set; } = -1;
        public int StashId { get; internal set; } = -1;

        internal ItemInstance(ushort itemId, ItemKind kind)
        {
            ItemId = itemId;
            Kind = kind;
        }
    }

    /// <summary>
    /// Server-authoritative ownership register (ITM-01, QA-17, QA-18). Every operation checks the current location first,
    /// so two simultaneous pick-ups of the same item produce exactly one owner and no duplicate.
    /// </summary>
    public sealed class ItemLedger
    {
        private readonly Dictionary<ushort, ItemInstance> _items = new Dictionary<ushort, ItemInstance>();
        private readonly Dictionary<ushort, ItemInstance[]> _inventories = new Dictionary<ushort, ItemInstance[]>();

        public int SlotCount { get; }

        public ItemLedger(int slotCount = 5)
        {
            if (slotCount < 1) throw new ArgumentOutOfRangeException(nameof(slotCount));
            SlotCount = slotCount;
        }

        public IEnumerable<ItemInstance> Items => _items.Values;

        public ItemInstance AddWorldItem(ushort itemId, ItemKind kind)
        {
            if (_items.ContainsKey(itemId)) throw new InvalidOperationException($"Item {itemId} already exists.");
            var item = new ItemInstance(itemId, kind) { Location = ItemLocation.World };
            _items.Add(itemId, item);
            return item;
        }

        public bool TryGet(ushort itemId, out ItemInstance item) => _items.TryGetValue(itemId, out item);

        public IReadOnlyList<ItemInstance> InventoryOf(ushort actorId)
        {
            return _inventories.TryGetValue(actorId, out var slots) ? slots : Array.Empty<ItemInstance>();
        }

        public bool HasFreeSlot(ushort actorId) => FreeSlot(actorId) >= 0;

        public bool TryPickUp(ushort actorId, ushort itemId, out int slot)
        {
            slot = -1;
            if (!_items.TryGetValue(itemId, out var item) || item.Location != ItemLocation.World) return false;
            slot = FreeSlot(actorId);
            if (slot < 0) return false;
            Slots(actorId)[slot] = item;
            item.Location = ItemLocation.Inventory;
            item.OwnerActorId = actorId;
            item.Slot = slot;
            return true;
        }

        public bool TryDrop(ushort actorId, int slot, out ItemInstance item)
        {
            item = null;
            if (slot < 0 || slot >= SlotCount || !_inventories.TryGetValue(actorId, out var slots)) return false;
            item = slots[slot];
            if (item == null) return false;
            slots[slot] = null;
            item.Location = ItemLocation.World;
            item.OwnerActorId = 0;
            item.Slot = -1;
            return true;
        }

        public bool TryConfiscate(ushort itemId) => TryMoveOutOfInventory(itemId, ItemLocation.Confiscated);

        /// <summary>Puts the item of a slot into a hiding place.</summary>
        public bool TryHide(ushort actorId, int slot, int stashId, out ItemInstance item)
        {
            item = null;
            if (slot < 0 || slot >= SlotCount || !_inventories.TryGetValue(actorId, out var slots) || slots[slot] == null) return false;
            item = slots[slot];
            if (!TryMoveOutOfInventory(item.ItemId, ItemLocation.Hidden)) return false;
            item.StashId = stashId;
            return true;
        }

        public List<ItemInstance> ItemsInStash(int stashId)
        {
            var result = new List<ItemInstance>();
            foreach (var item in _items.Values) if (item.Location == ItemLocation.Hidden && item.StashId == stashId) result.Add(item);
            result.Sort((a, b) => a.ItemId.CompareTo(b.ItemId));
            return result;
        }

        /// <summary>Anyone can take from a hiding place (finding someone else's stash is part of the game).</summary>
        public bool TryTakeFromStash(ushort actorId, int stashId, out ItemInstance item)
        {
            item = null;
            var stash = ItemsInStash(stashId);
            if (stash.Count == 0) return false;
            var slot = FreeSlot(actorId);
            if (slot < 0) return false;
            item = stash[0];
            item.Location = ItemLocation.Inventory;
            item.OwnerActorId = actorId;
            item.Slot = slot;
            item.StashId = -1;
            Slots(actorId)[slot] = item;
            return true;
        }

        /// <summary>Direct exchange: moves one item atomically from one inventory to another (no currency, ITM-01).</summary>
        public bool TryGive(ushort fromActorId, int slot, ushort toActorId, out ItemInstance item)
        {
            item = null;
            if (fromActorId == toActorId || slot < 0 || slot >= SlotCount || !_inventories.TryGetValue(fromActorId, out var from) || from[slot] == null) return false;
            var targetSlot = FreeSlot(toActorId);
            if (targetSlot < 0) return false;
            item = from[slot];
            from[slot] = null;
            Slots(toActorId)[targetSlot] = item;
            item.OwnerActorId = toActorId;
            item.Slot = targetSlot;
            return true;
        }

        /// <summary>Theft: takes one random item from the victim if the thief has room.</summary>
        public bool TrySteal(ushort thiefId, ushort victimId, Random rng, out ItemInstance item)
        {
            item = null;
            if (thiefId == victimId || !_inventories.TryGetValue(victimId, out var victim)) return false;
            var candidates = new List<int>();
            for (var i = 0; i < victim.Length; i++) if (victim[i] != null) candidates.Add(i);
            if (candidates.Count == 0 || !HasFreeSlot(thiefId)) return false;
            return TryGive(victimId, candidates[rng.Next(candidates.Count)], thiefId, out item);
        }

        /// <summary>Uses the first item of <paramref name="kind"/> from the actor's inventory as installed route part.</summary>
        public bool TryInstall(ushort actorId, ItemKind kind, out ItemInstance item)
        {
            item = null;
            if (!_inventories.TryGetValue(actorId, out var slots)) return false;
            foreach (var candidate in slots)
            {
                if (candidate == null || candidate.Kind != kind) continue;
                item = candidate;
                return TryMoveOutOfInventory(candidate.ItemId, ItemLocation.Installed);
            }
            return false;
        }

        public bool Holds(ushort actorId, ItemKind kind)
        {
            if (!_inventories.TryGetValue(actorId, out var slots)) return false;
            foreach (var item in slots) if (item != null && item.Kind == kind) return true;
            return false;
        }

        public List<ItemInstance> ForbiddenItemsOf(ushort actorId)
        {
            var result = new List<ItemInstance>();
            foreach (var item in InventoryOf(actorId))
                if (item != null && ItemCatalog.IsForbiddenForInmates(item.Kind)) result.Add(item);
            return result;
        }

        /// <summary>Drops everything an actor holds into the world (e.g. on escape or elimination). Returns the dropped items.</summary>
        public List<ItemInstance> RemoveAllFrom(ushort actorId, ItemLocation destination)
        {
            var result = new List<ItemInstance>();
            if (!_inventories.TryGetValue(actorId, out var slots)) return result;
            for (var i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;
                var item = slots[i];
                slots[i] = null;
                item.Location = destination;
                item.OwnerActorId = 0;
                item.Slot = -1;
                result.Add(item);
            }
            return result;
        }

        private bool TryMoveOutOfInventory(ushort itemId, ItemLocation destination)
        {
            if (!_items.TryGetValue(itemId, out var item) || item.Location != ItemLocation.Inventory) return false;
            if (_inventories.TryGetValue(item.OwnerActorId, out var slots) && item.Slot >= 0 && slots[item.Slot] == item) slots[item.Slot] = null;
            item.Location = destination;
            item.OwnerActorId = 0;
            item.Slot = -1;
            return true;
        }

        private ItemInstance[] Slots(ushort actorId)
        {
            if (!_inventories.TryGetValue(actorId, out var slots))
            {
                slots = new ItemInstance[SlotCount];
                _inventories.Add(actorId, slots);
            }
            return slots;
        }

        private int FreeSlot(ushort actorId)
        {
            var slots = Slots(actorId);
            for (var i = 0; i < slots.Length; i++) if (slots[i] == null) return i;
            return -1;
        }
    }
}
