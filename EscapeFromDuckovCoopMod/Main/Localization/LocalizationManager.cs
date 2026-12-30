// Escape-From-Duckov-Coop-Mod-Preview
// Copyright (C) 2025  Mr.sans and InitLoader's team
//
// This program is not a free software.
// It's distributed under a license based on AGPL-3.0,
// with strict additional restrictions:
//  YOU MUST NOT use this software for commercial purposes.
//  YOU MUST NOT use this software to run a headless game server.
//  YOU MUST include a conspicuous notice of attribution to
//  Mr-sans-and-InitLoader-s-team/Escape-From-Duckov-Coop-Mod-Preview as the original author.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using SodaCraft.Localizations;
using Newtonsoft.Json.Linq;

namespace EscapeFromDuckovCoopMod
{
    /// <summary>
    /// 중앙 집중식 로컬라이제이션 관리자
    /// JSON 파일에서 번역을 로드하고 관리합니다
    /// </summary>
    public static class CoopLocalization
    {
        private static Dictionary<string, string> currentTranslations = new Dictionary<string, string>();
        private static string currentLanguageCode = "en-US";
        private static bool isInitialized = false;
        private static SystemLanguage lastSystemLanguage = SystemLanguage.Unknown;

        /// <summary>
        /// 로컬라이제이션 시스템 초기화
        /// </summary>
        public static void Initialize()
        {
            if (isInitialized) return;

            // 게임의 현재 언어 감지
            DetectAndLoadLanguage();
            isInitialized = true;

            Debug.Log($"[CoopLocalization] Initialized with language: {currentLanguageCode}");
        }

        /// <summary>
        /// 시스템 언어 변경 확인 및 리로드
        /// </summary>
        public static void CheckLanguageChange()
        {
            if (!isInitialized) return;

            var currentSystemLang = LocalizationManager.CurrentLanguage;
            if (currentSystemLang != lastSystemLanguage)
            {
                Debug.Log($"[CoopLocalization] Language changed from {lastSystemLanguage} to {currentSystemLang}, reloading translations...");
                DetectAndLoadLanguage();
            }
        }

        /// <summary>
        /// 시스템 언어 감지 및 번역 로드
        /// </summary>
        private static void DetectAndLoadLanguage()
        {
            var systemLang = LocalizationManager.CurrentLanguage;
            lastSystemLanguage = systemLang;

            switch (systemLang)
            {
                case SystemLanguage.ChineseSimplified:
                case SystemLanguage.ChineseTraditional:
                case SystemLanguage.Chinese:
                    currentLanguageCode = "zh-CN";
                    break;
                case SystemLanguage.Korean:
                    currentLanguageCode = "ko-KR";
                    break;
                case SystemLanguage.Japanese:
                    currentLanguageCode = "ja-JP";
                    break;
                case SystemLanguage.Russian:
                    currentLanguageCode = "ru-RU";
                    break;
                case SystemLanguage.German:
                    currentLanguageCode = "de-DE";
                    break;
                case SystemLanguage.Portuguese:
                    currentLanguageCode = "pt-BR";
                    break;
                case SystemLanguage.English:
                default:
                    currentLanguageCode = "en-US";
                    break;
            }

            LoadTranslations(currentLanguageCode);
        }

