using System;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using PiggyVarietyMod;
using PiggyVarietyMod.Patches;
using SonOfCompany_CustomPatches.Items;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    // ---------------------------------------------------------
    // RUSSIAN ROULETTE & EXECUTION STATE - PER REVOLVER INSTANCE
    // ---------------------------------------------------------
    public class RevolverRouletteState : MonoBehaviour
    {
        public bool isRouletteActive = false;
        public bool hasSpunThisCycle = false;
        public int bulletChamberIndex = 0;   // Single bullet chamber position (0..5)
        public int currentChamberIndex = 0;  // Current hammer position (0..5)
        public bool wasCylinderOpen = false;

        // Execution Revolver State
        public bool isExecutionMode = false;
        public int executionBulletsCount = 0;

        public void ResetRoulette()
        {
            isRouletteActive = false;
            hasSpunThisCycle = false;
            bulletChamberIndex = 0;
            currentChamberIndex = 0;
        }

        public void SpinRoulette()
        {
            bulletChamberIndex = UnityEngine.Random.Range(0, 6);
            currentChamberIndex = 0;
            isRouletteActive = true;
            hasSpunThisCycle = true;
        }
    }

    [HarmonyPatch]
    public static class PiggyPatches
    {
        // Active shot context during ShootGun() so every hit entry point (including the last Execution Bullet
        // and point-blank spherecasts) gets the exact weapon & execution flag.
        private static GrabbableObject _activeShootingGun = null;
        private static bool _activeShotIsExecution = false;
        private static int _activeShotHitCount = 0;

        public static bool IsExecutingInstantKillShot => _activeShotIsExecution;

        public static bool IsBrokenRevolver(GrabbableObject item)
        {
            if (item == null || item.itemProperties == null) return false;
            return item.itemProperties.itemName.Equals("Broken Revolver", StringComparison.OrdinalIgnoreCase);
        }

        public static RevolverRouletteState GetRouletteState(RevolverItem revolver)
        {
            if (revolver == null) return null;
            var state = revolver.GetComponent<RevolverRouletteState>();
            if (state == null)
            {
                state = revolver.gameObject.AddComponent<RevolverRouletteState>();
            }
            return state;
        }

        public static bool IsExecutionBullet(GrabbableObject item)
        {
            if (item == null) return false;
            if (item.itemProperties != null && !string.IsNullOrEmpty(item.itemProperties.itemName))
            {
                if (item.itemProperties.itemName.Equals("Execution Bullet", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            if (item.GetComponent<ExecutionBulletTag>() != null)
                return true;
            return false;
        }

        private static FieldInfo _ammosLoadedField = null;
        private static FieldInfo GetAmmosLoadedField()
        {
            if (_ammosLoadedField == null)
                _ammosLoadedField = AccessTools.Field(typeof(RevolverItem), "ammosLoaded");
            return _ammosLoadedField;
        }

        public static int GetAmmosLoaded(RevolverItem r)
        {
            var f = GetAmmosLoadedField();
            return f != null ? (int)f.GetValue(r) : 6;
        }

        public static void SetAmmosLoaded(RevolverItem r, int value)
        {
            GetAmmosLoadedField()?.SetValue(r, value);
        }

        private static bool _origAnimFieldChecked = false;
        private static FieldInfo _origAnimField = null;
        private static FieldInfo GetOrigAnimField()
        {
            if (!_origAnimFieldChecked)
            {
                _origAnimFieldChecked = true;
                Type t = AccessTools.TypeByName("PiggyVarietyMod.Patches.PlayerControllerBPatch");
                if (t != null)
                    _origAnimField = AccessTools.Field(t, "originalPlayerAnimator");
            }
            return _origAnimField;
        }

        private static RuntimeAnimatorController GetOriginalPlayerAnimator()
        {
            return GetOrigAnimField()?.GetValue(null) as RuntimeAnimatorController;
        }

        public static string GetRifleReloadKeyDisplay()
        {
            try
            {
                var inputActions = AccessTools.Field(typeof(PiggyVarietyMod.Plugin), "InputActionInstance")?.GetValue(null) as PVInputActions;
                if (inputActions != null && inputActions.RifleReloadKey != null)
                {
                    string key = UnityEngine.InputSystem.InputActionRebindingExtensions.GetBindingDisplayString(inputActions.RifleReloadKey, (UnityEngine.InputSystem.InputBinding.DisplayStringOptions)0, null);
                    return key?.Replace(" | ", "") ?? "R";
                }
            }
            catch { }
            return "R";
        }

        private static void SyncPiggyBaseDamageFields()
        {
            try
            {
                PiggyVarietyMod.Plugin.rifleMonsterDamage = CustomPatchesPlugin.RifleHitDamage.Value;
                PiggyVarietyMod.Plugin.revolverMaxMonsterDamage = CustomPatchesPlugin.RevolverHitDamage.Value;
            }
            catch { }
        }

        // ---------------------------------------------------------
        // 1. REVOLVER [E] / [Q] INTERACTION HOOK
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(RevolverItem), "ItemInteractLeftRight")]
        [HarmonyPrefix]
        private static bool RevolverItem_ItemInteractLeftRight_Prefix(RevolverItem __instance, bool right)
        {
            if (__instance == null) return true;
            if (IsBrokenRevolver(__instance)) return false;
            var state = GetRouletteState(__instance);

            if (!right)
            {
                if (state != null)
                {
                    state.ResetRoulette();
                }
                return true;
            }

            bool isCylinderOpen = false;
            if (__instance.gunAnimator != null)
            {
                isCylinderOpen = __instance.gunAnimator.GetBool("Reloading");
            }

            if (!isCylinderOpen && !__instance.isCylinderMoving)
            {
                return false;
            }

            return true;
        }

        // ---------------------------------------------------------
        // EXECUTION BULLET RELOAD FILTER
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(RevolverItem), "FindAmmoInInventory")]
        [HarmonyPrefix]
        private static bool RevolverItem_FindAmmoInInventory_Prefix(RevolverItem __instance, ref int __result)
        {
            if (__instance == null || __instance.playerHeldBy == null) return true;
            if (IsBrokenRevolver(__instance))
            {
                __result = -1;
                return false;
            }
            var state = GetRouletteState(__instance);
            if (state == null) return true;

            var slots = __instance.playerHeldBy.ItemSlots;
            if (slots == null) return true;

            if (state.isExecutionMode)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    var item = slots[i];
                    if (item != null && IsExecutionBullet(item))
                    {
                        __result = i;
                        return false;
                    }
                }

                __result = -1;
                return false;
            }

            return true;
        }

        [HarmonyPatch(typeof(RevolverItem), "ReloadedGun")]
        [HarmonyPrefix]
        private static void RevolverItem_ReloadedGun_Prefix(RevolverItem __instance, out bool __state)
        {
            __state = false;
            if (__instance == null || __instance.playerHeldBy == null) return;

            FieldInfo slotField = AccessTools.Field(typeof(RevolverItem), "ammoSlotToUse");
            int slot = slotField != null ? (int)slotField.GetValue(__instance) : -1;
            if (slot >= 0 && slot < __instance.playerHeldBy.ItemSlots.Length)
            {
                var ammoItem = __instance.playerHeldBy.ItemSlots[slot];
                if (IsExecutionBullet(ammoItem))
                {
                    __state = true;
                }
            }
        }

        [HarmonyPatch(typeof(RevolverItem), "ReloadedGun")]
        [HarmonyPostfix]
        private static void RevolverItem_ReloadedGun_Postfix(RevolverItem __instance, bool __result, bool __state)
        {
            if (!__result || !__state || __instance == null) return;
            var state = GetRouletteState(__instance);
            if (state == null) return;

            state.isExecutionMode = true;
            state.executionBulletsCount++;
            state.ResetRoulette();
            CustomPatchesPlugin.Log.LogInfo($"[Execution Revolver] Loaded Execution Bullet! Total loaded: {state.executionBulletsCount}. Status changed to Execution Revolver.");
        }

        [HarmonyPatch(typeof(RevolverItem), "ItemActivate")]
        [HarmonyPrefix]
        private static bool RevolverItem_ItemActivate_Prefix(RevolverItem __instance)
        {
            if (IsBrokenRevolver(__instance)) return false;
            return true;
        }

        // ---------------------------------------------------------
        // RUSSIAN ROULETTE & EXECUTION REVOLVER SHOOTING
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(RevolverItem), "ShootGun")]
        [HarmonyPrefix]
        private static bool ShootGun_Prefix(RevolverItem __instance, out bool __state)
        {
            __state = false;
            SyncPiggyBaseDamageFields();

            if (__instance == null) return true;
            if (IsBrokenRevolver(__instance)) return false;

            int ammo = GetAmmosLoaded(__instance);
            if (ammo <= 0 || __instance.isCylinderMoving)
                return true;

            var state = GetRouletteState(__instance);
            if (state == null)
            {
                _activeShootingGun = __instance;
                _activeShotIsExecution = false;
                _activeShotHitCount = 0;
                __state = true;
                return true;
            }

            if (state.isExecutionMode)
            {
                // Keep _activeShotIsExecution = true throughout ShootGun so even the final Execution Bullet triggers instant kill!
                _activeShootingGun = __instance;
                _activeShotIsExecution = true;
                _activeShotHitCount = 0;
                __state = true;

                state.executionBulletsCount--;
                CustomPatchesPlugin.Log.LogInfo($"[Execution Revolver] Fired Execution Bullet! Remaining in gun: {state.executionBulletsCount}.");

                if (state.executionBulletsCount <= 0 || ammo <= 1)
                {
                    state.isExecutionMode = false;
                    state.executionBulletsCount = 0;
                    CustomPatchesPlugin.Log.LogInfo("[Execution Revolver] No Execution Bullets remaining in gun. Reverted to normal Revolver.");
                }
                return true;
            }

            if (state.isRouletteActive)
            {
                if (state.currentChamberIndex == state.bulletChamberIndex)
                {
                    CustomPatchesPlugin.Log.LogInfo($"[Roulette] BANG! Chamber {state.currentChamberIndex} hit bullet! Firing.");
                    state.isRouletteActive = false;
                    _activeShootingGun = __instance;
                    _activeShotIsExecution = false;
                    _activeShotHitCount = 0;
                    __state = true;
                    return true;
                }
                else
                {
                    CustomPatchesPlugin.Log.LogInfo($"[Roulette] CLICK! Chamber {state.currentChamberIndex} was empty. Advancing chamber.");
                    state.currentChamberIndex = (state.currentChamberIndex + 1) % 6;

                    AudioClip drySFX = AccessTools.Field(typeof(RevolverItem), "revolverDryFire")?.GetValue(__instance) as AudioClip
                                    ?? AccessTools.Field(typeof(RevolverItem), "noAmmoSFX")?.GetValue(__instance) as AudioClip;
                    if (__instance.gunAudio != null)
                    {
                        if (drySFX != null)
                            __instance.gunAudio.PlayOneShot(drySFX);
                        else
                            __instance.gunAudio.Play();
                    }

                    return false;
                }
            }

            _activeShootingGun = __instance;
            _activeShotIsExecution = false;
            _activeShotHitCount = 0;
            __state = true;
            return true;
        }

        [HarmonyPatch(typeof(RevolverItem), "ShootGun")]
        [HarmonyPostfix]
        private static void ShootGun_Postfix(RevolverItem __instance, bool __state)
        {
            try
            {
                // Fix point-blank whiff when SphereCast starts inside an enemy collider (distance == 0f in PiggyVarietyMod)
                if (__state && _activeShotHitCount == 0 && __instance != null)
                {
                    TryApplyPointBlankFallback(__instance.playerHeldBy,
                        _activeShotIsExecution ? 999999 : CustomPatchesPlugin.RevolverHitDamage.Value);
                }
            }
            catch { }
            finally
            {
                _activeShootingGun = null;
                _activeShotIsExecution = false;
                _activeShotHitCount = 0;
            }
        }

        [HarmonyPatch(typeof(M4Item), "ShootGun")]
        [HarmonyPrefix]
        private static void M4Item_ShootGun_Prefix(M4Item __instance)
        {
            SyncPiggyBaseDamageFields();
            _activeShootingGun = __instance;
            _activeShotIsExecution = false;
            _activeShotHitCount = 0;
        }

        [HarmonyPatch(typeof(M4Item), "ShootGun")]
        [HarmonyPostfix]
        private static void M4Item_ShootGun_Postfix(M4Item __instance)
        {
            try
            {
                if (_activeShotHitCount == 0 && __instance != null)
                {
                    TryApplyPointBlankFallback(__instance.playerHeldBy, CustomPatchesPlugin.RifleHitDamage.Value);
                }
            }
            catch { }
            finally
            {
                _activeShootingGun = null;
                _activeShotIsExecution = false;
                _activeShotHitCount = 0;
            }
        }

        private static void TryApplyPointBlankFallback(PlayerControllerB shooter, int damage)
        {
            if (shooter == null || StartOfRound.Instance == null || shooter != StartOfRound.Instance.localPlayerController)
                return;
            if (shooter.gameplayCamera == null)
                return;

            Vector3 camPos = shooter.gameplayCamera.transform.position;
            Vector3 forward = shooter.gameplayCamera.transform.forward;
            Collider[] cols = Physics.OverlapSphere(camPos + forward * 0.4f, 0.45f, 524288, QueryTriggerInteraction.Collide);
            if (cols == null || cols.Length == 0) return;

            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null) continue;
                var detect = cols[i].GetComponent<EnemyAICollisionDetect>();
                if (detect == null || detect.mainScript == null) continue;
                if (detect.mainScript.isEnemyDead && !_activeShotIsExecution) continue;

                if (cols[i].TryGetComponent<IHittable>(out var hittable))
                {
                    hittable.Hit(damage, forward, shooter, true, -1);
                    break;
                }
            }
        }

        // ---------------------------------------------------------
        // REVOLVER UPDATE - ROULETTE [R] KEY & EXECUTION TOOLTIPS
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(RevolverItem), "Update")]
        [HarmonyPostfix]
        private static void RevolverItem_Update_Postfix(RevolverItem __instance)
        {
            if (__instance == null || !__instance.isHeld || __instance.playerHeldBy == null)
                return;

            if (StartOfRound.Instance != null && __instance.playerHeldBy != StartOfRound.Instance.localPlayerController)
                return;

            if (IsBrokenRevolver(__instance))
                return;

            var state = GetRouletteState(__instance);
            if (state == null) return;

            bool isCylinderOpen = false;
            if (__instance.gunAnimator != null)
            {
                isCylinderOpen = __instance.gunAnimator.GetBool("Reloading");
            }

            if (isCylinderOpen && !state.wasCylinderOpen)
            {
                state.ResetRoulette();
            }
            if (!isCylinderOpen && state.wasCylinderOpen)
            {
                state.hasSpunThisCycle = false;
            }
            state.wasCylinderOpen = isCylinderOpen;

            int ammo = GetAmmosLoaded(__instance);

            if (!isCylinderOpen && !__instance.isCylinderMoving)
            {
                if (!state.isExecutionMode && ammo == 1 && !state.hasSpunThisCycle)
                {
                    // Use Unity InputSystem Keyboard.current so we never trigger InvalidOperationException on active InputSystem!
                    bool rPressed = UnityEngine.InputSystem.Keyboard.current != null &&
                                    UnityEngine.InputSystem.Keyboard.current.rKey.wasPressedThisFrame;
                    if (rPressed)
                    {
                        state.SpinRoulette();
                        RouletteAudioManager.PlaySpin(__instance.gunAudio);
                        CustomPatchesPlugin.Log.LogInfo($"[Roulette] Cylinder spun on R key! Single bullet randomized to chamber {state.bulletChamberIndex}.");
                    }
                }
            }

            if (state.isExecutionMode && HUDManager.Instance != null && HUDManager.Instance.controlTipLines != null)
            {
                HUDManager.Instance.ChangeControlTip(0, $"Shoot : [LMB] [Execution Revolver: {state.executionBulletsCount}]");
            }
        }

        // ---------------------------------------------------------
        // 2. PIGGY RIFLE (M4) - EXACT AMMO DISPLAY ON [Q] INSPECT
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(M4Item), "SetAmmoControlTip")]
        [HarmonyPrefix]
        private static bool M4Item_SetAmmoControlTip_Prefix(M4Item __instance, bool isChecking)
        {
            if (__instance == null || !__instance.IsOwner) return true;

            string text = isChecking ? $"Check ammo : [Q] [{__instance.ammosLoaded}/30]" : "Check ammo : [Q] [??]";
            HUDManager.Instance?.ChangeControlTip(3, text);

            string reloadKey = GetRifleReloadKeyDisplay();
            HUDManager.Instance?.ChangeControlTip(2, $"Reload : [{reloadKey}]");

            return false;
        }

        [HarmonyPatch(typeof(M4Item), "KR_SetAmmoControlTip")]
        [HarmonyPrefix]
        private static bool M4Item_KR_SetAmmoControlTip_Prefix(M4Item __instance, bool isChecking)
        {
            if (__instance == null || !__instance.IsOwner) return true;

            string text = isChecking ? $"Check ammo : [Q] [{__instance.ammosLoaded}/30]" : "Check ammo : [Q] [??]";
            HUDManager.Instance?.ChangeControlTip(3, text);

            string reloadKey = GetRifleReloadKeyDisplay();
            HUDManager.Instance?.ChangeControlTip(2, $"Reload : [{reloadKey}]");

            return false;
        }

        public static float GetMarksmanFactor(PlayerControllerB player)
        {
            if (player == null) return 1.0f;
            try
            {
                int level = LethalRPG.RpgState.Level(player, LethalRPG.UpgradeType.Marksman);
                if (level <= 0) return 1.0f;
                float reduction = Mathf.Min(0.7f, level * 0.15f);
                return 1.0f - reduction;
            }
            catch { return 1.0f; }
        }

        // ---------------------------------------------------------
        // 3. MARKSMAN UPGRADE APPLIED TO REVOLVER & M4
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(RevolverItem), "ReloadGunAnimation")]
        [HarmonyPrefix]
        private static bool RevolverItem_ReloadGunAnimation_Prefix(RevolverItem __instance)
        {
            if (__instance != null && IsBrokenRevolver(__instance))
                return false;

            if (__instance != null && __instance.playerHeldBy != null)
            {
                try
                {
                    float factor = GetMarksmanFactor(__instance.playerHeldBy);
                    if (factor > 0.05f && factor < 0.999f)
                        PiggyVarietyMod.Plugin.revolverReloadSpeed = 1.0f / factor;
                    else
                        PiggyVarietyMod.Plugin.revolverReloadSpeed = 1.0f;
                }
                catch { }
            }
            return true;
        }

        [HarmonyPatch(typeof(M4Item), "ReloadGunAnimation")]
        [HarmonyPrefix]
        private static void M4Item_ReloadGunAnimation_Prefix(M4Item __instance)
        {
            if (__instance != null && __instance.playerHeldBy != null)
            {
                try
                {
                    float factor = GetMarksmanFactor(__instance.playerHeldBy);
                    if (factor > 0.05f && factor < 0.999f)
                        PiggyVarietyMod.Plugin.rifleReloadSpeed = 1.0f / factor;
                    else
                        PiggyVarietyMod.Plugin.rifleReloadSpeed = 1.0f;
                }
                catch { }
            }
        }

        // ---------------------------------------------------------
        // 4. DISTANCE-INDEPENDENT WEAPON DAMAGE & EXECUTION INSTANT KILL
        // ---------------------------------------------------------
        // IMPORTANT: EnemyAI.HitEnemy is virtual and overridden by almost every monster subclass
        // (each subtracting enemyHP -= force from its own by-value parameter!).
        // Therefore we MUST intercept at the non-virtual entry points EnemyAICollisionDetect.Hit AND
        // EnemyAI.HitEnemyOnLocalClient (before HitEnemyServerRpc / virtual dispatch) in addition to EnemyAI.HitEnemy!

        private static GrabbableObject ResolveHeldWeapon(PlayerControllerB player)
        {
            if (_activeShootingGun != null)
                return _activeShootingGun;

            if (player == null) return null;
            if (player.currentlyHeldObjectServer != null)
                return player.currentlyHeldObjectServer;

            if (player.ItemSlots != null && player.currentItemSlot >= 0 && player.currentItemSlot < player.ItemSlots.Length)
                return player.ItemSlots[player.currentItemSlot];

            return null;
        }

        private static void ExecuteMonsterInstantKill(EnemyAI enemy)
        {
            if (enemy == null) return;
            CustomPatchesPlugin.Log.LogInfo($"[Execution Revolver] INSTANT DEATH executed on {enemy.enemyType?.enemyName ?? enemy.name}!");
            enemy.enemyHP = 0;
            enemy.isEnemyDead = true;
            try { enemy.KillEnemyOnOwnerClient(false); } catch { }
            try { enemy.KillEnemyServerRpc(false); } catch { }
            try { enemy.KillEnemy(false); } catch { }
        }

        private static bool TryOverrideWeaponForce(PlayerControllerB playerWhoHit, EnemyAI targetEnemy, ref int force)
        {
            GrabbableObject held = ResolveHeldWeapon(playerWhoHit);
            if (held == null) return false;

            if (held is RevolverItem revolver && !IsBrokenRevolver(revolver))
            {
                var state = GetRouletteState(revolver);
                if (_activeShotIsExecution || (state != null && state.isExecutionMode))
                {
                    force = 999999;
                    ExecuteMonsterInstantKill(targetEnemy);
                    return true;
                }

                force = CustomPatchesPlugin.RevolverHitDamage.Value; // Always 5 regardless of distance
                return true;
            }

            if (held is M4Item || held.GetType().Name == "M4Item")
            {
                force = CustomPatchesPlugin.RifleHitDamage.Value; // Always 2 regardless of distance
                return true;
            }

            return false;
        }

        /// <summary>
        /// Safely applies explicit interface patches (such as EnemyAICollisionDetect.IHittable.Hit)
        /// that cannot be resolved via simple string method name attributes.
        /// </summary>
        public static void ApplyManualWeaponPatches(Harmony harmony)
        {
            if (harmony == null) return;
            try
            {
                var hitMethod = AccessTools.Method(typeof(EnemyAICollisionDetect), "IHittable.Hit")
                    ?? typeof(EnemyAICollisionDetect).GetMethod("IHittable.Hit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                if (hitMethod != null)
                {
                    var prefix = AccessTools.Method(typeof(PiggyPatches), nameof(EnemyAICollisionDetect_Hit_Prefix));
                    harmony.Patch(hitMethod, prefix: new HarmonyMethod(prefix, Priority.First));
                    CustomPatchesPlugin.Log.LogInfo("[PiggyPatches] Patched EnemyAICollisionDetect.IHittable.Hit for distance-independent damage.");
                }
                else
                {
                    CustomPatchesPlugin.Log.LogWarning("[PiggyPatches] Could not locate EnemyAICollisionDetect.IHittable.Hit.");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[PiggyPatches] Error patching EnemyAICollisionDetect.IHittable.Hit: {ex.Message}");
            }
        }

        private static void EnemyAICollisionDetect_Hit_Prefix(EnemyAICollisionDetect __instance, ref int force, PlayerControllerB playerWhoHit)
        {
            if (_activeShootingGun != null)
            {
                _activeShotHitCount++;
            }
            TryOverrideWeaponForce(playerWhoHit, __instance != null ? __instance.mainScript : null, ref force);
        }

        [HarmonyPatch(typeof(EnemyAI), "HitEnemyOnLocalClient")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void EnemyAI_HitEnemyOnLocalClient_Prefix(EnemyAI __instance, ref int force, PlayerControllerB playerWhoHit)
        {
            if (_activeShootingGun != null && _activeShotHitCount == 0)
            {
                _activeShotHitCount++;
            }
            TryOverrideWeaponForce(playerWhoHit, __instance, ref force);
        }

        [HarmonyPatch(typeof(EnemyAI), "HitEnemy")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void EnemyAI_HitEnemy_Weapons(EnemyAI __instance, ref int force, PlayerControllerB playerWhoHit)
        {
            if (__instance == null) return;
            TryOverrideWeaponForce(playerWhoHit, __instance, ref force);
        }

        [HarmonyPatch(typeof(PlayerControllerB), "DamagePlayer")]
        [HarmonyPrefix]
        private static void PlayerControllerB_DamagePlayer_Weapons(PlayerControllerB __instance, ref int damageNumber, CauseOfDeath causeOfDeath)
        {
            if (causeOfDeath == (CauseOfDeath)7) // Gun shot
            {
                GrabbableObject gun = _activeShootingGun;
                if (gun == null && StartOfRound.Instance?.allPlayerScripts != null)
                {
                    PlayerControllerB shooter = Array.Find(StartOfRound.Instance.allPlayerScripts,
                        p => p != null && !p.isPlayerDead && (p.currentlyHeldObjectServer is RevolverItem || p.currentlyHeldObjectServer?.GetType().Name == "M4Item"));
                    gun = shooter?.currentlyHeldObjectServer;
                }

                if (gun != null)
                {
                    if (gun is RevolverItem)
                    {
                        damageNumber = 90; // Flat 90 HP damage
                    }
                    else if (gun is M4Item || gun.GetType().Name == "M4Item")
                    {
                        damageNumber = 30; // Flat 30 HP damage
                    }
                }
            }
        }

        // ---------------------------------------------------------
        // 5. ANIMATION RESTORATION ON POCKET / DISCARD
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(GrabbableObject), "PocketItem")]
        [HarmonyPostfix]
        private static void GrabbableObject_PocketItem_Postfix(GrabbableObject __instance)
        {
            if (__instance is RevolverItem || __instance.GetType().Name == "M4Item")
            {
                RestorePlayerAnimator(__instance.playerHeldBy);
            }
        }

        [HarmonyPatch(typeof(GrabbableObject), "DiscardItem")]
        [HarmonyPostfix]
        private static void GrabbableObject_DiscardItem_Postfix(GrabbableObject __instance)
        {
            if (__instance is RevolverItem || __instance.GetType().Name == "M4Item")
            {
                PlayerControllerB prev = AccessTools.Field(typeof(GrabbableObject), "previousPlayerHeldBy")?.GetValue(__instance) as PlayerControllerB;
                RestorePlayerAnimator(__instance.playerHeldBy ?? prev);
            }
        }

        public static void RestorePlayerAnimator(PlayerControllerB player)
        {
            if (player == null || player.playerBodyAnimator == null)
                return;

            RuntimeAnimatorController target = null;
            if (StartOfRound.Instance != null)
            {
                target = (player == StartOfRound.Instance.localPlayerController)
                    ? StartOfRound.Instance.localClientAnimatorController
                    : StartOfRound.Instance.otherClientsAnimatorController;
            }
            if (target == null)
            {
                target = GetOriginalPlayerAnimator();
            }
            if (target != null && player.playerBodyAnimator.runtimeAnimatorController != target)
            {
                player.playerBodyAnimator.runtimeAnimatorController = target;
            }
        }
    }
}
