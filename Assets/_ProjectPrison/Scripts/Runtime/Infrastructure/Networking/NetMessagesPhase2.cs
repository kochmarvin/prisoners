using ProjectPrison.Domain.Access;
using ProjectPrison.Domain.Records;
using Unity.Netcode;

namespace ProjectPrison.Infrastructure.Networking
{
    /// <summary>Public world effects for presentation (sound, particles). Carry no identity data.</summary>
    public enum FxKind : byte
    {
        Hit = 1,
        KnockOut = 2,
        Alarm = 3,
    }

    /// <summary>Records and register as shown at the security computer (INV-01). Sent only to the guard using the terminal.</summary>
    public static class RecordsCodec
    {
        public static void Write(FastBufferWriter w, int roundId, RecordSet set)
        {
            w.WriteValueSafe(roundId);
            w.WriteValueSafe(set.AdministrationNote ?? string.Empty);
            w.WriteValueSafe((ushort)set.Records.Count);
            foreach (var r in set.Records)
            {
                w.WriteValueSafe(r.PrisonerNumber);
                w.WriteValueSafe(r.Name ?? string.Empty);
                w.WriteValueSafe((byte)r.DisplayedCell);
                w.WriteValueSafe((byte)r.DisplayedJob);
                w.WriteValueSafe(r.Admission ?? string.Empty);
                w.WriteValueSafe(r.Release ?? string.Empty);
                w.WriteValueSafe(r.Trait ?? string.Empty);
                w.WriteValueSafe(r.Remark ?? string.Empty);
            }
            w.WriteValueSafe((ushort)set.Register.Count);
            foreach (var e in set.Register)
            {
                w.WriteValueSafe(e.PrisonerNumber);
                w.WriteValueSafe((byte)e.Cell);
                w.WriteValueSafe(e.Status ?? string.Empty);
            }
        }

        public static RecordSet Read(FastBufferReader r, out int roundId)
        {
            var set = new RecordSet();
            r.ReadValueSafe(out roundId);
            r.ReadValueSafe(out string note);
            set.AdministrationNote = note;
            r.ReadValueSafe(out ushort count);
            for (var i = 0; i < count; i++)
            {
                var rec = new InmateRecord();
                r.ReadValueSafe(out rec.PrisonerNumber);
                r.ReadValueSafe(out rec.Name);
                r.ReadValueSafe(out byte cell);
                r.ReadValueSafe(out byte job);
                r.ReadValueSafe(out rec.Admission);
                r.ReadValueSafe(out rec.Release);
                r.ReadValueSafe(out rec.Trait);
                r.ReadValueSafe(out rec.Remark);
                rec.DisplayedCell = cell;
                rec.DisplayedJob = (JobAssignment)job;
                set.Records.Add(rec);
            }
            r.ReadValueSafe(out ushort entries);
            for (var i = 0; i < entries; i++)
            {
                var e = new RegisterEntry();
                r.ReadValueSafe(out e.PrisonerNumber);
                r.ReadValueSafe(out byte cell);
                r.ReadValueSafe(out e.Status);
                e.Cell = cell;
                set.Register.Add(e);
            }
            return set;
        }
    }
}
