using System.Collections.Generic;
using System.Linq;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Infrastructure.Networking;

namespace ProjectPrison.Services.Lobby
{
    /// <summary>
    /// LobbyService (TEC-02), host only. Keeps members, ready state and role preference.
    /// PlayerId is a per-session id that is independent from the transport connection id.
    /// </summary>
    public sealed class ServerLobby
    {
        public sealed class Member
        {
            public ulong ConnectionId;
            public ulong PlayerId;
            public string Name;
            public bool Ready;
            public RolePreference Preference;
            public bool IsHost;
        }

        public const int MaxNameLength = 20;

        private readonly Dictionary<ulong, Member> _members = new Dictionary<ulong, Member>();
        private readonly Dictionary<ulong, string> _pendingNames = new Dictionary<ulong, string>();
        private readonly List<ulong> _joinOrder = new List<ulong>();
        private ulong _nextPlayerId = 1;

        public RoleAssignmentMode Mode { get; set; }

        public int Count => _members.Count;
        public int ReadyCount => _members.Values.Count(m => m.Ready);

        public IEnumerable<Member> MembersInJoinOrder
        {
            get
            {
                foreach (var id in _joinOrder)
                    if (_members.TryGetValue(id, out var m)) yield return m;
            }
        }

        public bool TryGetMember(ulong connectionId, out Member member) => _members.TryGetValue(connectionId, out member);

        public void RegisterPendingName(ulong connectionId, string requestedName)
        {
            _pendingNames[connectionId] = requestedName;
        }

        public Member Add(ulong connectionId, bool isHost)
        {
            if (_members.TryGetValue(connectionId, out var existing)) return existing;
            _pendingNames.TryGetValue(connectionId, out var requested);
            _pendingNames.Remove(connectionId);
            var member = new Member
            {
                ConnectionId = connectionId,
                PlayerId = _nextPlayerId++,
                Name = UniqueName(Sanitize(requested, _members.Count + 1)),
                IsHost = isHost,
            };
            _members.Add(connectionId, member);
            _joinOrder.Add(connectionId);
            return member;
        }

        public void Remove(ulong connectionId)
        {
            _members.Remove(connectionId);
            _pendingNames.Remove(connectionId);
            _joinOrder.Remove(connectionId);
        }

        public void SetReady(ulong connectionId, bool ready, RolePreference preference)
        {
            if (!_members.TryGetValue(connectionId, out var member)) return;
            member.Ready = ready;
            member.Preference = preference <= RolePreference.Guard ? preference : RolePreference.None;
        }

        public void ResetReady()
        {
            foreach (var m in _members.Values) m.Ready = false;
        }

        public LobbySnapshot SnapshotFor(ulong viewerConnectionId, LobbySettings settings)
        {
            var snapshot = new LobbySnapshot
            {
                Mode = Mode,
                MinPlayers = settings.EffectiveMinPlayers,
                MaxPlayers = settings.EffectiveMaxPlayers,
            };
            foreach (var m in MembersInJoinOrder)
            {
                snapshot.Members.Add(new LobbyMemberView
                {
                    Name = m.Name,
                    Ready = m.Ready,
                    Preference = m.Preference,
                    IsHost = m.IsHost,
                    IsYou = m.ConnectionId == viewerConnectionId,
                });
            }
            return snapshot;
        }

        private static string Sanitize(string requested, int fallbackIndex)
        {
            var name = (requested ?? string.Empty).Trim();
            var chars = name.Where(c => !char.IsControl(c)).ToArray();
            name = new string(chars);
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);
            return string.IsNullOrWhiteSpace(name) ? $"Spieler {fallbackIndex}" : name;
        }

        private string UniqueName(string name)
        {
            var candidate = name;
            var suffix = 2;
            while (_members.Values.Any(m => m.Name == candidate)) candidate = $"{name} {suffix++}";
            return candidate;
        }
    }
}
