using System;
using System.Collections.Generic;
using UnityEngine;
#if STEAMWORKSNET
using Steamworks;
#endif

namespace ProjectPrison.Infrastructure.Steam
{
    public struct SteamLobbyInfo
    {
        public ulong LobbyId;
        public string Name;
        public string Code;
        public int Members;
        public int MaxMembers;
    }

    /// <summary>
    /// Steam platform adapter (TEC-01, LOB-02) using Steamworks.NET. Initialised only when the player picks Steam,
    /// so development runs with direct IP never touch Steam. Lobby membership and Steam ids stay outside the match:
    /// actors never carry a Steam id, the host maps connections privately as before (NET-02).
    /// Test app id 480 comes from steam_appid.txt in the project root (copied next to builds by Steamworks.NET).
    /// </summary>
    public sealed class SteamService : MonoBehaviour
    {
        public const string GameKey = "pp_game";
        public const string GameValue = "projectprison";
        public const string VersionKey = "pp_version";
        public const string CodeKey = "pp_code";
        public const string NameKey = "pp_name";
        public const string HostKey = "pp_host";
        /// <summary>Steam test app id (Spacewar), same value as steam_appid.txt.</summary>
        public const string DevAppId = "480";

        public bool IsInitialized { get; private set; }
        public string LastError { get; private set; }
        public ulong CurrentLobby { get; private set; }
        public string CurrentCode { get; private set; }
        public bool IsBusy { get; private set; }
        public IReadOnlyList<SteamLobbyInfo> Lobbies => _lobbies;

        /// <summary>Raised on the joining side with the host's Steam id once the lobby was entered.</summary>
        public event Action<ulong> JoinedLobbyHost;
        /// <summary>Raised on the creating side when the lobby exists.</summary>
        public event Action<ulong> LobbyCreated;

        private readonly List<SteamLobbyInfo> _lobbies = new List<SteamLobbyInfo>();

#if STEAMWORKSNET
        private CallResult<LobbyCreated_t> _created;
        private CallResult<LobbyMatchList_t> _matchList;
        private CallResult<LobbyEnter_t> _entered;
        private Callback<GameLobbyJoinRequested_t> _joinRequested;
        private string _pendingName;
        private string _pendingCode;
        private bool _joinByCode;

        public bool TryInitialize()
        {
            if (IsInitialized) return true;
            try
            {
                // Steamworks.NET copies steam_appid.txt only for Windows/Linux, and a Finder-launched .app runs with
                // cwd "/". Steam reads the app id from this variable as well; a launch through Steam sets it itself.
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamAppId")))
                    Environment.SetEnvironmentVariable("SteamAppId", DevAppId);
                var result = SteamAPI.InitEx(out var message);
                if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                {
                    LastError = $"Steam nicht verfügbar: {message}";
                    return false;
                }
            }
            catch (Exception e)
            {
                LastError = "Steam nicht verfügbar: " + e.Message;
                return false;
            }
            IsInitialized = true;
            _created = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
            _matchList = CallResult<LobbyMatchList_t>.Create(OnLobbyList);
            _entered = CallResult<LobbyEnter_t>.Create(OnLobbyEntered);
            _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
            return true;
        }

        private void Update()
        {
            if (IsInitialized) SteamAPI.RunCallbacks();
        }

        private void OnApplicationQuit()
        {
            if (!IsInitialized) return;
            LeaveLobby();
            SteamAPI.Shutdown();
            IsInitialized = false;
        }

        public ulong LocalSteamId => IsInitialized ? SteamUser.GetSteamID().m_SteamID : 0;
        public string PersonaName => IsInitialized ? SteamFriends.GetPersonaName() : string.Empty;

        /// <summary>Creates a public or private (invite-only) Steam lobby. The short code lets friends join without an invite.</summary>
        public bool CreateLobby(bool isPublic, int maxMembers, string lobbyName)
        {
            if (!TryInitialize() || IsBusy) return false;
            IsBusy = true;
            _pendingName = lobbyName;
            _pendingCode = NewCode();
            var type = isPublic ? ELobbyType.k_ELobbyTypePublic : ELobbyType.k_ELobbyTypeFriendsOnly;
            _created.Set(SteamMatchmaking.CreateLobby(type, Mathf.Clamp(maxMembers, 2, 12)));
            return true;
        }

