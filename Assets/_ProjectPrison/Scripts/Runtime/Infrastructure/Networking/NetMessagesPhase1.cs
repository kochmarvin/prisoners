using System.Collections.Generic;
using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Custody;
using ProjectPrison.Domain.Items;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Results;
using ProjectPrison.Domain.Rules;
using ProjectPrison.World;
using Unity.Netcode;

namespace ProjectPrison.Infrastructure.Networking
{
    public enum ControlOp : byte
    {
        Open = 0,
        Search = 1,
        Sanction = 2,
        Close = 3,
    }

    /// <summary>Private status for one human player (UI-01). Inmates get lives; guards get cuffs and transport state.</summary>
    public struct SelfStatus
    {
        public int RoundId;
        public byte Lives;
        public CustodyState Custody;
        public float CustodySecondsLeft;
        public TaskKind ChannelTask;
        public byte ChannelLabel;
        public float ChannelSecondsLeft;
        public float ChannelDuration;
        public PersonalOutcome Personal;
        public JobAssignment Job;
        public sbyte Cell;
        public byte CuffsFree;
        public ushort TransportNumber;
        public string TaskHint;
        public bool SpectatorMode;
        /// <summary>Guard only: camera shown on the monitor, -1 when not watching.</summary>
        public sbyte CameraIndex;
        public bool KnockedOut;
        /// <summary>Target of the current routine step for the own HUD marker: a task point or a zone, None when free.</summary>
        public TaskKind DutyTask;
        public ZoneKind DutyZone;

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe(RoundId);
            w.WriteValueSafe(Lives);
            w.WriteValueSafe((byte)Custody);
            w.WriteValueSafe(CustodySecondsLeft);
            w.WriteValueSafe((byte)ChannelTask);
            w.WriteValueSafe(ChannelLabel);
            w.WriteValueSafe(ChannelSecondsLeft);
            w.WriteValueSafe(ChannelDuration);
            w.WriteValueSafe((byte)Personal);
            w.WriteValueSafe((byte)Job);
            w.WriteValueSafe(Cell);
            w.WriteValueSafe(CuffsFree);
            w.WriteValueSafe(TransportNumber);
            w.WriteValueSafe(TaskHint ?? string.Empty);
            w.WriteValueSafe(SpectatorMode);
            w.WriteValueSafe(CameraIndex);
            w.WriteValueSafe(KnockedOut);
            w.WriteValueSafe((byte)DutyTask);
            w.WriteValueSafe((byte)DutyZone);
        }

