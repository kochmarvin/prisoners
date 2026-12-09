using System.Collections.Generic;

namespace ProjectPrison.Domain.Custody
{
    /// <summary>PEN-02 custody state. Kept separate from terminal state (GDD 8.3 PROPOSAL). Values are part of the wire format.</summary>
    public enum CustodyState : byte
    {
        Free = 0,
        Cuffed = 1,
        Detained = 2,
    }

    public sealed class CustodyRecord
    {
        public ushort ActorId { get; internal set; }
        public ushort GuardActorId { get; internal set; }
        public CustodyState State { get; internal set; }
        public double CuffedAt { get; internal set; }
        public double DetainedUntil { get; internal set; }
        public float DetentionSeconds { get; internal set; }
        public bool Solitary { get; internal set; }
    }

    public struct CustodyRelease
    {
        public ushort ActorId;
        public ushort GuardActorId;
        public bool TransportTimedOut;
    }

    /// <summary>
    /// CustodySystem (TEC-02): cuffs, transport, detention and release. Cuffs return to the guard when the transport
    /// ends, is aborted or times out. A guard leads one transport at a time. Detention never outlasts the round.
    /// </summary>
    public sealed class CustodyLog
    {
        private readonly Dictionary<ushort, CustodyRecord> _records = new Dictionary<ushort, CustodyRecord>();

        public int CuffsPerGuard { get; set; } = 2;
        public double TransportTimeoutSeconds { get; set; } = 60;

        public CustodyState StateOf(ushort actorId) => _records.TryGetValue(actorId, out var r) ? r.State : CustodyState.Free;
        public bool TryGet(ushort actorId, out CustodyRecord record) => _records.TryGetValue(actorId, out record);
        public IEnumerable<CustodyRecord> Records => _records.Values;

        public int CuffsInUse(ushort guardActorId)
        {
            var n = 0;
            foreach (var r in _records.Values) if (r.GuardActorId == guardActorId && r.State == CustodyState.Cuffed) n++;
            return n;
        }

        public bool IsTransporting(ushort guardActorId) => CuffsInUse(guardActorId) > 0;

        public bool CanCuff(ushort guardActorId) => !IsTransporting(guardActorId) && CuffsInUse(guardActorId) < CuffsPerGuard;

        public bool TryCuff(ushort guardActorId, ushort targetActorId, double now, float detentionSeconds, bool solitary)
        {
            if (!CanCuff(guardActorId) || StateOf(targetActorId) != CustodyState.Free || guardActorId == targetActorId) return false;
            _records[targetActorId] = new CustodyRecord
            {
                ActorId = targetActorId, GuardActorId = guardActorId, State = CustodyState.Cuffed,
                CuffedAt = now, DetentionSeconds = detentionSeconds, Solitary = solitary,
            };
            return true;
        }

        /// <summary>Another inmate frees a cuffed actor. The sanction stays applied; lives are not restored.</summary>
        public bool TryFree(ushort targetActorId)
        {
            if (StateOf(targetActorId) != CustodyState.Cuffed) return false;
            _records.Remove(targetActorId);
            return true;
        }

        /// <summary>Transport reached the detention zone. Cuffs return to the guard.</summary>
        public bool TryDetain(ushort targetActorId, double now, double roundEndTime)
        {
            if (!_records.TryGetValue(targetActorId, out var r) || r.State != CustodyState.Cuffed) return false;
            r.State = CustodyState.Detained;
            var until = now + r.DetentionSeconds;
            r.DetainedUntil = until < roundEndTime ? until : roundEndTime;
            return true;
        }

        /// <summary>Removes any custody (e.g. terminal state). Returns true if something was cancelled.</summary>
        public bool Cancel(ushort actorId) => _records.Remove(actorId);

        public void Tick(double now, List<CustodyRelease> released)
        {
            List<ushort> remove = null;
            foreach (var r in _records.Values)
            {
                var detentionOver = r.State == CustodyState.Detained && now >= r.DetainedUntil;
                var transportTimedOut = r.State == CustodyState.Cuffed && now - r.CuffedAt >= TransportTimeoutSeconds;
                if (!detentionOver && !transportTimedOut) continue;
                (remove ??= new List<ushort>()).Add(r.ActorId);
                released.Add(new CustodyRelease { ActorId = r.ActorId, GuardActorId = r.GuardActorId, TransportTimedOut = transportTimedOut });
            }
            if (remove == null) return;
            foreach (var id in remove) _records.Remove(id);
        }
    }
}
