using System;

namespace ProjectPrison.Domain.Lobby
{
    /// <summary>
    /// Validated lobby configuration (LOB-01, LOB-02, RND-01). All numbers are DEFAULT values.
    /// </summary>
    public sealed class LobbySettings
    {
        public const int MinRoundSeconds = 20 * 60;
        public const int MaxRoundSeconds = 30 * 60;

        public int MinPlayers = 4;
        public int MaxPlayers = 12;
        public int RoundDurationSeconds = 25 * 60;
        public int StartingPenaltyLives = 5;
        public RoleAssignmentMode AssignmentMode = RoleAssignmentMode.Random;

        /// <summary>Development only: allows 2-3 player lobbies so the stack can be tested with fewer machines.</summary>
        public bool DevAllowSmallLobby;

        /// <summary>Development and automated tests only: a single host may start a round against NPCs in the preferred role.</summary>
        public bool DevAllowSolo;

        /// <summary>Development only: round length override in seconds, 0 = off. Ignored unless DevAllowShortRounds.</summary>
        public int DevRoundDurationOverrideSeconds;
        public bool DevAllowShortRounds;

        public int EffectiveMinPlayers => DevAllowSolo ? 1 : DevAllowSmallLobby ? RoleQuotaTable.MinSupportedHumans : Math.Max(RoleQuotaTable.MinSupportedHumans, MinPlayers);

        public int EffectiveMaxPlayers => Clamp(MaxPlayers, EffectiveMinPlayers, RoleQuotaTable.MaxSupportedHumans);

        public int EffectiveRoundDurationSeconds
        {
            get
            {
                if (DevAllowShortRounds && DevRoundDurationOverrideSeconds > 0) return DevRoundDurationOverrideSeconds;
                return Clamp(RoundDurationSeconds, MinRoundSeconds, MaxRoundSeconds);
            }
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : (value > max ? max : value);
    }

    public enum LobbyStartError : byte
    {
        None = 0,
        NotInLobby,
        TooFewPlayers,
        TooManyPlayers,
        NotAllReady,
        InvalidRoleSplit,
    }

    public static class LobbyRules
    {
        public static LobbyStartError ValidateStart(LobbySettings settings, int memberCount, int readyCount)
        {
            if (memberCount < settings.EffectiveMinPlayers) return LobbyStartError.TooFewPlayers;
            if (memberCount > settings.EffectiveMaxPlayers) return LobbyStartError.TooManyPlayers;
            if (readyCount != memberCount) return LobbyStartError.NotAllReady;
            if (memberCount == 1 && settings.DevAllowSolo) return LobbyStartError.None;
            var guards = RoleQuotaTable.RecommendedGuards(memberCount);
            if (guards < 1 || memberCount - guards < 1) return LobbyStartError.InvalidRoleSplit;
            return LobbyStartError.None;
        }
    }
}