        public bool RefreshLobbies()
        {
            if (!TryInitialize() || IsBusy) return false;
            IsBusy = true;
            _joinByCode = false;
            SteamMatchmaking.AddRequestLobbyListStringFilter(GameKey, GameValue, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListStringFilter(VersionKey, Networking.NetMsg.ProtocolVersion, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            _matchList.Set(SteamMatchmaking.RequestLobbyList());
            return true;
        }

        public bool JoinByCode(string code)
        {
            if (!TryInitialize() || IsBusy || string.IsNullOrWhiteSpace(code)) return false;
            IsBusy = true;
            _joinByCode = true;
            SteamMatchmaking.AddRequestLobbyListStringFilter(GameKey, GameValue, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListStringFilter(CodeKey, code.Trim().ToUpperInvariant(), ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            _matchList.Set(SteamMatchmaking.RequestLobbyList());
            return true;
        }

        public bool JoinLobby(ulong lobbyId)
        {
            if (!TryInitialize()) return false;
            IsBusy = true;
            _entered.Set(SteamMatchmaking.JoinLobby(new CSteamID(lobbyId)));
            return true;
        }

        public void OpenInviteOverlay()
        {
            if (IsInitialized && CurrentLobby != 0) SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(CurrentLobby));
        }

        /// <summary>Closes the lobby for new members while a round runs (NET-04: no mid-match join).</summary>
        public void SetJoinable(bool joinable)
        {
            if (IsInitialized && CurrentLobby != 0) SteamMatchmaking.SetLobbyJoinable(new CSteamID(CurrentLobby), joinable);
        }

        public void LeaveLobby()
        {
            if (IsInitialized && CurrentLobby != 0) SteamMatchmaking.LeaveLobby(new CSteamID(CurrentLobby));
            CurrentLobby = 0;
            CurrentCode = null;
        }

        private void OnLobbyCreated(LobbyCreated_t result, bool ioFailure)
        {
            IsBusy = false;
            if (ioFailure || result.m_eResult != EResult.k_EResultOK)
            {
                LastError = $"Steam-Lobby konnte nicht erstellt werden ({result.m_eResult}).";
                return;
            }
            var lobby = new CSteamID(result.m_ulSteamIDLobby);
            CurrentLobby = lobby.m_SteamID;
            CurrentCode = _pendingCode;
            SteamMatchmaking.SetLobbyData(lobby, GameKey, GameValue);
            SteamMatchmaking.SetLobbyData(lobby, VersionKey, Networking.NetMsg.ProtocolVersion);
            SteamMatchmaking.SetLobbyData(lobby, CodeKey, _pendingCode);
            SteamMatchmaking.SetLobbyData(lobby, NameKey, _pendingName ?? PersonaName);
            SteamMatchmaking.SetLobbyData(lobby, HostKey, LocalSteamId.ToString());
            LobbyCreated?.Invoke(CurrentLobby);
        }

        private void OnLobbyList(LobbyMatchList_t result, bool ioFailure)
        {
            IsBusy = false;
            _lobbies.Clear();
            if (ioFailure)
            {
                LastError = "Lobby-Liste konnte nicht geladen werden.";
                return;
            }
            for (var i = 0; i < result.m_nLobbiesMatching; i++)
            {
                var id = SteamMatchmaking.GetLobbyByIndex(i);
                _lobbies.Add(new SteamLobbyInfo
                {
                    LobbyId = id.m_SteamID,
                    Name = SteamMatchmaking.GetLobbyData(id, NameKey),
                    Code = SteamMatchmaking.GetLobbyData(id, CodeKey),
                    Members = SteamMatchmaking.GetNumLobbyMembers(id),
                    MaxMembers = SteamMatchmaking.GetLobbyMemberLimit(id),
                });
            }
            if (_joinByCode)
            {
                _joinByCode = false;
                if (_lobbies.Count == 0) LastError = "Kein Spiel mit diesem Code gefunden.";
                else JoinLobby(_lobbies[0].LobbyId);
            }
        }

        private void OnLobbyEntered(LobbyEnter_t result, bool ioFailure)
        {
            IsBusy = false;
            if (ioFailure || result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {
                LastError = "Beitritt zur Steam-Lobby fehlgeschlagen.";
                return;
            }
            var lobby = new CSteamID(result.m_ulSteamIDLobby);
            CurrentLobby = lobby.m_SteamID;
            CurrentCode = SteamMatchmaking.GetLobbyData(lobby, CodeKey);
            if (!ulong.TryParse(SteamMatchmaking.GetLobbyData(lobby, HostKey), out var host)) host = SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID;
            if (host == LocalSteamId) return; // the host enters its own lobby on creation
            JoinedLobbyHost?.Invoke(host);
        }

        private void OnJoinRequested(GameLobbyJoinRequested_t request)
        {
            // Accepted invite from the Steam overlay or friends list.
            JoinLobby(request.m_steamIDLobby.m_SteamID);
        }
#else
        public bool TryInitialize()
        {
            LastError = "Steam ist in diesem Build nicht enthalten.";
            return false;
        }

        public ulong LocalSteamId => 0;
        public string PersonaName => string.Empty;
        public bool CreateLobby(bool isPublic, int maxMembers, string lobbyName) => TryInitialize();
        public bool RefreshLobbies() => TryInitialize();
        public bool JoinByCode(string code) => TryInitialize();
        public bool JoinLobby(ulong lobbyId) => TryInitialize();
        public void OpenInviteOverlay() { }
        public void SetJoinable(bool joinable) { }
        public void LeaveLobby() { }
#endif

        private static string NewCode()
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var rng = new System.Random();
            var chars = new char[6];
            for (var i = 0; i < chars.Length; i++) chars[i] = alphabet[rng.Next(alphabet.Length)];
            return new string(chars);
        }
    }
}
