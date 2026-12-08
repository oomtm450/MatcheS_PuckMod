using HarmonyLib;
using oomtm450PuckMod_MatcheS.Configs;
using oomtm450PuckMod_MatcheS.SystemFunc;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace oomtm450PuckMod_MatcheS {
    /// <summary>
    /// Class containing the main code for the MatcheS patch.
    /// </summary>
    public class MatcheS : IPuckPlugin {
        #region Fields
        /// <summary>
        /// Harmony, harmony instance to patch the Puck's code.
        /// </summary>
        private static readonly Harmony _harmony = new Harmony(Constants.MOD_NAME);

        /// <summary>
        /// Bool, true if the mod has been patched in.
        /// </summary>
        private static bool _harmonyPatched = false;

        /// <summary>
        /// LockDictionary of string and ChatMsg, dictionnary of the last message of every player in the current session.
        /// </summary>
        private static readonly LockDictionary<string, ChatMsg> _lastMessages = new LockDictionary<string, ChatMsg>();

        /// <summary>
        /// String, steamId of the client using the mod (to not remove spammed messages of client player).
        /// </summary>
        private static string _localPlayerSteamId = "";
        #endregion

        #region Properties
        /// <summary>
        /// ClientConfig, config set by the client.
        /// </summary>
        internal static Configs.ClientConfig ClientConfig { get; set; } = new Configs.ClientConfig();
        #endregion

        /// <summary>
        /// Class that patches the AddChatMessage function from ChatManager.
        /// Skipping the original function keeps the message out of the ChatRegistry and prevents the ChatMessageAdded event,
        /// so a blocked message is not shown by UIChat and does not play the chat notification sound.
        /// </summary>
        [HarmonyPatch(typeof(ChatManager), nameof(ChatManager.AddChatMessage))]
        public class ChatManager_AddChatMessage_Patch {
            [HarmonyPrefix]
            [HarmonyPriority(Priority.VeryHigh)]
            public static bool Prefix(ChatMessage chatMessage) {
                try {
                    if (chatMessage == null || !chatMessage.SteamID.HasValue)
                        return true;

                    string chatMessageSteamId = chatMessage.SteamID.Value.ToString();
                    if (string.IsNullOrEmpty(chatMessageSteamId))
                        return true;

                    if (string.IsNullOrEmpty(_localPlayerSteamId)) {
                        Player localPlayer = PlayerRegistry.LocalPlayer;
                        if (localPlayer != null)
                            _localPlayerSteamId = localPlayer.SteamId;

                        if (string.IsNullOrEmpty(_localPlayerSteamId))
                            return true;
                    }

                    if (chatMessageSteamId == _localPlayerSteamId)
                        return true;

                    string chatMessageContent = chatMessage.Content.ToString();

                    if (!_lastMessages.TryGetValue(chatMessageSteamId, out var lastChatMessage)) {
                        _lastMessages.Add(chatMessageSteamId, new ChatMsg(chatMessageContent, chatMessage.IsTeamChat));
                        return true;
                    }

                    if (chatMessage.IsTeamChat == lastChatMessage.IsTeamChat &&
                        chatMessageContent == lastChatMessage.Message &&
                        (DateTime.UtcNow - lastChatMessage.DateTime).TotalMilliseconds < ClientConfig.SpamMillisecondsThreshold) {
                        return false;
                    }

                    _lastMessages.AddOrUpdate(chatMessageSteamId, new ChatMsg(chatMessageContent, chatMessage.IsTeamChat));
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(ChatManager_AddChatMessage_Patch)} Prefix().\n{ex}", ClientConfig);
                }

                return true;
            }
        }

        /// <summary>
        /// Method called when the GameStateChanged event is triggered.
        /// Clears the last messages when a new game is about to start.
        /// </summary>
        /// <param name="message">GameStateChanged, old and new game state.</param>
        private static void OnGameStateChanged(GameStateChanged message) {
            try {
                if (message.OldGameState.Phase == message.NewGameState.Phase)
                    return;

                if (message.NewGameState.Phase != GamePhase.PreGame)
                    return;

                _lastMessages.Clear();
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(OnGameStateChanged)}.\n{ex}", ClientConfig);
            }
        }

        /// <summary>
        /// Method that launches when the mod is being enabled.
        /// </summary>
        /// <returns>Bool, true if the mod successfully enabled.</returns>
        public bool OnEnable() {
            try {
                Logging.Log($"Enabling...", ClientConfig, true);

                _harmony.PatchAll();
                EventManager.Subscribe<GameStateChanged>(OnGameStateChanged);

                Logging.Log($"Enabled.", ClientConfig, true);

                Logging.Log("Setting client sided config.", ClientConfig, true);
                ClientConfig = ClientConfig.ReadConfig();

                _harmonyPatched = true;
                return true;
            }
            catch (Exception ex) {
                Logging.LogError($"Failed to enable.\n{ex}", new Configs.ClientConfig());
                return false;
            }
        }

        /// <summary>
        /// Method that launches when the mod is being disabled.
        /// </summary>
        /// <returns>Bool, true if the mod successfully disabled.</returns>
        public bool OnDisable() {
            try {
                if (!_harmonyPatched)
                    return true;

                Logging.Log($"Disabling...", ClientConfig, true);

                EventManager.Unsubscribe<GameStateChanged>(OnGameStateChanged);
                _harmony.UnpatchSelf();

                Logging.Log($"Disabled.", ClientConfig, true);

                _harmonyPatched = false;
                return true;
            }
            catch (Exception ex) {
                Logging.LogError($"Failed to disable.\n{ex}", new Configs.ClientConfig());
                return false;
            }
        }
    }

    internal class ChatMsg {
        internal string Message { get; set; } = "";

        internal DateTime DateTime { get; set; } = DateTime.UtcNow;

        internal bool IsTeamChat { get; set; } = false;

        internal ChatMsg(string message, bool isTeamChat) {
            Message = message;
            IsTeamChat = isTeamChat;
        }
    }
}
