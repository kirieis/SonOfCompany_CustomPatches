using System;
using System.Reflection;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalRPG;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    [HarmonyPatch]
    public static class CombatModeEnhancedPatches
    {
        public static ConfigEntry<bool> CombatModeToggle { get; private set; }
        private static bool _toggledStance = false;

        public static void InitConfig(ConfigFile config)
        {
            CombatModeToggle = config.Bind("CombatMode", "ToggleStance", true, "If true, pressing the stance key toggles Combat Mode on/off instead of holding it.");
        }

        // ---------------------------------------------------------
        // 1. TOGGLE MECHANISM FOR COMBAT MODE STANCE
        // ---------------------------------------------------------
        [HarmonyPatch]
        public static class CombatInput_Update_Patch
        {
            private static bool _cached = false;
            private static Type _stateType;
            private static MethodInfo _ensureReg;
            private static MethodInfo _getState;
            private static FieldInfo _activeField;
            private static MethodInfo _canFightMethod;
            private static ConfigEntry<UnityEngine.InputSystem.Key> _stanceKeyEntry;
            private static MethodInfo _sendStance;
            private static PropertyInfo _readyHitProp;
            private static MethodInfo _tryHit;
            private static FieldInfo _hitCheckedField;
            private static PropertyInfo _inRecoilProp;
            private static FieldInfo _lastPunchField;
            private static ConfigEntry<float> _punchCooldownEntry;
            private static MethodInfo _startPunch;
            private static MethodInfo _playPunch;
            private static MethodInfo _sendPunch;

            private static void EnsureCache()
            {
                if (_cached) return;
                _cached = true;

                Type netType = AccessTools.TypeByName("CombatMode.CombatNet");
                _ensureReg = AccessTools.Method(netType, "EnsureRegistered");
                _sendStance = AccessTools.Method(netType, "SendStance", new Type[] { typeof(PlayerControllerB), typeof(bool) });
                _sendPunch = AccessTools.Method(netType, "SendPunch", new Type[] { typeof(PlayerControllerB) });

                _stateType = AccessTools.TypeByName("CombatMode.CombatState");
                _getState = AccessTools.Method(_stateType, "Get", new Type[] { typeof(PlayerControllerB) });
                _activeField = AccessTools.Field(_stateType, "Active");
                _readyHitProp = AccessTools.Property(_stateType, "ReadyToCheckHit");
                _hitCheckedField = AccessTools.Field(_stateType, "HitChecked");
                _inRecoilProp = AccessTools.Property(_stateType, "InRecoil");
                _startPunch = AccessTools.Method(_stateType, "StartPunch");

                Type inputType = AccessTools.TypeByName("CombatMode.CombatInput");
                _canFightMethod = AccessTools.Method(inputType, "CanFight", new Type[] { typeof(PlayerControllerB) });
                _lastPunchField = AccessTools.Field(inputType, "lastPunch");

                Type pluginType = AccessTools.TypeByName("CombatMode.Plugin");
                FieldInfo stanceKeyField = AccessTools.Field(pluginType, "StanceKey");
                _stanceKeyEntry = stanceKeyField?.GetValue(null) as ConfigEntry<UnityEngine.InputSystem.Key>;
                FieldInfo punchCooldownField = AccessTools.Field(pluginType, "PunchCooldown");
                _punchCooldownEntry = punchCooldownField?.GetValue(null) as ConfigEntry<float>;

                Type hitType = AccessTools.TypeByName("CombatMode.CombatHit");
                _tryHit = AccessTools.Method(hitType, "TryHit", new Type[] { typeof(PlayerControllerB), _stateType });

                Type soundType = AccessTools.TypeByName("CombatMode.CombatSound");
                _playPunch = AccessTools.Method(soundType, "PlayPunch", new Type[] { typeof(PlayerControllerB) });
            }

            [HarmonyTargetMethod]
            private static MethodBase TargetMethod()
            {
                Type t = AccessTools.TypeByName("CombatMode.CombatInput");
                return AccessTools.Method(t, "Update");
            }

            [HarmonyPrefix]
            private static bool Prefix(object __instance)
            {
                if (CombatModeToggle == null || !CombatModeToggle.Value)
                {
                    // Fallback to original hold behavior if toggle is disabled
                    return true;
                }

                try
                {
                    EnsureCache();

                    _ensureReg?.Invoke(null, null);

                    PlayerControllerB localPlayer = GameNetworkManager.Instance?.localPlayerController;
                    if (localPlayer == null) return false;

                    object state = _getState?.Invoke(null, new object[] { localPlayer });
                    if (state == null || _activeField == null) return false;

                    bool currentActive = (bool)_activeField.GetValue(state);
                    bool canFight = (bool)(_canFightMethod?.Invoke(null, new object[] { localPlayer }) ?? false);

                    var keyboard = UnityEngine.InputSystem.Keyboard.current;
                    if (keyboard != null && canFight)
                    {
                        var key = _stanceKeyEntry?.Value ?? UnityEngine.InputSystem.Key.LeftAlt;
                        var keyControl = keyboard[key];
                        if (keyControl != null && keyControl.wasPressedThisFrame)
                        {
                            _toggledStance = !_toggledStance;
                        }
                    }
                    else
                    {
                        _toggledStance = false;
                    }

                    bool desired = _toggledStance && canFight;
                    if (desired && !currentActive)
                    {
                        if (localPlayer.thisController != null && localPlayer.thisController.isGrounded)
                        {
                            _activeField.SetValue(state, true);
                            _sendStance?.Invoke(null, new object[] { localPlayer, true });
                        }
                        else
                        {
                            _toggledStance = false;
                        }
                    }
                    else if (!desired && currentActive)
                    {
                        _activeField.SetValue(state, false);
                        _sendStance?.Invoke(null, new object[] { localPlayer, false });
                    }

                    // Check Hit
                    bool readyHit = (bool)(_readyHitProp?.GetValue(state) ?? false);
                    if (readyHit)
                    {
                        if (localPlayer.isPlayerControlled && !localPlayer.isPlayerDead)
                        {
                            _tryHit?.Invoke(null, new object[] { localPlayer, state });
                        }
                        else
                        {
                            _hitCheckedField?.SetValue(state, true);
                        }
                    }

                    // Check Punch input
                    bool isActiveNow = (bool)_activeField.GetValue(state);
                    bool inRecoil = (bool)(_inRecoilProp?.GetValue(state) ?? false);

                    if (isActiveNow && !inRecoil)
                    {
                        var mouse = UnityEngine.InputSystem.Mouse.current;
                        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                        {
                            float lastPunch = (float)(_lastPunchField?.GetValue(__instance) ?? 0f);
                            float cooldown = _punchCooldownEntry?.Value ?? 0.35f;

                            if (Time.time - lastPunch >= cooldown)
                            {
                                _lastPunchField?.SetValue(__instance, Time.time);
                                _startPunch?.Invoke(state, null);
                                _playPunch?.Invoke(null, new object[] { localPlayer });
                                _sendPunch?.Invoke(null, new object[] { localPlayer });
                            }
                        }
                    }

                    return false; // Skip original Update since toggle logic fully replaced it
                }
                catch (Exception ex)
                {
                    CustomPatchesPlugin.Log.LogWarning($"[CombatModeEnhanced] Error in toggle update patch: {ex}");
                    return true;
                }
            }
        }

        // ---------------------------------------------------------
        // 2. BRAWLER LEVEL 3 SYNERGY: PUNCH DAMAGE += 1
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(EnemyAI), "HitEnemy")]
        [HarmonyPrefix]
        private static void EnemyAI_HitEnemy_BrawlerSynergy(EnemyAI __instance, ref int force, PlayerControllerB playerWhoHit)
        {
            if (playerWhoHit == null || playerWhoHit.currentlyHeldObjectServer != null) return;

            try
            {
                Type stateType = AccessTools.TypeByName("CombatMode.CombatState");
                if (stateType != null)
                {
                    MethodInfo getState = AccessTools.Method(stateType, "Get", new Type[] { typeof(PlayerControllerB) });
                    object state = getState?.Invoke(null, new object[] { playerWhoHit });
                    if (state != null)
                    {
                        FieldInfo activeField = AccessTools.Field(stateType, "Active");
                        bool isActive = (bool)(activeField?.GetValue(state) ?? false);
                        if (isActive)
                        {
                            int brawlerLevel = RpgState.Level(playerWhoHit, UpgradeType.Brawler);
                            if (brawlerLevel >= 3)
                            {
                                force += 1; // +1 extra damage in CombatMode
                                CustomPatchesPlugin.Log.LogInfo($"[CombatModeEnhanced] Brawler Lv3+ synergy applied! Punch force: {force - 1} -> {force} on {__instance.enemyType?.enemyName ?? __instance.name}.");
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[CombatModeEnhanced] Error in Brawler synergy: {ex}");
            }
        }
    }
}
