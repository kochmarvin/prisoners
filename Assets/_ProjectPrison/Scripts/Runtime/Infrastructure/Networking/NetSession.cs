using System;
using System.Collections.Generic;
using System.Text;
using ProjectPrison.Config;
using ProjectPrison.Domain.Characters;
using ProjectPrison.Domain.Config;
using ProjectPrison.Domain.Lobby;
using ProjectPrison.Domain.Match;
using ProjectPrison.Infrastructure.Steam;
using ProjectPrison.Services;
using ProjectPrison.Services.Lobby;
using ProjectPrison.Services.Round;
using ProjectPrison.World;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectPrison.Infrastructure.Networking
{
    /// <summary>
    /// Persistent network session (Bootstrap scene). Owns the NetworkManager lifecycle, connection approval,
    /// custom message routing and the host-only services. Transport is Unity Transport with direct IP for Phase 0;
    /// Steam/Relay will replace only the transport setup (TEC-01).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class NetSession : MonoBehaviour
    {
        public const string BootstrapScene = "Bootstrap";
        public const string MainMenuScene = "MainMenu";

        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private LobbyConfig lobbyConfig;
        [SerializeField] private BalanceConfig balanceConfig;
        [SerializeField] private ActorNet actorPrefab;
        [SerializeField] private WorldItem itemPrefab;
        [SerializeField] private UnityTransport directTransport;
        [SerializeField] private SteamService steam;

        public static NetSession Instance { get; private set; }

        public NetworkManager Network => networkManager;
        public ClientState Client { get; } = new ClientState();
        public ServerLobby ServerLobby { get; private set; }
        public ServerMatch ServerMatch { get; private set; }
        public LobbySettings LobbySettings { get; private set; }
        public BalanceSettings Balance { get; private set; }
        public ushort DefaultPort => lobbyConfig != null ? lobbyConfig.defaultPort : (ushort)7777;

        public bool IsRunning => networkManager != null && networkManager.IsListening;
        public bool IsHost => IsRunning && networkManager.IsHost;
        public bool IsConnecting { get; private set; }
        public SteamService Steam => steam;
        /// <summary>True while the current session runs over Steam instead of direct IP.</summary>
        public bool UsingSteam { get; private set; }
        public string LastDisconnectReason { get; private set; }

        public event Action SessionStarted;
        public event Action SessionEnded;

        private string _localName = string.Empty;
        private bool _handlersRegistered;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            UnityEngine.Application.runInBackground = true;

            LobbySettings = lobbyConfig != null ? lobbyConfig.ToSettings() : new LobbySettings();
            Balance = balanceConfig != null ? balanceConfig.ToSettings() : new BalanceSettings();

            if (directTransport == null) directTransport = GetComponent<UnityTransport>();
            if (steam == null) steam = GetComponent<SteamService>();
            var config = networkManager.NetworkConfig;
            config.PlayerPrefab = null;              // no player objects: they would expose connection ownership
            config.ConnectionApproval = true;
            config.EnableSceneManagement = true;
            networkManager.ConnectionApprovalCallback = ApproveConnection;
        }

        private void Start()
        {
            if (SceneManager.GetActiveScene().name == BootstrapScene) SceneManager.LoadScene(MainMenuScene);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private bool _steamJoinable = true;

        private void Update()
        {
            if (ServerMatch != null && IsHost) ServerMatch.Tick(Time.deltaTime);
            if (UsingSteam && IsHost && ServerMatch != null)
            {
                // NET-04: the Steam lobby only accepts new members between rounds.
                var joinable = ServerMatch.Phase == MatchPhase.Lobby;
                if (joinable != _steamJoinable)
                {
                    _steamJoinable = joinable;
                    steam.SetJoinable(joinable);
                }
            }
        }

        // ---------------------------------------------------------------- start / stop

        public bool StartHost(string playerName, ushort port)
        {
            if (IsRunning) return false;
            UseDirectTransport();
            directTransport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            return StartHostCore(playerName, $"Host konnte nicht auf Port {port} starten.");
        }

        /// <summary>Hosts over Steam (Steamworks.NET, app id from steam_appid.txt) and opens a Steam lobby.</summary>
        public bool StartSteamHost(string playerName, bool publicLobby)
        {
            if (IsRunning || steam == null) return false;
            if (!steam.TryInitialize())
            {
                LastDisconnectReason = steam.LastError;
                return false;
            }
            if (!UseSteamTransport()) return false;
            if (string.IsNullOrWhiteSpace(playerName)) playerName = steam.PersonaName;
            if (!StartHostCore(playerName, "Steam-Host konnte nicht gestartet werden.")) return false;
            steam.CreateLobby(publicLobby, LobbySettings.EffectiveMaxPlayers, playerName);
            return true;
        }

        /// <summary>Joins a Steam lobby; the network connection starts once the lobby reports its host.</summary>
        public bool JoinSteamLobby(string playerName, ulong lobbyId, string code)
        {
            if (IsRunning || steam == null) return false;
            if (!steam.TryInitialize())
            {
                LastDisconnectReason = steam.LastError;
                return false;
            }
            _localName = string.IsNullOrWhiteSpace(playerName) ? steam.PersonaName : playerName;
            steam.JoinedLobbyHost -= OnSteamLobbyHost;
            steam.JoinedLobbyHost += OnSteamLobbyHost;
            return lobbyId != 0 ? steam.JoinLobby(lobbyId) : steam.JoinByCode(code);
        }

        private void OnSteamLobbyHost(ulong hostSteamId)
        {
            steam.JoinedLobbyHost -= OnSteamLobbyHost;
            if (IsRunning || !UseSteamTransport()) return;
            SteamTransport.ConnectToSteamID = hostSteamId;
            StartClientCore(_localName);
        }

        private Netcode.Transports.SteamNetworkingSocketsTransport SteamTransport
        {
            get
            {
                var t = GetComponent<Netcode.Transports.SteamNetworkingSocketsTransport>();
                return t != null ? t : gameObject.AddComponent<Netcode.Transports.SteamNetworkingSocketsTransport>();
            }
        }

        private void UseDirectTransport()
        {
            UsingSteam = false;
            networkManager.NetworkConfig.NetworkTransport = directTransport;
        }

        private bool UseSteamTransport()
        {
            UsingSteam = true;
            networkManager.NetworkConfig.NetworkTransport = SteamTransport;
            return true;
        }

        private bool StartHostCore(string playerName, string failure)
        {
            // A pending local Bootstrap -> MainMenu load would replace the network scene load that follows.
            if (SceneManager.GetActiveScene().name == BootstrapScene) return false;
            LastDisconnectReason = null;
            _localName = playerName;
            networkManager.NetworkConfig.ConnectionData = BuildPayload(playerName);
            Subscribe();
            if (!networkManager.StartHost())
            {
                Unsubscribe();
                LastDisconnectReason = failure;
                return false;
            }

            ServerLobby = new ServerLobby { Mode = LobbySettings.AssignmentMode };
            ServerLobby.RegisterPendingName(NetworkManager.ServerClientId, playerName);
            ServerLobby.Add(NetworkManager.ServerClientId, true);
            ServerMatch = new ServerMatch(networkManager, ServerLobby, LobbySettings, Balance, actorPrefab, itemPrefab,
                lobbyConfig != null ? lobbyConfig.npcInmatesOverride : -1, Send, Broadcast);
            ServerMatch.StateChanged += BroadcastLobby;

            RegisterHandlers();
            var status = networkManager.SceneManager.LoadScene(ServerMatch.LobbyScene, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started) Debug.LogWarning($"[Session] Loading {ServerMatch.LobbyScene} failed: {status}");
            BroadcastLobby();
            ServerMatch.SendStateTo(NetworkManager.ServerClientId);
            SessionStarted?.Invoke();
            return true;
        }

        public bool StartClient(string playerName, string address, ushort port)
        {
            if (IsRunning) return false;
            UseDirectTransport();
            directTransport.SetConnectionData(string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim(), port);
            return StartClientCore(playerName);
        }

        private bool StartClientCore(string playerName)
        {
            LastDisconnectReason = null;
            _localName = playerName;
            networkManager.NetworkConfig.ConnectionData = BuildPayload(playerName);
            Subscribe();
            if (!networkManager.StartClient())
            {
                Unsubscribe();
                LastDisconnectReason = "Client konnte nicht gestartet werden.";
                return false;
            }
            IsConnecting = true;
            RegisterHandlers();
            return true;
        }

        /// <summary>Leaves the session (host: ends it for everyone) and returns to the main menu.</summary>
        public void Leave(string reason = null)
        {
            if (reason != null) LastDisconnectReason = reason;
            ShutdownAndReturnToMenu();
        }

        private void ShutdownAndReturnToMenu()
        {
            IsConnecting = false;
            UnregisterHandlers();
            if (ServerMatch != null)
            {
                ServerMatch.StateChanged -= BroadcastLobby;
                ServerMatch.Dispose();
            }
            ServerMatch = null;
            ServerLobby = null;
            if (networkManager.IsListening) networkManager.Shutdown();
            Unsubscribe();
            if (UsingSteam && steam != null) steam.LeaveLobby();
            Client.Clear();
            SessionEnded?.Invoke();
            if (SceneManager.GetActiveScene().name != MainMenuScene) SceneManager.LoadScene(MainMenuScene);
        }

        private static byte[] BuildPayload(string name) => Encoding.UTF8.GetBytes(NetMsg.ProtocolVersion + "\n" + (name ?? string.Empty));

        // ---------------------------------------------------------------- approval and connection events

        private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.CreatePlayerObject = false;
            response.Pending = false;

            var text = request.Payload != null ? Encoding.UTF8.GetString(request.Payload) : string.Empty;
            var split = text.IndexOf('\n');
            var version = split >= 0 ? text.Substring(0, split) : text;
            var name = split >= 0 ? text.Substring(split + 1) : string.Empty;

            if (request.ClientNetworkId == NetworkManager.ServerClientId)
            {
                response.Approved = true;
                return;
            }
            if (version != NetMsg.ProtocolVersion)
            {
                response.Approved = false;
                response.Reason = "Andere Spielversion.";
                return;
            }
            if (ServerMatch == null || ServerMatch.Phase != MatchPhase.Lobby)
            {
                // NET-04: no mid-match join as an active player in Phase 0.
                response.Approved = false;
                response.Reason = "Es läuft gerade eine Runde. Bitte nach der Runde erneut beitreten.";
                return;
            }
            if (ServerLobby.Count >= LobbySettings.EffectiveMaxPlayers)
            {
                response.Approved = false;
                response.Reason = "Die Lobby ist voll.";
                return;
            }
            ServerLobby.RegisterPendingName(request.ClientNetworkId, name);
            response.Approved = true;
        }

        private void Subscribe()
        {
            networkManager.OnClientConnectedCallback += OnClientConnected;
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;
        }

        private void Unsubscribe()
        {
            networkManager.OnClientConnectedCallback -= OnClientConnected;
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        private void OnClientConnected(ulong clientId)
        {
            if (networkManager.IsServer)
            {
                if (clientId == NetworkManager.ServerClientId) return;
                ServerLobby.Add(clientId, false);
                BroadcastLobby();
                ServerMatch.SendStateTo(clientId);
            }
            else if (clientId == networkManager.LocalClientId)
            {
                IsConnecting = false;
                SessionStarted?.Invoke();
            }
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (networkManager.IsServer)
            {
                if (clientId == NetworkManager.ServerClientId) return;
                ServerLobby?.Remove(clientId);
                ServerMatch?.OnClientDisconnected(clientId);
                BroadcastLobby();
                return;
            }

            // Client side: our own connection ended (host left, rejected or network failure).
            if (clientId != networkManager.LocalClientId && networkManager.IsConnectedClient) return;
            // Approval rejections carry our own text; transport events carry NGO's technical "[Disconnect Event]..." string.
            var reason = networkManager.DisconnectReason;
            if (string.IsNullOrEmpty(reason) || reason.StartsWith("[Disconnect Event]"))
                reason = IsConnecting ? "Verbindung fehlgeschlagen." : "Die Verbindung zum Host wurde beendet.";
            LastDisconnectReason = reason;
            ShutdownAndReturnToMenu();
        }

        // ---------------------------------------------------------------- messaging

        private void RegisterHandlers()
        {
            if (_handlersRegistered) return;
            var messaging = networkManager.CustomMessagingManager;
            messaging.RegisterNamedMessageHandler(NetMsg.Lobby, OnLobbyMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Match, OnMatchMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Binding, OnBindingMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Team, OnTeamMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.InteractResult, OnInteractResultMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Notice, OnNoticeMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Self, OnSelfMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Inventory, OnInventoryMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Control, OnControlMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.RollCall, OnRollCallMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Spectate, OnSpectateMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Results, OnResultsMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Records, OnRecordsMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.Fx, OnFxMessage);
            messaging.RegisterNamedMessageHandler(NetMsg.VoiceOut, OnVoiceOutMessage);
            if (networkManager.IsServer)
            {
                messaging.RegisterNamedMessageHandler(NetMsg.Attack, OnAttackRequest);
                messaging.RegisterNamedMessageHandler(NetMsg.CameraView, OnCameraViewRequest);
                messaging.RegisterNamedMessageHandler(NetMsg.VoiceIn, OnVoiceInRequest);
                messaging.RegisterNamedMessageHandler(NetMsg.Drop, OnDropRequest);
                messaging.RegisterNamedMessageHandler(NetMsg.ControlRequest, OnControlRequest);
                messaging.RegisterNamedMessageHandler(NetMsg.LobbyUpdate, OnLobbyUpdateRequest);
                messaging.RegisterNamedMessageHandler(NetMsg.Input, OnInputRequest);
                messaging.RegisterNamedMessageHandler(NetMsg.Interact, OnInteractRequest);
                messaging.RegisterNamedMessageHandler(NetMsg.HostCommand, OnHostCommandRequest);
            }
            _handlersRegistered = true;
        }

        private void UnregisterHandlers()
        {
            if (!_handlersRegistered) return;
            var messaging = networkManager.CustomMessagingManager;
            if (messaging != null)
            {
                foreach (var name in new[] { NetMsg.Lobby, NetMsg.Match, NetMsg.Binding, NetMsg.Team, NetMsg.InteractResult, NetMsg.Notice,
                             NetMsg.Self, NetMsg.Inventory, NetMsg.Control, NetMsg.RollCall, NetMsg.Spectate, NetMsg.Results,
                             NetMsg.Records, NetMsg.Fx, NetMsg.VoiceOut, NetMsg.Attack, NetMsg.CameraView, NetMsg.VoiceIn,
                             NetMsg.LobbyUpdate, NetMsg.Input, NetMsg.Interact, NetMsg.HostCommand, NetMsg.Drop, NetMsg.ControlRequest })
                {
                    messaging.UnregisterNamedMessageHandler(name);
                }
            }
            _handlersRegistered = false;
        }

        /// <summary>Sends to one connection. The host delivers to itself synchronously.</summary>
        public void Send(string message, ulong clientId, Action<FastBufferWriter> write) => Send(message, clientId, write, DeliveryFor(message));

        public void Send(string message, ulong clientId, Action<FastBufferWriter> write, NetworkDelivery delivery)
        {
            if (!IsRunning) return;
            // Disconnect callbacks still arrive while NGO shuts down; the messaging manager is gone by then.
            var messaging = networkManager.CustomMessagingManager;
            if (messaging == null || networkManager.ShutdownInProgress) return;
            if (networkManager.IsServer && clientId != NetworkManager.ServerClientId && !networkManager.ConnectedClients.ContainsKey(clientId)) return;
            var writer = NetMsg.NewWriter();
            using (writer)
            {
                write(writer);
                messaging.SendNamedMessage(message, clientId, writer, delivery);
            }
        }

        /// <summary>Large messages (records, results) need the fragmenting channel; voice is unreliable.</summary>
        private static NetworkDelivery DeliveryFor(string message)
        {
            switch (message)
            {
                case NetMsg.Records:
                case NetMsg.Results:
                case NetMsg.Lobby:
                case NetMsg.Team:
                case NetMsg.Spectate:
                case NetMsg.Control:
                    return NetworkDelivery.ReliableFragmentedSequenced;
                case NetMsg.VoiceOut:
                    return NetworkDelivery.UnreliableSequenced;
                default:
                    return NetworkDelivery.ReliableSequenced;
            }
        }

        /// <summary>Public data only: sent to every connected client.</summary>
        public void Broadcast(string message, Action<FastBufferWriter> write)
        {
            if (!IsRunning || !networkManager.IsServer) return;
            foreach (var clientId in new List<ulong>(networkManager.ConnectedClientsIds)) Send(message, clientId, write);
        }

        public void SendToServer(string message, Action<FastBufferWriter> write, NetworkDelivery delivery = NetworkDelivery.ReliableSequenced)
        {
            if (!IsRunning) return;
            var messaging = networkManager.CustomMessagingManager;
            if (messaging == null || networkManager.ShutdownInProgress) return;
            var writer = NetMsg.NewWriter();
            using (writer)
            {
                write(writer);
                messaging.SendNamedMessage(message, NetworkManager.ServerClientId, writer, delivery);
            }
        }

        private void BroadcastLobby()
        {
            if (ServerLobby == null || !IsHost) return;
            foreach (var clientId in new List<ulong>(networkManager.ConnectedClientsIds))
            {
                if (!ServerLobby.TryGetMember(clientId, out _)) continue;
                var snapshot = ServerLobby.SnapshotFor(clientId, LobbySettings);
                Send(NetMsg.Lobby, clientId, w => snapshot.Write(w));
            }
        }

        // Client-side handlers. Messages are only accepted from the server.
        private void OnLobbyMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            Client.SetLobby(LobbySnapshot.Read(reader));
        }

        private void OnMatchMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            Client.SetMatch(MatchSnapshot.Read(reader));
        }

        private void OnBindingMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            Client.SetBinding(BindingMessage.Read(reader));
        }

        private void OnTeamMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out int roundId);
            reader.ReadValueSafe(out byte count);
            var entries = new List<TeamEntry>(count);
            for (var i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ushort actorId);
                reader.ReadValueSafe(out string name);
                entries.Add(new TeamEntry(actorId, name));
            }
            Client.SetTeam(roundId, entries);
        }

        private void OnInteractResultMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            Client.SetInteractResult(InteractResultMessage.Read(reader), Time.unscaledTimeAsDouble);
        }

        private void OnNoticeMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out string text);
            Client.SetNotice(text, Time.unscaledTimeAsDouble);
        }

        private void OnSelfMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            Client.SetSelf(SelfStatus.Read(reader), Time.unscaledTimeAsDouble);
        }

        private void OnInventoryMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            Client.SetInventory(InventoryMessage.Read(reader));
        }

        private void OnControlMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            Client.SetControl(ControlView.Read(reader), Time.unscaledTimeAsDouble);
        }

        private void OnRollCallMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out byte phaseIndex);
            Client.SetRollCall(phaseIndex, ListCodec.ReadNumbers(reader));
        }

        private void OnSpectateMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            var list = ListCodec.ReadSpectate(reader, out var roundId);
            Client.SetSpectate(roundId, list);
        }

        private void OnResultsMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            var list = ListCodec.ReadResults(reader, out var roundId, out var outcome, out var escapedNpcs);
            Client.SetResults(roundId, outcome, escapedNpcs, list);
        }

        private void OnRecordsMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            var set = RecordsCodec.Read(reader, out var roundId);
            Client.SetRecords(roundId, set);
        }

        public event Action<FxKind, Vector3> FxReceived;
        public event Action<ulong, ushort, byte[]> VoiceReceived;

        private void OnFxMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out byte kind);
            reader.ReadValueSafe(out Vector3 position);
            FxReceived?.Invoke((FxKind)kind, position);
        }

        private void OnVoiceOutMessage(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out byte channel);
            reader.ReadValueSafe(out int roundId);
            reader.ReadValueSafe(out ulong speaker);
            reader.ReadValueSafe(out ushort sequence);
            reader.ReadValueSafe(out byte[] payload);
            // A frame relayed just before a phase change can arrive after it (latency); play it only in the same channel and round.
            if ((Domain.Security.VoiceChannel)channel != Client.MyVoiceChannel || roundId != (Client.MyVoiceChannel == Domain.Security.VoiceChannel.Lobby ? 0 : Client.Match.RoundId))
            {
                Client.CountStaleVoiceFrame();
                return;
            }
            Client.CountVoiceFrame(speaker);
            VoiceReceived?.Invoke(speaker, sequence, payload);
        }

        // Server-side handlers. The sender id comes from the transport, never from the payload (NET-03).
        private void OnAttackRequest(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out int roundId);
            reader.ReadValueSafe(out ulong target);
            reader.ReadValueSafe(out byte kind);
            if (kind < 1 || kind > 3) return;
            ServerMatch?.HandleAttack(sender, roundId, target, (Domain.Security.AttackKind)kind);
        }

        private void OnCameraViewRequest(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out int roundId);
            reader.ReadValueSafe(out int index);
            ServerMatch?.HandleCameraView(sender, roundId, index);
        }

        /// <summary>COM-01 relay: the host forwards a voice frame only to connections in the sender's channel.</summary>
        private void OnVoiceInRequest(ulong sender, FastBufferReader reader)
        {
            if (ServerMatch == null || ServerLobby == null || !ServerLobby.TryGetMember(sender, out var speaker)) return;
            reader.ReadValueSafe(out ushort sequence);
            reader.ReadValueSafe(out byte[] payload);
            if (payload == null || payload.Length == 0 || payload.Length > 400) return;
            var channel = ServerMatch.VoiceChannelOf(sender);
            if (channel == Domain.Security.VoiceChannel.None)
            {
                ServerMatch.CountVoice(false);
                return;
            }
            foreach (var connection in new List<ulong>(networkManager.ConnectedClientsIds))
            {
                if (connection == sender || !Domain.Security.VoiceRouting.CanHear(channel, ServerMatch.VoiceChannelOf(connection))) continue;
                var playerId = speaker.PlayerId;
                var roundId = channel == Domain.Security.VoiceChannel.Lobby ? 0 : ServerMatch.RoundId;
                Send(NetMsg.VoiceOut, connection, w =>
                {
                    w.WriteValueSafe((byte)channel);
                    w.WriteValueSafe(roundId);
                    w.WriteValueSafe(playerId);
                    w.WriteValueSafe(sequence);
                    w.WriteValueSafe(payload);
                });
                ServerMatch.CountVoice(true);
            }
        }

        private void OnDropRequest(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out int roundId);
            reader.ReadValueSafe(out byte slot);
            ServerMatch?.HandleDrop(sender, roundId, slot);
        }

        private void OnControlRequest(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out int roundId);
            reader.ReadValueSafe(out byte op);
            reader.ReadValueSafe(out ushort target);
            reader.ReadValueSafe(out int evidenceId);
            ServerMatch?.HandleControlRequest(sender, roundId, (ControlOp)op, target, evidenceId);
        }

        /// <summary>Diagnostics: lobby update requests received by the host.</summary>
        public int LobbyUpdatesReceived { get; private set; }

        private void OnLobbyUpdateRequest(ulong sender, FastBufferReader reader)
        {
            LobbyUpdatesReceived++;
            if (ServerMatch == null || ServerMatch.Phase != MatchPhase.Lobby) return;
            reader.ReadValueSafe(out bool ready);
            reader.ReadValueSafe(out byte preference);
            ServerLobby.SetReady(sender, ready, (RolePreference)preference);
            BroadcastLobby();
        }

        private void OnInputRequest(ulong sender, FastBufferReader reader)
        {
            var input = InputMessage.Read(reader);
            ServerMatch?.HandleInput(sender, input);
        }

        private void OnInteractRequest(ulong sender, FastBufferReader reader)
        {
            var request = InteractRequest.Read(reader);
            ServerMatch?.HandleInteract(sender, request);
        }

        private void OnHostCommandRequest(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte command);
            reader.ReadValueSafe(out byte argument);
            ServerMatch?.HandleHostCommand(sender, (HostCommand)command, argument);
        }

        // ---------------------------------------------------------------- client API used by presentation

        public void RequestLobbyUpdate(bool ready, RolePreference preference)
        {
            SendToServer(NetMsg.LobbyUpdate, w =>
            {
                w.WriteValueSafe(ready);
                w.WriteValueSafe((byte)preference);
            });
        }

        public void RequestHostCommand(HostCommand command, byte argument = 0)
        {
            SendToServer(NetMsg.HostCommand, w =>
            {
                w.WriteValueSafe((byte)command);
                w.WriteValueSafe(argument);
            });
        }

        public void SendInput(in InputMessage input)
        {
            var copy = input;
            SendToServer(NetMsg.Input, w => copy.Write(w), NetworkDelivery.UnreliableSequenced);
        }

        public uint RequestInteract(ulong targetNetworkObjectId, byte actionId)
        {
            var request = new InteractRequest
            {
                RoundId = Client.Match.RoundId,
                RequestId = Client.NextRequestId(),
                TargetNetworkObjectId = targetNetworkObjectId,
                ActionId = actionId,
            };
            SendRawInteract(request);
            return request.RequestId;
        }

        public void RequestAttack(ulong targetNetworkObjectId, Domain.Security.AttackKind kind)
        {
            var roundId = Client.Match.RoundId;
            SendToServer(NetMsg.Attack, w =>
            {
                w.WriteValueSafe(roundId);
                w.WriteValueSafe(targetNetworkObjectId);
                w.WriteValueSafe((byte)kind);
            });
        }

        public void RequestCameraView(int cameraIndex)
        {
            var roundId = Client.Match.RoundId;
            SendToServer(NetMsg.CameraView, w =>
            {
                w.WriteValueSafe(roundId);
                w.WriteValueSafe(cameraIndex);
            });
        }

        public void SendVoiceFrame(ushort sequence, byte[] payload)
        {
            SendToServer(NetMsg.VoiceIn, w =>
            {
                w.WriteValueSafe(sequence);
                w.WriteValueSafe(payload);
            }, NetworkDelivery.UnreliableSequenced);
        }

        public void RequestDrop(int slot)
        {
            var roundId = Client.Match.RoundId;
            SendToServer(NetMsg.Drop, w =>
            {
                w.WriteValueSafe(roundId);
                w.WriteValueSafe((byte)slot);
            });
        }

        public void RequestControl(ControlOp op, ushort targetActorId, int evidenceId = 0)
        {
            var roundId = Client.Match.RoundId;
            SendToServer(NetMsg.ControlRequest, w =>
            {
                w.WriteValueSafe(roundId);
                w.WriteValueSafe((byte)op);
                w.WriteValueSafe(targetActorId);
                w.WriteValueSafe(evidenceId);
            });
        }

        /// <summary>Diagnostics: sends an arbitrary (possibly forged or replayed) request.</summary>
        public void SendRawInteract(InteractRequest request)
        {
            SendToServer(NetMsg.Interact, w => request.Write(w));
        }

        public double ServerTimeNow => IsRunning ? networkManager.ServerTime.Time : 0;
    }
}
