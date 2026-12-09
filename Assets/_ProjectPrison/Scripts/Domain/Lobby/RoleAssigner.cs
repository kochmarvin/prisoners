using System;
using System.Collections.Generic;

namespace ProjectPrison.Domain.Lobby
{
    public readonly struct RoleCandidate
    {
        public readonly ulong PlayerId;
        public readonly RolePreference Preference;

        public RoleCandidate(ulong playerId, RolePreference preference)
        {
            PlayerId = playerId;
            Preference = preference;
        }
    }

    /// <summary>
    /// LOB-02 role distribution. Never produces an empty team.
    /// </summary>
    public static class RoleAssigner
    {
        public static Dictionary<ulong, Role> Assign(IReadOnlyList<RoleCandidate> candidates, RoleAssignmentMode mode, Random rng, bool allowSolo = false)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (rng == null) throw new ArgumentNullException(nameof(rng));
            if (allowSolo && candidates.Count == 1)
            {
                // Development solo test: the single player gets the preferred role, inmate by default.
                var solo = candidates[0];
                return new Dictionary<ulong, Role> { { solo.PlayerId, solo.Preference == RolePreference.Guard ? Role.Guard : Role.Inmate } };
            }

            var guardCount = RoleQuotaTable.RecommendedGuards(candidates.Count);
            if (guardCount < 1 || candidates.Count - guardCount < 1)
                throw new InvalidOperationException($"No valid role split for {candidates.Count} players.");

            var pool = new List<RoleCandidate>(candidates);
            Shuffle(pool, rng);

            if (mode == RoleAssignmentMode.Preference)
            {
                // Stable sort after the shuffle keeps a random order within each preference bucket.
                pool = StableSortBy(pool, c => GuardPriority(c.Preference));
            }

            var result = new Dictionary<ulong, Role>(pool.Count);
            for (var i = 0; i < pool.Count; i++)
            {
                result[pool[i].PlayerId] = i < guardCount ? Role.Guard : Role.Inmate;
            }
            return result;
        }

        private static int GuardPriority(RolePreference preference)
        {
            switch (preference)
            {
                case RolePreference.Guard: return 0;
                case RolePreference.None: return 1;
                default: return 2;
            }
        }

        public static void Shuffle<T>(IList<T> list, Random rng)
        {
            for (var i = list.Count - 1; i > 0; i--)
            {
                var j = rng.Next(i + 1);
                var tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        private static List<T> StableSortBy<T>(List<T> list, Func<T, int> key)
        {
            var indexed = new List<KeyValuePair<int, T>>(list.Count);
            for (var i = 0; i < list.Count; i++) indexed.Add(new KeyValuePair<int, T>(i, list[i]));
            indexed.Sort((a, b) =>
            {
                var byKey = key(a.Value).CompareTo(key(b.Value));
                return byKey != 0 ? byKey : a.Key.CompareTo(b.Key);
            });
            var sorted = new List<T>(list.Count);
            foreach (var pair in indexed) sorted.Add(pair.Value);
            return sorted;
        }
    }
}
