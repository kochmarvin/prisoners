namespace ProjectPrison.Domain.Lobby
{
    /// <summary>
    /// LOB-01 recommended guard count per number of humans (DEFAULT values from GDD 2.1).
    /// 2-3 humans are only reachable with the development small-lobby override.
    /// </summary>
    public static class RoleQuotaTable
    {
        public const int MinSupportedHumans = 2;
        public const int MaxSupportedHumans = 12;

        public static int RecommendedGuards(int humans)
        {
            if (humans < MinSupportedHumans) return 0;
            if (humans <= 4) return 1;
            if (humans <= 8) return 2;
            if (humans <= MaxSupportedHumans) return 3;
            return 0;
        }

        /// <summary>Additional NPC inmates from GDD 2.1 (DEFAULT). Ranges use their midpoint.</summary>
        public static int RecommendedNpcInmates(int humans)
        {
            switch (humans)
            {
                case 4: return 15;
                case 5: return 20;
                case 6: return 25;
                case 7: return 27;
                case 8: return 30;
                case 9: return 35;
                case 10: return 40;
                case 11: return 42;
                case 12: return 45;
                default: return humans < 4 ? 15 : 45;
            }
        }
    }
}