        public static SelfStatus Read(FastBufferReader r)
        {
            var s = new SelfStatus();
            r.ReadValueSafe(out s.RoundId);
            r.ReadValueSafe(out s.Lives);
            r.ReadValueSafe(out byte custody);
            r.ReadValueSafe(out s.CustodySecondsLeft);
            r.ReadValueSafe(out byte task);
            r.ReadValueSafe(out s.ChannelLabel);
            r.ReadValueSafe(out s.ChannelSecondsLeft);
            r.ReadValueSafe(out s.ChannelDuration);
            r.ReadValueSafe(out byte personal);
            r.ReadValueSafe(out byte job);
            r.ReadValueSafe(out s.Cell);
            r.ReadValueSafe(out s.CuffsFree);
            r.ReadValueSafe(out s.TransportNumber);
            r.ReadValueSafe(out s.TaskHint);
            r.ReadValueSafe(out s.SpectatorMode);
            r.ReadValueSafe(out s.CameraIndex);
            r.ReadValueSafe(out s.KnockedOut);
            r.ReadValueSafe(out byte dutyTask);
            r.ReadValueSafe(out byte dutyZone);
            s.DutyTask = (TaskKind)dutyTask;
            s.DutyZone = (ZoneKind)dutyZone;
            s.Custody = (CustodyState)custody;
            s.ChannelTask = (TaskKind)task;
            s.Personal = (PersonalOutcome)personal;
            s.Job = (JobAssignment)job;
            return s;
        }
    }

    public struct InventorySlotView
    {
        public ushort ItemId;
        public ItemKind Kind;
    }

    /// <summary>Private inventory of the receiving player (ITM-01).</summary>
    public sealed class InventoryMessage
    {
        public int RoundId;
        public readonly List<InventorySlotView> Slots = new List<InventorySlotView>();

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe(RoundId);
            w.WriteValueSafe((byte)Slots.Count);
            foreach (var s in Slots)
            {
                w.WriteValueSafe(s.ItemId);
                w.WriteValueSafe((byte)s.Kind);
            }
        }

        public static InventoryMessage Read(FastBufferReader r)
        {
            var m = new InventoryMessage();
            r.ReadValueSafe(out m.RoundId);
            r.ReadValueSafe(out byte count);
            for (var i = 0; i < count; i++)
            {
                r.ReadValueSafe(out ushort id);
                r.ReadValueSafe(out byte kind);
                m.Slots.Add(new InventorySlotView { ItemId = id, Kind = (ItemKind)kind });
            }
            return m;
        }
    }

    public struct EvidenceView
    {
        public int EvidenceId;
        public ViolationType Type;
        public EvidenceKind Kind;
        public byte Lives;
        public ConsequenceKind Consequence;
        public float Seconds;
    }

    /// <summary>
    /// Guard control view (UI-01 "Kontrollansicht"): only discovered, attributable evidence and actually found items.
    /// Sent only to the requesting guard.
    /// </summary>
    public sealed class ControlView
    {
        public int RoundId;
        public ushort TargetActorId;
        public ulong TargetNetworkObjectId;
        public ushort PrisonerNumber;
        public sbyte Cell;
        public JobAssignment Job;
        public bool Searched;
        public readonly List<ItemKind> FoundItems = new List<ItemKind>();
        public readonly List<EvidenceView> Evidence = new List<EvidenceView>();
        public string Message;
        public bool Closed;

        public void Write(FastBufferWriter w)
        {
            w.WriteValueSafe(RoundId);
            w.WriteValueSafe(TargetActorId);
            w.WriteValueSafe(TargetNetworkObjectId);
            w.WriteValueSafe(PrisonerNumber);
            w.WriteValueSafe(Cell);
            w.WriteValueSafe((byte)Job);
            w.WriteValueSafe(Searched);
            w.WriteValueSafe((byte)FoundItems.Count);
            foreach (var k in FoundItems) w.WriteValueSafe((byte)k);
            w.WriteValueSafe((byte)Evidence.Count);
            foreach (var e in Evidence)
            {
                w.WriteValueSafe(e.EvidenceId);
                w.WriteValueSafe((byte)e.Type);
                w.WriteValueSafe((byte)e.Kind);
                w.WriteValueSafe(e.Lives);
                w.WriteValueSafe((byte)e.Consequence);
                w.WriteValueSafe(e.Seconds);
            }
            w.WriteValueSafe(Message ?? string.Empty);
            w.WriteValueSafe(Closed);
        }

        public static ControlView Read(FastBufferReader r)
        {
            var v = new ControlView();
            r.ReadValueSafe(out v.RoundId);
            r.ReadValueSafe(out v.TargetActorId);
            r.ReadValueSafe(out v.TargetNetworkObjectId);
            r.ReadValueSafe(out v.PrisonerNumber);
            r.ReadValueSafe(out v.Cell);
            r.ReadValueSafe(out byte job);
            v.Job = (JobAssignment)job;
            r.ReadValueSafe(out v.Searched);
            r.ReadValueSafe(out byte itemCount);
            for (var i = 0; i < itemCount; i++)
            {
                r.ReadValueSafe(out byte k);
                v.FoundItems.Add((ItemKind)k);
            }
            r.ReadValueSafe(out byte evidenceCount);
            for (var i = 0; i < evidenceCount; i++)
            {
                var e = new EvidenceView();
                r.ReadValueSafe(out e.EvidenceId);
                r.ReadValueSafe(out byte type);
                r.ReadValueSafe(out byte kind);
                r.ReadValueSafe(out e.Lives);
                r.ReadValueSafe(out byte consequence);
                r.ReadValueSafe(out e.Seconds);
                e.Type = (ViolationType)type;
                e.Kind = (EvidenceKind)kind;
                e.Consequence = (ConsequenceKind)consequence;
                v.Evidence.Add(e);
            }
            r.ReadValueSafe(out v.Message);
            r.ReadValueSafe(out v.Closed);
            return v;
        }
    }

    public struct SpectateEntry
    {
        public ushort ActorId;
        public string Name;
        public Role Role;
    }

    public struct ResultEntry
    {
        public string Name;
        public Role Role;
        public ushort PrisonerNumber;
        public PersonalOutcome Outcome;
    }

    public static class ListCodec
    {
        public static void WriteNumbers(FastBufferWriter w, IReadOnlyList<ushort> numbers)
        {
            w.WriteValueSafe((byte)numbers.Count);
            foreach (var n in numbers) w.WriteValueSafe(n);
        }

        public static List<ushort> ReadNumbers(FastBufferReader r)
        {
            r.ReadValueSafe(out byte count);
            var list = new List<ushort>(count);
            for (var i = 0; i < count; i++)
            {
                r.ReadValueSafe(out ushort n);
                list.Add(n);
            }
            return list;
        }

        public static void WriteSpectate(FastBufferWriter w, int roundId, IReadOnlyList<SpectateEntry> entries)
        {
            w.WriteValueSafe(roundId);
            w.WriteValueSafe((byte)entries.Count);
            foreach (var e in entries)
            {
                w.WriteValueSafe(e.ActorId);
                w.WriteValueSafe(e.Name ?? string.Empty);
                w.WriteValueSafe((byte)e.Role);
            }
        }

        public static List<SpectateEntry> ReadSpectate(FastBufferReader r, out int roundId)
        {
            r.ReadValueSafe(out roundId);
            r.ReadValueSafe(out byte count);
            var list = new List<SpectateEntry>(count);
            for (var i = 0; i < count; i++)
            {
                var e = new SpectateEntry();
                r.ReadValueSafe(out e.ActorId);
                r.ReadValueSafe(out e.Name);
                r.ReadValueSafe(out byte role);
                e.Role = (Role)role;
                list.Add(e);
            }
            return list;
        }

        public static void WriteResults(FastBufferWriter w, int roundId, RoundOutcome outcome, int escapedNpcs, IReadOnlyList<ResultEntry> entries)
        {
            w.WriteValueSafe(roundId);
            w.WriteValueSafe((byte)outcome);
            w.WriteValueSafe(escapedNpcs);
            w.WriteValueSafe((byte)entries.Count);
            foreach (var e in entries)
            {
                w.WriteValueSafe(e.Name ?? string.Empty);
                w.WriteValueSafe((byte)e.Role);
                w.WriteValueSafe(e.PrisonerNumber);
                w.WriteValueSafe((byte)e.Outcome);
            }
        }

        public static List<ResultEntry> ReadResults(FastBufferReader r, out int roundId, out RoundOutcome outcome, out int escapedNpcs)
        {
            r.ReadValueSafe(out roundId);
            r.ReadValueSafe(out byte o);
            outcome = (RoundOutcome)o;
            r.ReadValueSafe(out escapedNpcs);
            r.ReadValueSafe(out byte count);
            var list = new List<ResultEntry>(count);
            for (var i = 0; i < count; i++)
            {
                var e = new ResultEntry();
                r.ReadValueSafe(out e.Name);
                r.ReadValueSafe(out byte role);
                r.ReadValueSafe(out e.PrisonerNumber);
                r.ReadValueSafe(out byte outc);
                e.Role = (Role)role;
                e.Outcome = (PersonalOutcome)outc;
                list.Add(e);
            }
            return list;
        }
    }
}
