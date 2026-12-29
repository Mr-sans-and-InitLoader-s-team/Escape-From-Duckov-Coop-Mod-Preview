using Steamworks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace EscapeFromDuckovCoopMod
{
    public class SteamLobbyManager : MonoBehaviour
    {
        public readonly struct LobbyInfo
        {
            public LobbyInfo(CSteamID lobbyId, string lobbyName, string hostName, int memberCount, int maxMembers, bool requiresPassword)
                : this(lobbyId, lobbyName, hostName, memberCount, maxMembers, requiresPassword, null) { }

            public LobbyInfo(CSteamID lobbyId, string lobbyName, string hostName, int memberCount, int maxMembers, bool requiresPassword, bool? sharedMode)
            {
                LobbyId = lobbyId;
                LobbyName = lobbyName;
                HostName = hostName;
                MemberCount = memberCount;
                MaxMembers = maxMembers;
                RequiresPassword = requiresPassword;
                SharedMode = sharedMode;
            }

            public CSteamID LobbyId { get; }
            public string LobbyName { get; }
            public string HostName { get; }
            public int MemberCount { get; }
            public int MaxMembers { get; }
            public bool RequiresPassword { get; }
            public bool? SharedMode { get; }
        }

        public enum LobbyJoinError
        {
            None,
            SteamNotInitialized,
            LobbyMetadataUnavailable,
            IncorrectPassword
        }

        private sealed class LobbyMetadata
        {
            public LobbyInfo Info;
            public string PasswordHash = string.Empty;
        }

        public static SteamLobbyManager Instance { get; private set; }

        private const string LobbyModIdKey = "mod_id";
        private const string LobbyPasswordKey = "password";
        private const string LobbyPasswordProtectedKey = "password_protected";
        private const string LobbyNameKey = "name";
        private const string LobbyHostKey = "host";
        private const string LobbyVersionKey = "version";
        private const string LobbyProtocolKey = "transport_protocol";
        private const string LobbyCoopModeKey = "coop_mode";
        private const string LobbyModIdentifier = "EscapeFromDuckovCoopMod_v1.0";

        private CSteamID _currentLobbyId = CSteamID.Nil;
        private bool _isHost;
        private SteamLobbyOptions _pendingLobbyOptions = SteamLobbyOptions.CreateDefault();

        private readonly Dictionary<CSteamID, LobbyMetadata> _lobbyMetadata = new();
        private readonly List<LobbyInfo> _availableLobbies = new();
        private readonly Dictionary<CSteamID, string> _lobbyMembersCache = new();  // SteamID -> 用户名缓存

        public IReadOnlyList<LobbyInfo> AvailableLobbies => _availableLobbies;

        public event Action<IReadOnlyList<LobbyInfo>>? LobbyListUpdated;
        public event Action? LobbyJoined;  // 新增：Lobby 加入成功事件

        public bool IsInLobby => _currentLobbyId != CSteamID.Nil;
        public bool IsLobbyRequestPending { get; private set; }
        private bool _cancelledLobbyRequest;
        public bool IsHost => _isHost;
        public CSteamID CurrentLobbyId => _currentLobbyId;

        private CallResult<LobbyCreated_t> _lobbyCreatedCallback = null!;
        private Callback<LobbyEnter_t> _lobbyEnterCallback = null!;
        private Callback<LobbyChatUpdate_t> _lobbyChatUpdateCallback = null!;
        private CallResult<LobbyMatchList_t> _lobbyMatchListCallback = null!;
        private Callback<GameLobbyJoinRequested_t> _gameLobbyJoinRequestedCallback = null!;
        private Callback<LobbyDataUpdate_t> _lobbyDataUpdateCallback = null!;

        private void Awake()
        {
            if (Instance != null)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            InitializeCallbacks();
        }

        private void InitializeCallbacks()
        {
            if (!SteamManager.Initialized)
            {
                Debug.LogError("[SteamLobby] Steam未初始化");
                return;
            }

            _lobbyCreatedCallback = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
            _lobbyEnterCallback = Callback<LobbyEnter_t>.Create(OnLobbyEnter);
            _lobbyChatUpdateCallback = Callback<LobbyChatUpdate_t>.Create(OnLobbyChatUpdate);
            _lobbyMatchListCallback = CallResult<LobbyMatchList_t>.Create(OnLobbyMatchList);
            _gameLobbyJoinRequestedCallback = Callback<GameLobbyJoinRequested_t>.Create(OnGameLobbyJoinRequested);
            _lobbyDataUpdateCallback = Callback<LobbyDataUpdate_t>.Create(OnLobbyDataUpdate);

            Debug.Log("[SteamLobby] 回调已设置（包括邀请监听和数据更新）");
        }

        public void CreateLobby(SteamLobbyOptions? options = null)
        {
            if (!IndependentSessionEntry.Check(CoopAISettings.ActiveGeneral.PrivateSharedHome)) return;
            if (!SteamManager.Initialized)
            {
                Debug.LogError("[SteamLobby] Steam未初始化");
                return;
            }

            _pendingLobbyOptions = options ?? SteamLobbyOptions.CreateDefault();
            _pendingLobbyOptions.MaxPlayers = Mathf.Clamp(_pendingLobbyOptions.MaxPlayers, 2, 16);

            var lobbyType = _pendingLobbyOptions.Visibility == SteamLobbyVisibility.Public
                ? ELobbyType.k_ELobbyTypePublic
                : ELobbyType.k_ELobbyTypeFriendsOnly;

            Debug.Log($"[SteamLobby] 创建Lobby，最大玩家数: {_pendingLobbyOptions.MaxPlayers}，可见性: {_pendingLobbyOptions.Visibility}");

            _cancelledLobbyRequest = false;
            IsLobbyRequestPending = true;
            SteamAPICall_t apiCall = SteamMatchmaking.CreateLobby(
                lobbyType,
                _pendingLobbyOptions.MaxPlayers
            );
            _lobbyCreatedCallback.Set(apiCall);
        }

        public void RequestLobbyList()
        {
            if (!SteamManager.Initialized)
            {
                Debug.LogWarning("[SteamLobby] 无法请求Lobby列表：Steam未初始化");
                return;
            }

            Debug.Log("[SteamLobby] 请求当前游戏的Lobby列表");
            _lobbyMetadata.Clear();
            _availableLobbies.Clear();
            LobbyListUpdated?.Invoke(_availableLobbies);

            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(50);
            SteamMatchmaking.AddRequestLobbyListStringFilter(LobbyModIdKey, LobbyModIdentifier, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListStringFilter(LobbyProtocolKey, SteamPacketCodec.LobbyProtocol, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamAPICall_t apiCall = SteamMatchmaking.RequestLobbyList();
            _lobbyMatchListCallback.Set(apiCall);
        }

        public bool TryGetLobbyInfo(CSteamID lobbyId, out LobbyInfo info)
        {
            if (_lobbyMetadata.TryGetValue(lobbyId, out var meta))
            {
                info = meta.Info;
                return true;
            }

            info = default;
            return false;
        }

        public bool TryJoinLobbyWithPassword(CSteamID lobbyId, string password, out LobbyJoinError error)
        {
            error = LobbyJoinError.None;

            if (!SteamManager.Initialized)
            {
                error = LobbyJoinError.SteamNotInitialized;
                return false;
            }

            if (!_lobbyMetadata.TryGetValue(lobbyId, out var meta))
            {
                error = LobbyJoinError.LobbyMetadataUnavailable;
                SteamMatchmaking.RequestLobbyData(lobbyId);
                return false;
            }

            if (!string.IsNullOrEmpty(meta.PasswordHash))
            {
                var providedHash = HashPassword(password);
                if (!string.Equals(providedHash, meta.PasswordHash, StringComparison.Ordinal))
                {
                    error = LobbyJoinError.IncorrectPassword;
                    return false;
                }
            }

            JoinLobby(lobbyId);
            return true;
        }

        public void JoinLobby(CSteamID lobbyId)
        {
            if (!SharedHomeConnectionEntry.Check()) return;
            if (!IndependentSessionEntry.Check(CoopAISettings.ActiveGeneral.PrivateSharedHome)) return;
            if (!SteamManager.Initialized)
            {
                Debug.LogError("[SteamLobby] Steam未初始化");
                return;
            }

            Debug.Log($"[SteamLobby] 加入Lobby: {lobbyId}");
            _cancelledLobbyRequest = false;
            IsLobbyRequestPending = true;
            SteamMatchmaking.JoinLobby(lobbyId);
        }

        public void UpdateLobbySettings(SteamLobbyOptions options)
        {
            if (!IsHost || _currentLobbyId == CSteamID.Nil)
            {
                return;
            }

            ApplyLobbyMetadata(options);
        }

        public void LeaveLobby()
        {
            if (IsLobbyRequestPending) _cancelledLobbyRequest = true;
            IsLobbyRequestPending = false;
            if (_currentLobbyId != CSteamID.Nil)
            {
                Debug.Log($"[SteamLobby] 离开Lobby: {_currentLobbyId}");
                SteamMatchmaking.LeaveLobby(_currentLobbyId);
                if (_isHost && _lobbyMetadata.Remove(_currentLobbyId)) RefreshLobbyListCache();
                _currentLobbyId = CSteamID.Nil;
                _isHost = false;
                _lobbyMembersCache.Clear();  // 清空成员缓存
            }
        }

        public void InviteFriend()
        {
            if (_currentLobbyId == CSteamID.Nil)
            {
                Debug.LogWarning("[SteamLobby] 当前不在Lobby中");
                return;
            }

            SteamFriends.ActivateGameOverlayInviteDialog(_currentLobbyId);
            Debug.Log("[SteamLobby] 打开Steam邀请对话框");
        }

        public CSteamID GetLobbyOwner()
        {
            if (_currentLobbyId == CSteamID.Nil)
            {
                return CSteamID.Nil;
            }

            return SteamMatchmaking.GetLobbyOwner(_currentLobbyId);
        }

        /// <summary>
        /// 从缓存中获取 Lobby 成员的用户名
        /// </summary>
        public string GetCachedMemberName(CSteamID steamId)
        {
            if (_lobbyMembersCache.TryGetValue(steamId, out string name))
            {
                return name;
            }
            return null;
        }

        /// <summary>
        /// 检查 SteamID 是否在当前 Lobby 的成员缓存中
        /// </summary>
        public bool IsCachedMember(CSteamID steamId)
        {
            return _lobbyMembersCache.ContainsKey(steamId);
        }

        /// <summary>
        /// 获取所有已缓存的 Lobby 成员（SteamID 和用户名）
        /// </summary>
        public IReadOnlyDictionary<CSteamID, string> GetAllCachedMembers()
        {
            return _lobbyMembersCache;
        }

        private void OnGameLobbyJoinRequested(GameLobbyJoinRequested_t callback)
        {
            Debug.Log("╔════════════════════════════════════════════╗");
            Debug.Log("║   Steam邀请：玩家点击了加入游戏！          ║");
            Debug.Log("╚════════════════════════════════════════════╝");
            CSteamID lobbyId = callback.m_steamIDLobby;
            CSteamID friendId = callback.m_steamIDFriend;
            Debug.Log("[SteamLobby] 收到加入Lobby邀请");
            Debug.Log($"[SteamLobby] Lobby ID: {lobbyId}");
            Debug.Log($"[SteamLobby] 来自好友: {friendId} ({SteamFriends.GetFriendPersonaName(friendId)})");
            JoinLobby(lobbyId);
        }

        private void OnLobbyCreated(LobbyCreated_t callback, bool bIOFailure)
        {
            IsLobbyRequestPending = false;
            if (_cancelledLobbyRequest)
            {
                if (!bIOFailure && callback.m_eResult == EResult.k_EResultOK)
                    SteamMatchmaking.LeaveLobby(new CSteamID(callback.m_ulSteamIDLobby));
                return;
            }
            if (bIOFailure || callback.m_eResult != EResult.k_EResultOK)
            {
                Debug.LogError($"[SteamLobby] 创建Lobby失败: {callback.m_eResult}");
                var service = NetService.Instance;
                if (!IsInLobby && service && service.IsServer && service.TransportMode == NetworkTransportMode.SteamP2P)
                {
                    service.StopNetwork();
                    service.status = CoopLocalization.Get("net.startFailed");
                }
                return;
            }

            _currentLobbyId = new CSteamID(callback.m_ulSteamIDLobby);
            _isHost = true;

            Debug.Log($"[SteamLobby] Lobby创建成功: {_currentLobbyId}");
            Debug.Log("[SteamLobby] ✓ 设置为主机模式");

            ApplyLobbyMetadata(_pendingLobbyOptions);
        }

        private void ApplyLobbyMetadata(SteamLobbyOptions options)
        {
            if (_currentLobbyId == CSteamID.Nil)
            {
                return;
            }

            _pendingLobbyOptions = options;
            var lobbyName = string.IsNullOrWhiteSpace(options.LobbyName)
                ? "Duckov Lobby"
                : options.LobbyName.Trim();

            var maxPlayers = Mathf.Clamp(options.MaxPlayers, 2, 16);
            SteamMatchmaking.SetLobbyMemberLimit(_currentLobbyId, maxPlayers);
            SteamMatchmaking.SetLobbyData(_currentLobbyId, LobbyModIdKey, LobbyModIdentifier);
            SteamMatchmaking.SetLobbyData(_currentLobbyId, LobbyVersionKey, BuildInfo.ModVersion);
            SteamMatchmaking.SetLobbyData(_currentLobbyId, LobbyProtocolKey, SteamPacketCodec.LobbyProtocol);
            SteamMatchmaking.SetLobbyData(_currentLobbyId, LobbyNameKey, lobbyName);
            var sharedMode = SharedHome.Enabled;
            SteamMatchmaking.SetLobbyData(_currentLobbyId, LobbyCoopModeKey, sharedMode ? "shared" : "independent");

            var hostName = SteamFriends.GetPersonaName();
            if (string.IsNullOrWhiteSpace(hostName))
            {
                hostName = "Host";
            }
            SteamMatchmaking.SetLobbyData(_currentLobbyId, LobbyHostKey, hostName);

            var passwordHash = HashPassword(options.Password);
            SteamMatchmaking.SetLobbyData(_currentLobbyId, LobbyPasswordKey, passwordHash);
            SteamMatchmaking.SetLobbyData(_currentLobbyId, LobbyPasswordProtectedKey, string.IsNullOrEmpty(passwordHash) ? "0" : "1");
            SteamMatchmaking.SetLobbyJoinable(_currentLobbyId, true);

            var metadata = new LobbyMetadata
            {
                Info = new LobbyInfo(
                    _currentLobbyId,
                    lobbyName,
                    hostName,
                    SteamMatchmaking.GetNumLobbyMembers(_currentLobbyId),
                    maxPlayers,
                    !string.IsNullOrEmpty(passwordHash),
                    sharedMode
                ),
                PasswordHash = passwordHash
            };

            _lobbyMetadata[_currentLobbyId] = metadata;
            RefreshLobbyListCache();
        }

        private void OnLobbyEnter(LobbyEnter_t callback)
        {
            IsLobbyRequestPending = false;
            if (_cancelledLobbyRequest)
            {
                SteamMatchmaking.LeaveLobby(new CSteamID(callback.m_ulSteamIDLobby));
                return;
            }
            _currentLobbyId = new CSteamID(callback.m_ulSteamIDLobby);

            if (callback.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {
                Debug.Log($"[SteamLobby] 成功加入Lobby: {_currentLobbyId}");
                CSteamID hostId = SteamMatchmaking.GetLobbyOwner(_currentLobbyId);
                CSteamID myId = SteamUser.GetSteamID();
                Debug.Log($"[SteamLobby] Lobby主机: {hostId}");
                Debug.Log($"[SteamLobby] 我的Steam ID: {myId}");

                // 初始化缓存：加载所有已存在的成员
                _lobbyMembersCache.Clear();
                int memberCount = SteamMatchmaking.GetNumLobbyMembers(_currentLobbyId);
                for (int i = 0; i < memberCount; i++)
                {
                    CSteamID memberId = SteamMatchmaking.GetLobbyMemberByIndex(_currentLobbyId, i);
                    string memberName = SteamFriends.GetFriendPersonaName(memberId);
                    _lobbyMembersCache[memberId] = memberName;
                    Debug.Log($"[SteamLobby] 缓存成员: {memberName} (SteamID: {memberId.m_SteamID})");
                }

                if (hostId == myId)
                {
                    Debug.Log("[SteamLobby] ✓ 我是主机，启动联机服务器");
                    _isHost = true;
                    SteamLobbyHelper.TriggerMultiplayerHost();
                }
                else
                {
                    Debug.Log("[SteamLobby] ✓ 我是客户端，准备连接到主机");
                    _isHost = false;

                    if (SteamMatchmaking.GetLobbyData(_currentLobbyId, LobbyProtocolKey) != SteamPacketCodec.LobbyProtocol ||
                        SteamMatchmaking.GetLobbyData(_currentLobbyId, LobbyVersionKey) != BuildInfo.ModVersion)
                    {
                        Debug.LogError("[SteamLobby] 房主的联机版本或 Steam 网络协议不兼容");
                        MModUI.ShowTip(CoopLocalization.Get("ui.steam.protocolMismatch"));
                        LeaveLobby();
                        return;
                    }

                    if (!_lobbyMetadata.ContainsKey(_currentLobbyId)) CacheLobbySnapshot(_currentLobbyId);
                    Debug.Log("[SteamLobby] Lobby加入成功，自动连接到主机");
                    SteamLobbyHelper.TriggerMultiplayerConnect(hostId);
                }

                // 触发 Lobby 加入成功事件
                LobbyJoined?.Invoke();
            }
            else
            {
                Debug.LogError($"[SteamLobby] 加入Lobby失败: {callback.m_EChatRoomEnterResponse}");
                _currentLobbyId = CSteamID.Nil;
            }
        }

        private void OnLobbyChatUpdate(LobbyChatUpdate_t callback)
        {
            CSteamID lobbyId = new CSteamID(callback.m_ulSteamIDLobby);
            if (lobbyId != _currentLobbyId) return;
            CSteamID userId = new CSteamID(callback.m_ulSteamIDUserChanged);
            EChatMemberStateChange stateChange = (EChatMemberStateChange)callback.m_rgfChatMemberStateChange;
            string userName = SteamFriends.GetFriendPersonaName(userId);

            if ((stateChange & (EChatMemberStateChange.k_EChatMemberStateChangeLeft |
                EChatMemberStateChange.k_EChatMemberStateChangeDisconnected |
                EChatMemberStateChange.k_EChatMemberStateChangeKicked |
                EChatMemberStateChange.k_EChatMemberStateChangeBanned)) != 0)
            {
                var network = NetService.Instance?.netManager;
                if (network != null)
                    foreach (var peer in network.ConnectedPeerList)
                    {
                        if (peer.SteamId != userId.m_SteamID) continue;
                        // The lobby event may arrive before the socket close notification.
                        if (!_isHost && stateChange == EChatMemberStateChange.k_EChatMemberStateChangeLeft)
                            network.RoomClosedBy = peer;
                        peer.Disconnect();
                    }
            }

            switch (stateChange)
            {
                case EChatMemberStateChange.k_EChatMemberStateChangeEntered:
                    Debug.Log($"[SteamLobby] {userName} (SteamID: {userId.m_SteamID}) 加入了Lobby");
                    // 缓存成员信息
                    _lobbyMembersCache[userId] = userName;
                    break;
                case EChatMemberStateChange.k_EChatMemberStateChangeLeft:
                    Debug.Log($"[SteamLobby] {userName} 离开了Lobby");
                    // 移除缓存
                    _lobbyMembersCache.Remove(userId);
                    break;
                case EChatMemberStateChange.k_EChatMemberStateChangeDisconnected:
                    Debug.Log($"[SteamLobby] {userName} 断开连接");
                    _lobbyMembersCache.Remove(userId);
                    break;
                case EChatMemberStateChange.k_EChatMemberStateChangeKicked:
                    Debug.Log($"[SteamLobby] {userName} 被踢出");
                    _lobbyMembersCache.Remove(userId);
                    break;
                case EChatMemberStateChange.k_EChatMemberStateChangeBanned:
                    Debug.Log($"[SteamLobby] {userName} 被封禁");
                    _lobbyMembersCache.Remove(userId);
                    break;
            }

            if (_lobbyMetadata.TryGetValue(lobbyId, out var meta))
            {
                meta.Info = new LobbyInfo(
                    meta.Info.LobbyId,
                    meta.Info.LobbyName,
                    meta.Info.HostName,
                    SteamMatchmaking.GetNumLobbyMembers(lobbyId),
                    SteamMatchmaking.GetLobbyMemberLimit(lobbyId),
                    meta.Info.RequiresPassword,
                    meta.Info.SharedMode
                );
                _lobbyMetadata[lobbyId] = meta;
                RefreshLobbyListCache();
            }
        }

        private void OnLobbyMatchList(LobbyMatchList_t callback, bool bIOFailure)
        {
            if (bIOFailure)
            {
                Debug.LogError("[SteamLobby] 获取Lobby列表失败");
                return;
            }

            Debug.Log($"[SteamLobby] 找到 {callback.m_nLobbiesMatching} 个Lobby");

            for (int i = 0; i < callback.m_nLobbiesMatching; i++)
            {
                var lobbyId = SteamMatchmaking.GetLobbyByIndex(i);

                if (!_lobbyMetadata.ContainsKey(lobbyId))
                {
                    CacheLobbySnapshot(lobbyId);
                }

                SteamMatchmaking.RequestLobbyData(lobbyId);
            }
        }

        private void OnLobbyDataUpdate(LobbyDataUpdate_t callback)
        {
            if (callback.m_bSuccess == 0)
            {
                return;
            }

            var lobbyId = new CSteamID(callback.m_ulSteamIDLobby);

            CacheLobbySnapshot(lobbyId);
        }

        private void CacheLobbySnapshot(CSteamID lobbyId)
        {
            var lobbyName = SteamMatchmaking.GetLobbyData(lobbyId, LobbyNameKey);
            if (string.IsNullOrWhiteSpace(lobbyName))
            {
                lobbyName = $"Lobby {lobbyId}";
            }

            var hostName = SteamMatchmaking.GetLobbyData(lobbyId, LobbyHostKey);
            if (string.IsNullOrWhiteSpace(hostName))
            {
                hostName = "Host";
            }

            var passwordHash = SteamMatchmaking.GetLobbyData(lobbyId, LobbyPasswordKey);
            var passwordProtectedFlag = SteamMatchmaking.GetLobbyData(lobbyId, LobbyPasswordProtectedKey);
            var requiresPassword = !string.IsNullOrEmpty(passwordHash) || passwordProtectedFlag == "1";
            bool? sharedMode = SteamMatchmaking.GetLobbyData(lobbyId, LobbyCoopModeKey) switch
            {
                "shared" => true,
                "independent" => false,
                _ => null
            };
            var memberCount = SteamMatchmaking.GetNumLobbyMembers(lobbyId);
            var maxMembers = SteamMatchmaking.GetLobbyMemberLimit(lobbyId);
            if (maxMembers <= 0)
            {
                maxMembers = Mathf.Max(memberCount, 2);
            }

            _lobbyMetadata[lobbyId] = new LobbyMetadata
            {
                Info = new LobbyInfo(lobbyId, lobbyName, hostName, memberCount, maxMembers, requiresPassword, sharedMode),
                PasswordHash = passwordHash
            };

            RefreshLobbyListCache();
        }

        private void RefreshLobbyListCache()
        {
            _availableLobbies.Clear();
            _availableLobbies.AddRange(_lobbyMetadata.Values.Select(meta => meta.Info).OrderBy(info => info.LobbyName, StringComparer.OrdinalIgnoreCase));
            LobbyListUpdated?.Invoke(_availableLobbies);
        }

        private static string HashPassword(string password)
        {
            if (string.IsNullOrEmpty(password))
                return string.Empty;

            using (var sha = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(password);
                var hashBytes = sha.ComputeHash(bytes);

                // 手工把 byte[] 转十六进制（大写）
                var sb = new StringBuilder(hashBytes.Length * 2);
                for (int i = 0; i < hashBytes.Length; i++)
                    sb.Append(hashBytes[i].ToString("X2"));
                return sb.ToString();
            }
        }

        private void OnDestroy()
        {
            LeaveLobby();
            LobbyListUpdated = null;
            _availableLobbies.Clear();
            _lobbyMetadata.Clear();
        }
    }
}