        /// <summary>
        /// JSON 파일에서 번역 로드
        /// </summary>
        private static void LoadTranslations(string languageCode)
        {
            currentTranslations.Clear();

            try
            {
                // Mod 폴더 경로 찾기
                string modPath = Path.GetDirectoryName(typeof(CoopLocalization).Assembly.Location);
                string localizationPath = Path.Combine(modPath, "Localization", $"{languageCode}.json");

                // JSON 파일이 없으면 폴백으로 영어 사용
                if (!File.Exists(localizationPath))
                {
                    Debug.LogWarning($"[CoopLocalization] Translation file not found: {localizationPath}, using fallback translations");
                    LoadFallbackTranslations();
                    return;
                }

                string json = File.ReadAllText(localizationPath);

                // JSON 문자열의 이스케이프와 줄바꿈을 함께 처리
                ParseJsonTranslations(json);

                if (currentTranslations.Count > 0)
                {
                    Debug.Log($"[CoopLocalization] Loaded {currentTranslations.Count} translations from {localizationPath}");
                }
                else
                {
                    Debug.LogWarning($"[CoopLocalization] Failed to parse translation file, using fallback");
                    LoadFallbackTranslations();
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[CoopLocalization] Error loading translations: {e.Message}");
                LoadFallbackTranslations();
            }
        }

        private static void ParseJsonTranslations(string json)
        {
            var entries = JObject.Parse(json)["translations"] as JArray;
            if (entries == null) return;
            foreach (var entry in entries)
            {
                var key = (string)entry["key"];
                var value = (string)entry["value"];
                if (!string.IsNullOrEmpty(key) && value != null)
                    currentTranslations[key] = value;
            }
        }

        /// <summary>
        /// 폴백 번역 로드 (JSON 파일이 없을 때)
        /// </summary>
        private static void LoadFallbackTranslations()
        {
            // 기본 영어 번역을 하드코딩으로 제공
            currentTranslations.Clear();
            currentTranslations["ui.window.title"] = "Co-op Mod Control Panel";
            currentTranslations["ui.version.newYear"] = "Happy Chinese New Year!";
            currentTranslations["ui.sharedHome.displayHostOnly"] = "In shared mode, the host edits display contents and guests see the synchronized display. All players can use the common warehouse.";
            currentTranslations["ui.sharedHome.consoleHostOnly"] = "In shared mode, the host installs console equipment. All players can play the installed games.";
            currentTranslations["net.sharedHome.entryFailed"] = "Could not load the shared room. Disconnected and restored your personal save. Please check the log.";
            currentTranslations["ui.sharedHome.paymentFailed"] = "Unable to complete this payment. Please try again.";
            currentTranslations["net.sharedHome.title"] = "Shared mode: connection failed";
            currentTranslations["net.sharedHome.close"] = "Close";
            currentTranslations["net.sharedHome.rejectedHost"] = "Player {0} could not connect: shared mode compatibility check failed.";
            currentTranslations["net.sharedHome.rejectedClient"] = "Could not join: shared mode compatibility check failed.";
            currentTranslations["net.sharedHome.invalid"] = "The enabled mod list or game version could not be verified. Restart both games and check that all enabled mods load correctly.";
            currentTranslations["net.sharedHome.protocol"] = "Shared mode validation protocols differ. Install the same co-op build on both sides.";
            currentTranslations["net.sharedHome.game"] = "Game version differs. Host: {1}; client: {2}.";
            currentTranslations["net.sharedHome.coop"] = "Co-op version differs. Host: {1}; client: {2}.";
            currentTranslations["net.sharedHome.missing"] = "Client is missing enabled mod: {0} (host version: {1}).";
            currentTranslations["net.sharedHome.extra"] = "Client has an extra enabled mod: {0} (client version: {2}).";
            currentTranslations["net.sharedHome.version"] = "Mod version differs: {0}. Host: {1}; client: {2}.";
            currentTranslations["net.sharedHome.hash"] = "Mod DLL differs: {0}.\nHost SHA-256:\n{1}\nClient SHA-256:\n{2}";
            currentTranslations["net.sharedHome.unreadable"] = "Could not read the DLL for enabled mod: {0}. Restore the mod files and restart the game.";
            currentTranslations["net.sharedHome.timeout"] = "Shared mode compatibility validation timed out. Check the connection and install the same co-op build on both sides.";
            currentTranslations["ui.sharedHome"] = "Private shared mode";
            currentTranslations["ui.sharedHome.desc"] = "Enable before hosting; guests share automatically. The host saves experience, levels, skills, quests, kills, maps, beacons, recipes, money, storage, buildings and decorations. Appearance, backpacks and equipment are saved per player and restored on rejoining. First visits create a character with native customization; tutorial progress follows the host. Personal saves are preserved and restored on leaving. Locked while connected.";
            currentTranslations["ui.coopMode.title"] = "Choose your co-op mode";
            currentTranslations["ui.coopMode.hint"] = "Hover over a card for details. When joining a room, the host decides the mode.";
            currentTranslations["ui.coopMode.select"] = "SELECT  ›";
            currentTranslations["ui.coopMode.independent.title"] = "Independent Co-op";
            currentTranslations["ui.coopMode.independent.tag"] = "YOUR CHARACTER · YOUR PROGRESS";
            currentTranslations["ui.coopMode.independent.summary"] = "• Explore and fight together<br>• Keep your own character progress<br>• Load a save with the tutorial completed";
            currentTranslations["ui.coopMode.independent.detail"] = "Before co-op<br>Finish the tutorial offline and reach the bunker, then load that save to host or join.<br><br>Your own save<br>Keep your own experience, skills, quests, unlocks, storage and equipment.<br><br>Explore, fight and extract together.";
            currentTranslations["ui.coopMode.independent.enterSave"] = "Independent Co-op requires a loaded save. Enter your current save before hosting or joining a room.";
            currentTranslations["ui.coopMode.independent.tutorialRequired"] = "The current save has not completed the tutorial. Finish it offline and reach the bunker before using Independent Co-op.";
            currentTranslations["ui.coopMode.shared.title"] = "Shared Co-op";
            currentTranslations["ui.coopMode.shared.tag"] = "ONE WORLD · SHARED PROGRESS";
            currentTranslations["ui.coopMode.shared.summary"] = "• Build one world together<br>• Shared progress and public storage<br>• Characters saved by the host";
            currentTranslations["ui.coopMode.shared.detail"] = "One shared adventure<br>Experience, levels, skills, quests, map unlocks, storage, buildings and decorations follow the host world.<br><br>Your own character<br>The host saves your appearance, backpack and gear. New visitors create a character.<br><br>Your personal save stays separate.";
            currentTranslations["ui.steam.coopMode.shared"] = "Shared co-op";
            currentTranslations["ui.steam.coopMode.independent"] = "Independent co-op";
            currentTranslations["ui.steam.coopMode.unknown"] = "Mode unknown";
            currentTranslations["ui.coopMode.switch"] = "Switch mode";
            currentTranslations["net.disconnect.returning"] = "Returning to the main menu. Rejoin to return to the host map.";
            currentTranslations["net.disconnect.reconnect"] = "Check your network and reconnect to the host.";
            currentTranslations["net.reconnect.cancel"] = "Cancel reconnect";
            currentTranslations["net.reconnect.countdown"] = "Reconnecting in {0} seconds";
            currentTranslations["net.reconnect.connecting"] = "Reconnecting ({0}/5)…";
            currentTranslations["net.reconnect.connected"] = "Connection restored.";
            currentTranslations["net.reconnect.stopped"] = "Automatic reconnect stopped. You can rejoin manually.";
            currentTranslations["ui.coopMode.eyebrow"] = "ESCAPE FROM DUCKOV  /  COOPERATIVE";
            currentTranslations["ui.window.playerStatus"] = "Player Status";
            currentTranslations["ui.mode.current"] = "Current Mode";
            currentTranslations["ui.mode.server"] = "Server";
            currentTranslations["ui.mode.client"] = "Client";
            currentTranslations["ui.mode.switchTo"] = "Switch to {0} Mode";
            currentTranslations["ui.hostList.title"] = "🔍 LAN Host List";
            currentTranslations["ui.hostList.empty"] = "(Waiting for broadcast, no hosts found)";
            currentTranslations["ui.hostList.connect"] = "Connect";
            currentTranslations["ui.manualConnect.title"] = "Manual IP and Port Connection:";
            currentTranslations["ui.manualConnect.ip"] = "IP:";
            currentTranslations["ui.manualConnect.port"] = "Port:";
            currentTranslations["ui.manualConnect.button"] = "Manual Connect";
            currentTranslations["ui.manualConnect.portError"] = "Invalid port format";
            currentTranslations["ui.status.label"] = "Status:";
            currentTranslations["ui.status.notConnected"] = "Not Connected";
            currentTranslations["ui.status.connecting"] = "Connecting...";
            currentTranslations["ui.status.connected"] = "Connected";
            currentTranslations["ui.room.members"] = "Players in room";
            currentTranslations["ui.room.hideHint"] = "Hiding this panel keeps you connected.";
            currentTranslations["ui.room.details"] = "Room details";
            currentTranslations["ui.room.progress"] = "Save";
            currentTranslations["ui.room.member"] = "Player";
            currentTranslations["ui.room.host"] = "Host";
            currentTranslations["ui.room.hostSave"] = "Host’s shared save";
            currentTranslations["ui.room.closeHint"] = "Closing the room disconnects all guests.";
            currentTranslations["ui.room.sharedHint"] = "Leaving restores your personal save and returns you to the main menu.";
            currentTranslations["ui.room.independentHint"] = "After leaving, you can keep playing solo on your current save.";
            currentTranslations["ui.room.close"] = "Close room";
            currentTranslations["ui.room.cancelJoin"] = "Cancel connection";
            currentTranslations["ui.room.switchTitle"] = "Switch to {0}?";
            currentTranslations["ui.room.closeWarning"] = "The room will close and all guests will disconnect. You can keep playing solo.";
            currentTranslations["ui.room.cancelWarning"] = "The current connection attempt will stop. You will not reconnect automatically.";
            currentTranslations["ui.room.sharedWarning"] = "You’ll leave the shared room and return to the main menu with your personal save restored. Other players can keep playing.";
            currentTranslations["ui.room.leaveWarning"] = "You’ll leave the room and keep playing solo on this save. Other players can keep playing together.";
            currentTranslations["ui.room.switchWarning"] = "Switching transport will end your current connection.";
            currentTranslations["ui.room.confirmSwitch"] = "Confirm switch";
            currentTranslations["ui.room.closed"] = "Room closed";
            currentTranslations["ui.room.cancelled"] = "Connection cancelled";
            currentTranslations["ui.room.returning"] = "You left the shared room. Restoring your personal save and returning to the main menu.";
            currentTranslations["ui.steam.leaveLobby"] = "Leave Lobby";
            currentTranslations["ui.steam.lobby.left"] = "Left lobby";
            currentTranslations["ui.actions.settings"] = "Co-op Settings";
            currentTranslations["ui.actions.quickActions"] = "Quick Actions";
            currentTranslations["ui.transport.label"] = "Transport Mode";
            currentTranslations["ui.transport.mode.direct"] = "Direct Connection";
            currentTranslations["ui.transport.mode.steam"] = "Steam P2P";
            currentTranslations["ui.server.listenPort"] = "Server Listening Port:";
            currentTranslations["ui.server.connections"] = "Current Connections:";
            currentTranslations["ui.hint.toggleUI"] = "{0} Show/Hide";
            currentTranslations["ui.guide.shortcut"] = "Co-op shortcut";
            currentTranslations["ui.guide.skip"] = "Skip";
            currentTranslations["ui.guide.hide"] = "Hide the co-op panel";
            currentTranslations["ui.guide.try"] = "Press {0} on your keyboard or click the highlighted button below.";
            currentTranslations["ui.guide.show"] = "Reopen the co-op panel";
            currentTranslations["ui.guide.again"] = "Press {0} again. This shortcut also works in game.";
            currentTranslations["ui.backups.title"] = "Save backups";
            currentTranslations["ui.backups.slot"] = "Slot {0}";
            currentTranslations["ui.backups.current"] = "Current slot {0}";
            currentTranslations["ui.backups.regular"] = "Co-op";
            currentTranslations["ui.backups.raid"] = "Pre-raid";
            currentTranslations["ui.backups.restore"] = "Restore backup";
            currentTranslations["ui.backups.noBackups"] = "No backups of this type for this slot.";
            currentTranslations["ui.backups.latest"] = "Latest";
            currentTranslations["ui.backups.invalid"] = "This backup cannot be read. Choose a different one.";
            currentTranslations["ui.backups.offline"] = "Preview only. Disconnect and return to the main menu to restore a save.";
            currentTranslations["ui.backups.incomplete"] = "Character or storage data is missing. Preview only.";
            currentTranslations["ui.backups.hint"] = "Previewing leaves saves unchanged. You can choose a destination when you restore.";
            currentTranslations["ui.backups.error"] = "Could not complete the operation. Check the save files or co-op log.";
            currentTranslations["ui.backups.level"] = "Level";
            currentTranslations["ui.backups.day"] = "Days";
            currentTranslations["ui.backups.time"] = "Play time";
            currentTranslations["ui.backups.quests"] = "Quests done";
            currentTranslations["ui.backups.money"] = "Balance";
            currentTranslations["ui.backups.storage"] = "Storage";
            currentTranslations["ui.backups.gear"] = "Gear";
            currentTranslations["ui.backups.bag"] = "Backpack";
            currentTranslations["ui.backups.safe"] = "Safe";
            currentTranslations["ui.backups.search"] = "Search by name or ID";
            currentTranslations["ui.backups.durability"] = "Durability {0}";
            currentTranslations["ui.backups.missing"] = "This backup has no data for this section.";
            currentTranslations["ui.backups.empty"] = "No items here.";
            currentTranslations["ui.backups.noMatches"] = "No matching items.";
            currentTranslations["ui.backups.choose"] = "Choose a destination slot";
            currentTranslations["ui.backups.source"] = "Backup from slot {0}   ·   {1}";
            currentTranslations["ui.backups.cancel"] = "Cancel";
            currentTranslations["ui.backups.confirm"] = "Restore to slot {0}";
            currentTranslations["ui.backups.vacant"] = "Empty slot";
            currentTranslations["ui.backups.create"] = "Write this backup to empty slot {0} and make it the active save for Continue.";
            currentTranslations["ui.backups.overwrite"] = "This will overwrite slot {0} and make it the active save for Continue. The previous save will be kept in that slot’s co-op backups. Up to five are retained.";
            currentTranslations["ui.backups.changed"] = "The save, backup or session changed. Select the backup and confirm again.";
            currentTranslations["ui.backups.success"] = "Restored to slot {0}. Close this window and select Continue to load it.";
            currentTranslations["ui.backups.missingItems"] = "Some items are unknown. Enable the original item mods before loading.";
            currentTranslations["ui.playerStatus.toggle"] = "Player List";
            currentTranslations["ui.playerStatus.id"] = "ID:";
            currentTranslations["ui.playerStatus.name"] = "Name:";
            currentTranslations["ui.playerStatus.latency"] = "Latency:";
            currentTranslations["ui.playerStatus.inGame"] = "In Game:";
            currentTranslations["ui.playerStatus.yes"] = "Yes";
            currentTranslations["ui.playerStatus.no"] = "No";
            currentTranslations["ui.debug.printLootBoxes"] = "[Debug] Print all lootboxes in this map";
            currentTranslations["ui.vote.mapVote"] = "Map Vote / Ready  [{0}]";
            currentTranslations["ui.vote.pressKey"] = "Press {0} to toggle ready (Current: {1})";
            currentTranslations["ui.vote.ready"] = "Ready";
            currentTranslations["ui.vote.notReady"] = "Not Ready";
            currentTranslations["ui.vote.playerReadyStatus"] = "Player Ready Status:";
            currentTranslations["ui.vote.readyIcon"] = "✅ Ready";
            currentTranslations["ui.vote.notReadyIcon"] = "⌛ Not Ready";
            currentTranslations["ui.spectator.mode"] = "Spectator Mode: LMB ▶ Next | RMB ◀ Previous | Press F8 to end and view results (failsafe)";
            currentTranslations["ui.settings.nav.dangerousOptions"] = "Dangerous Options";
            currentTranslations["ui.settings.dangerousOptions.subtitle"] = "These settings apply only to you. Disabling the stack safety check may cause the game to freeze.";
            currentTranslations["ui.settings.stackSafetyCheck"] = "Stack Safety Check";
            currentTranslations["ui.settings.stackSafetyCheck.desc"] = "Checks whether items can stack and whether the source count decreases. Stops unsafe automatic merges and warns you. When off, it neither blocks nor warns.";
            currentTranslations["ui.settings.stackSafetyCheck.warning"] = "Blocked an unsafe stack merge for {0}. Check the item counts in your inventory and the container.";
            currentTranslations["ui.settings.friendlyFirePlayers"] = "Friendly Fire (Players)";
            currentTranslations["ui.settings.friendlyFirePlayers.desc"] = "Host only. When enabled, new and existing player proxies are set to the neutral team so friendly fire is possible; disabling restores everyone to the Player team.";
            currentTranslations["ui.settings.themeMode"] = "UI Theme";
            currentTranslations["ui.settings.themeAfterFestival"] = "Theme after Chinese New Year";
            currentTranslations["ui.settings.themeMode.desc"] = "Switches the co-op panel theme locally.";
            currentTranslations["ui.settings.theme.white"] = "White";
            currentTranslations["ui.settings.theme.black"] = "Black";
            currentTranslations["ui.settings.theme.spring"] = "Chinese New Year";
            currentTranslations["ui.settings.theme.summer"] = "Summer";
            currentTranslations["ui.difficulty.spawnBonus"] = "Enemy Spawn Bonus (additive)";
            currentTranslations["ui.difficulty.spawnBonus.desc"] = "Adds to the base enemy spawn multiplier (e.g., +1 doubles spawns).";
            currentTranslations["ui.difficulty.forceBoss"] = "Force Boss Spawn";
            currentTranslations["ui.difficulty.forceBoss.desc"] = "Only Impossible and custom difficulties should toggle this on.";
            currentTranslations["vehicle.control.title"] = "Vehicle Control";
            currentTranslations["vehicle.control.current"] = "Controller: {0}";
            currentTranslations["vehicle.control.unassigned"] = "Assigning";
            currentTranslations["vehicle.control.riders"] = "Riders: {0}";
            currentTranslations["vehicle.control.requester"] = "Requester: {0}";
            currentTranslations["vehicle.control.key"] = "F2";
            currentTranslations["vehicle.control.action.approve"] = "Approve control request";
            currentTranslations["vehicle.control.action.controlling"] = "You are controlling this vehicle";
            currentTranslations["vehicle.control.action.pending"] = "Request sent, waiting for approval";
            currentTranslations["vehicle.control.action.request"] = "Request control";
            currentTranslations["vehicle.control.tip.approved"] = "Approved {0} to control the vehicle";
            currentTranslations["vehicle.control.tip.requested"] = "Vehicle control requested. Wait for the current controller to press F2";
            currentTranslations["vehicle.control.tip.incomingRequest"] = "{0} requests vehicle control. Press F2 to approve";

            // Scene 관련
            currentTranslations["scene.waitingForHost"] = "[Coop] Waiting for host to finish loading… (Auto-enter after 100s if delayed)";
            currentTranslations["scene.hostReady"] = "Host ready, entering…";

            // Network 관련
            currentTranslations["net.connectionSuccess"] = "Connected successfully: {0}";
            currentTranslations["net.connectedTo"] = "Connected to {0}";
            currentTranslations["net.disconnected"] = "Disconnected: {0}, Reason: {1}";
            currentTranslations["net.connectionLost"] = "Connection Lost";
            currentTranslations["net.raidItemsRecovered"] = "Restored the items saved before your last co-op session was interrupted.";
            currentTranslations["net.networkError"] = "Network error: {0} from {1}";
            currentTranslations["net.hostDiscovered"] = "Host discovered: {0}";
            currentTranslations["net.serverStarted"] = "Server started, listening on port {0}";
            currentTranslations["net.serverStartFailed"] = "Server start failed, check if port is already in use";
            currentTranslations["net.clientStarted"] = "Client started";
            currentTranslations["net.clientStartFailed"] = "Client start failed";
            currentTranslations["net.networkStarted"] = "Network started";
            currentTranslations["net.networkStopped"] = "Network stopped";
            currentTranslations["net.ipEmpty"] = "IP is empty";
            currentTranslations["net.invalidPort"] = "Invalid port";
            currentTranslations["net.serverModeCannotConnect"] = "Server mode cannot connect to other hosts";
            currentTranslations["net.alreadyConnecting"] = "Already connecting.";
            currentTranslations["net.clientNetworkStartFailed"] = "Failed to start client network: {0}";
            currentTranslations["net.clientNetworkStartFailedStatus"] = "Client network start failed";
            currentTranslations["net.clientNotStarted"] = "Client not started";
            currentTranslations["net.connectingTo"] = "Connecting to: {0}:{1}";
            currentTranslations["net.connectionFailedLog"] = "Failed to connect to host: {0}";
            currentTranslations["net.connectionFailed"] = "Connection failed";

            // AI sync tuning
            currentTranslations["ui.aiSettings.title"] = "Co-op AI Sync";
            currentTranslations["ui.aiSettings.toggleHint"] = "{0} Show/Hide";
            currentTranslations["ui.aiSettings.traffic.title"] = "AI traffic";
            currentTranslations["ui.aiSettings.traffic.hint"] = "Hover over the title for AI traffic details. Choose what appears after the version on your screen.";
            currentTranslations["ui.aiSettings.traffic.overlay"] = "Version display";
            currentTranslations["ui.aiSettings.traffic.versionOnly"] = "Version only";
            currentTranslations["ui.aiSettings.traffic.upload"] = "Upload";
            currentTranslations["ui.aiSettings.traffic.download"] = "Download";
            currentTranslations["ui.aiSettings.traffic.latency"] = "Latency";
            currentTranslations["ui.aiSettings.traffic.states"] = "AI states";
            currentTranslations["ui.aiSettings.traffic.snapshots"] = "Snapshots";
            currentTranslations["ui.aiSettings.traffic.subtitle"] = "Per second, excluding transport overhead. Hosts see data sent to each guest. Guests see data received locally.";
            currentTranslations["ui.aiSettings.traffic.empty"] = "Traffic appears when you join a host or a guest connects.";
            currentTranslations["ui.aiSettings.traffic.row"] = "{0}     States {1}/s · {2} B/s     Snapshot chunks {3}/s · {4} B/s";
            currentTranslations["ui.aiSettings.lowBandwidthMode"] = "Low bandwidth mode";
            currentTranslations["ui.aiSettings.lowBandwidthMode.desc"] = "Spaces out snapshots and groups distant AI and repeated movement updates.\nBosses, close combat, hits and deaths sync as usual.\nEven when off, direct hosts do this briefly if queues or latency spike.";
            currentTranslations["ui.aiSettings.section.distance.title"] = "Sync Distance";
            currentTranslations["ui.aiSettings.section.distance.subtitle"] = "Control when AI wakes or sleeps";
            currentTranslations["ui.aiSettings.activationRadius"] = "Activation Radius";
            currentTranslations["ui.aiSettings.deactivationRadius"] = "Sleep Radius";
            currentTranslations["ui.aiSettings.section.pacing.title"] = "Sync Rhythm";
            currentTranslations["ui.aiSettings.section.pacing.subtitle"] = "Broadcast and sampling cadence";
            currentTranslations["ui.aiSettings.activationRetryInterval"] = "Activation Retry Interval";
            currentTranslations["ui.aiSettings.stateBroadcastInterval"] = "Base state interval (s)";
            currentTranslations["ui.aiSettings.stateBroadcastInterval.desc"] = "By default, hosts check moving regular AI at intervals of at most {0} s.\nTurning or switching weapons can trigger earlier updates. Vehicles use separate timing.\nGuests use this setting for motion smoothing.";
            currentTranslations["ui.aiSettings.idleStateRecordInterval"] = "Idle sample interval (s)";
            currentTranslations["ui.aiSettings.healthBroadcastInterval"] = "Health interval (s)";
            currentTranslations["ui.aiSettings.section.precision.title"] = "Interpolation & Precision";
            currentTranslations["ui.aiSettings.section.precision.subtitle"] = "Thresholds and velocity smoothing";
            currentTranslations["ui.aiSettings.minPositionDelta"] = "Min Position Delta";
            currentTranslations["ui.aiSettings.minRotationDelta"] = "Min Rotation Delta";
            currentTranslations["ui.aiSettings.velocityLerp"] = "Velocity Lerp";
            currentTranslations["ui.aiSettings.section.snapshot.title"] = "Snapshots & Queues";
            currentTranslations["ui.aiSettings.section.snapshot.subtitle"] = "Guests request snapshots and process queues. The host sets the chunk size.";
            currentTranslations["ui.aiSettings.snapshotRefreshInterval"] = "Snapshot request ({0}–{1} s)";
            currentTranslations["ui.aiSettings.snapshotRefreshInterval.desc"] = "How often the guest requests AI snapshots.\nInitial sync, vehicle refreshes and recovery use separate timers.";
            currentTranslations["ui.aiSettings.snapshotRequestTimeout"] = "Snapshot Request Timeout";
            currentTranslations["ui.aiSettings.snapshotRecoveryCooldown"] = "Snapshot Recovery Cooldown";
            currentTranslations["ui.aiSettings.snapshotChunkSize"] = "Chunk size ({0}–{1} entries)";
            currentTranslations["ui.aiSettings.snapshotChunkSize.desc"] = "Maximum AI entries per snapshot chunk sent by the host.\nSmaller chunks reduce per-frame peaks but increase the chunk count.";
            currentTranslations["ui.aiSettings.maxStoredBuffs"] = "Max Stored Buffs";
            currentTranslations["ui.aiSettings.maxSnapshotAppliesPerFrame"] = "Max Snapshot Applies/Frame";
            currentTranslations["ui.aiSettings.maxStateUpdatesPerFrame"] = "Max State Updates/Frame";
            currentTranslations["ui.aiSettings.maxClientEntryChecksPerFrame"] = "Base checks/frame ({0}–{1})";
            currentTranslations["ui.aiSettings.maxClientEntryChecksPerFrame.desc"] = "Base number of AI activation and sleep checks per guest frame.\nBacklogs can triple this number. Low frame rates reduce it.";
            currentTranslations["ui.aiSettings.maxPendingSnapshotQueue"] = "Snapshot Queue Limit";
            currentTranslations["ui.aiSettings.maxPendingStateQueue"] = "State Queue Limit";
            currentTranslations["ui.aiSettings.snapshotDropResyncThreshold"] = "Snapshot Drop Resync Threshold";
            currentTranslations["ui.aiSettings.stateDropResyncThreshold"] = "State Drop Resync Threshold";
            currentTranslations["ui.aiSettings.section.hostOnly.title"] = "Host Only";
            currentTranslations["ui.aiSettings.section.hostOnly.subtitle"] = "Only the host’s changes take effect";
            currentTranslations["ui.aiSettings.serverControllerRescanInterval"] = "Controller Rescan Interval";
            currentTranslations["ui.aiSettings.serverSnapshotBroadcastInterval"] = "Broadcast ({0}–{1} s)";
            currentTranslations["ui.aiSettings.serverSnapshotBroadcastInterval.desc"] = "How often the host broadcasts AI snapshots.\nIf no chunks are queued, the host checks again after the retry interval.";
            currentTranslations["ui.aiSettings.serverSnapshotRetryInterval"] = "Snapshot Retry Interval";
            currentTranslations["ui.aiSettings.badge.hostOnly"] = "Host Only";
            currentTranslations["ui.aiSettings.badge.hostOnlyShort"] = "Host";

            // Waiting screen
            currentTranslations["ui.waiting.initializing"] = "Initializing...";
            currentTranslations["ui.waiting.syncComplete"] = "Sync complete!";
            currentTranslations["ui.waiting.map"] = "Map: {0}";
            currentTranslations["ui.waiting.time"] = "Time: Day {0} {1:D2}:{2:D2}";
            currentTranslations["ui.waiting.timeUnknown"] = "Time: --:--";
            currentTranslations["ui.waiting.weather"] = "Weather: {0}";
            currentTranslations["ui.waiting.weatherUnknown"] = "Weather: Unknown";
            currentTranslations["ui.waiting.loadingPlayers"] = "Loading player list...";
        }

        /// <summary>
        /// 번역된 문자열 가져오기
        /// </summary>
        /// <param name="key">번역 키</param>
        /// <param name="args">포맷 인자</param>
        /// <returns>번역된 문자열</returns>
        public static string Get(string key, params object[] args)
        {
            if (!isInitialized)
            {
                Initialize();
            }

            if (currentTranslations.TryGetValue(key, out string value))
            {
                if (args != null && args.Length > 0)
                {
                    try
                    {
                        return string.Format(value, args);
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[CoopLocalization] Format error for key '{key}': {e.Message}");
                        return value;
                    }
                }
                return value;
            }

            Debug.LogWarning($"[CoopLocalization] Missing translation for key: {key}");
            return $"[{key}]";
        }

        /// <summary>
        /// 언어 변경
        /// </summary>
        /// <param name="languageCode">언어 코드 (zh-CN, en-US, ko-KR, ja-JP)</param>
        public static void SetLanguage(string languageCode)
        {
            if (currentLanguageCode == languageCode) return;

            currentLanguageCode = languageCode;
            LoadTranslations(languageCode);
            Debug.Log($"[CoopLocalization] Language changed to: {languageCode}");
        }

        /// <summary>
        /// 현재 언어 코드 가져오기
        /// </summary>
        public static string GetCurrentLanguage()
        {
            return currentLanguageCode;
        }
    }
}
