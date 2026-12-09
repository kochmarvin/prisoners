using System.Collections.Generic;

namespace ProjectPrison.Domain.Networking
{
    public enum RequestCheck : byte
    {
        Fresh = 0,
        StaleRound = 1,
        Duplicate = 2,
    }

    /// <summary>
    /// NET-03: every request carries RoundId and RequestId. Requests from another round are rejected,
    /// repeated RequestIds are answered idempotently with the cached result instead of being executed twice.
    /// The sender is always the transport connection id, never a payload field.
    /// </summary>
    public sealed class RequestGuard<TResult>
    {
        private const int MaxRememberedPerSender = 256;

        private readonly Dictionary<ulong, Dictionary<uint, TResult>> _results = new Dictionary<ulong, Dictionary<uint, TResult>>();
        private readonly Dictionary<ulong, Queue<uint>> _order = new Dictionary<ulong, Queue<uint>>();

        public int RoundId { get; private set; }

        public RequestGuard(int roundId)
        {
            RoundId = roundId;
        }

        /// <summary>Starts a new round; all remembered requests are dropped.</summary>
        public void Reset(int roundId)
        {
            RoundId = roundId;
            _results.Clear();
            _order.Clear();
        }

        public RequestCheck Check(ulong senderConnectionId, int roundId, uint requestId, out TResult cachedResult)
        {
            cachedResult = default;
            if (roundId != RoundId || RoundId == 0) return RequestCheck.StaleRound;
            if (_results.TryGetValue(senderConnectionId, out var map) && map.TryGetValue(requestId, out cachedResult))
                return RequestCheck.Duplicate;
            return RequestCheck.Fresh;
        }

        public void Remember(ulong senderConnectionId, uint requestId, TResult result)
        {
            if (!_results.TryGetValue(senderConnectionId, out var map))
            {
                map = new Dictionary<uint, TResult>();
                _results.Add(senderConnectionId, map);
                _order.Add(senderConnectionId, new Queue<uint>());
            }
            if (map.ContainsKey(requestId)) return;
            map.Add(requestId, result);
            var queue = _order[senderConnectionId];
            queue.Enqueue(requestId);
            while (queue.Count > MaxRememberedPerSender) map.Remove(queue.Dequeue());
        }

        public void ForgetSender(ulong senderConnectionId)
        {
            _results.Remove(senderConnectionId);
            _order.Remove(senderConnectionId);
        }
    }
}
