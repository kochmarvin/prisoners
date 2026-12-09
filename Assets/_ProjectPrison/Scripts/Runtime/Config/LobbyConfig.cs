using ProjectPrison.Domain.Lobby;
using UnityEngine;

namespace ProjectPrison.Config
{
    /// <summary>Static lobby defaults (GDD 19.1 LobbyConfig). <see cref="ToSettings"/> returns a validated copy.</summary>
    [CreateAssetMenu(menuName = "Project Prison/Lobby Config", fileName = "LobbyConfig")]
    public sealed class LobbyConfig : ScriptableObject
    {
        [Header("Lobby (LOB-01, LOB-02)")]
        [Range(2, 12)] public int minPlayers = 4;
        [Range(2, 12)] public int maxPlayers = 12;
        public RoleAssignmentMode assignmentMode = RoleAssignmentMode.Random;
        public ushort defaultPort = 7777;

        [Header("Round (RND-01)")]
        [Range(LobbySettings.MinRoundSeconds, LobbySettings.MaxRoundSeconds)] public int roundDurationSeconds = 25 * 60;
        [Range(1, 10)] public int startingPenaltyLives = 5;

        [Header("NPCs (LOB-01)")]
        [Tooltip("-1 uses the GDD table (15 NPC inmates at 4 players). Any other value overrides it.")]
        [Range(-1, 45)] public int npcInmatesOverride = -1;

        [Header("Development only (ignored in non-development builds)")]
        public bool devAllowSmallLobby = true;
        [Tooltip("A single host may start a round against NPCs (automated tests).")]
        public bool devAllowSolo;
        public bool devAllowShortRounds = true;
        [Min(0)] public int devRoundDurationOverrideSeconds = 0;

        public LobbySettings ToSettings()
        {
            var devAllowed = Debug.isDebugBuild;
            return new LobbySettings
            {
                MinPlayers = minPlayers,
                MaxPlayers = maxPlayers,
                AssignmentMode = assignmentMode,
                RoundDurationSeconds = roundDurationSeconds,
                StartingPenaltyLives = startingPenaltyLives,
                DevAllowSmallLobby = devAllowed && devAllowSmallLobby,
                DevAllowSolo = devAllowed && devAllowSolo,
                DevAllowShortRounds = devAllowed && devAllowShortRounds,
                DevRoundDurationOverrideSeconds = devRoundDurationOverrideSeconds,
            };
        }
    }
}
