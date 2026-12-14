using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    [HarmonyPatch]
    public static class LevelLoadingWatchdogPatches
    {
        private static Coroutine watchdogCoroutine = null;
        private static bool _doorsSequenceStartedThisRound = false;
        private static bool _doorsPhysicallyOpenedThisRound = false;
        private static readonly System.Reflection.FieldInfo _fDoorPlayersManager = AccessTools.Field(typeof(HangarShipDoor), "playersManager");
        private static readonly System.Reflection.MethodInfo _miOnShipLandedMiscEvents = AccessTools.Method(typeof(StartOfRound), "OnShipLandedMiscEvents");

        private static IEnumerator EmptyRoutine()
        {
            yield break;
        }

        private static void EnsureTimeOfDayEffectsSafe(StartOfRound round)
        {
            try
            {
                var tod = TimeOfDay.Instance;
                if (tod == null) return;

                int maxIdx = 5;
                if (round != null && round.currentLevel != null && (int)round.currentLevel.currentWeather > maxIdx)
                    maxIdx = (int)round.currentLevel.currentWeather;
                if ((int)tod.currentLevelWeather > maxIdx)
                    maxIdx = (int)tod.currentLevelWeather;

                if (tod.effects == null || tod.effects.Length <= maxIdx)
                {
                    var newArr = new WeatherEffect[maxIdx + 1];
                    if (tod.effects != null)
                        Array.Copy(tod.effects, newArr, tod.effects.Length);
                    tod.effects = newArr;
                }

                for (int i = 0; i < tod.effects.Length; i++)
                {
                    if (tod.effects[i] == null)
                    {
                        tod.effects[i] = new WeatherEffect
                        {
                            name = $"SafePlaceholder_{i}",
                            effectEnabled = false
                        };
                    }
                }
            }
            catch { }
        }

        public static void ForceCompleteShipLandingAndOpenDoors(StartOfRound round, string reason)
        {
            if (round == null) return;
            CustomPatchesPlugin.Log.LogWarning($"[Watchdog] Executing ForceCompleteShipLandingAndOpenDoors ({reason})...");

            try
            {
                round.inShipPhase = false;
                round.beganLoadingNewLevel = false;
                round.shipDoorsEnabled = true;
                round.hangarDoorsClosed = false;
                round.SetPlayerSafeInShip();
            }
            catch { }

            try
            {
                if (round.shipAnimatorObject != null)
                {
                    var shipAnim = round.shipAnimatorObject.gameObject.GetComponent<Animator>();
                    shipAnim?.SetTrigger("OpenShip");
                }
            }
            catch { }

            try
            {
                if (round.securityCameraScreen != null) round.securityCameraScreen.overrideCameraForOtherUse = false;
                if (round.insideCameraScreen != null) round.insideCameraScreen.overrideCameraForOtherUse = false;
                round.SwitchMapMonitorPurpose(false);
            }
            catch { }

            try
            {
                if (HUDManager.Instance != null)
                {
                    HUDManager.Instance.StopShakingCamera();
                    if (HUDManager.Instance.loadingText != null) HUDManager.Instance.loadingText.enabled = false;
                    if (HUDManager.Instance.LoadingScreen != null) HUDManager.Instance.LoadingScreen.SetBool("IsLoading", false);
                }
            }
            catch { }

            // Open BOTH StartOfRound.shipDoorsAnimator and HangarShipDoor directly (bypassing any stale FindObjectOfType cache)
            try
            {
                if (round.shipDoorsAnimator != null)
                {
                    round.shipDoorsAnimator.SetBool("Closed", false);
                }

                var allDoors = Resources.FindObjectsOfTypeAll<HangarShipDoor>();
                if (allDoors != null)
                {
                    foreach (var door in allDoors)
                    {
                        if (door == null || !door.gameObject.scene.isLoaded) continue;
                        _fDoorPlayersManager?.SetValue(door, round);
                        door.SetDoorButtonsEnabled(true);
                        if (door.shipDoorsAnimator != null)
                        {
                            door.shipDoorsAnimator.SetBool("Closed", false);
                        }
                        door.PlayDoorAnimation(false);
                    }
                }
                _doorsPhysicallyOpenedThisRound = true;
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[Watchdog] Door animator open warning: {ex.Message}");
            }

            try
            {
                if (TimeOfDay.Instance != null && round.currentLevel != null && round.currentLevel.planetHasTime)
                {
                    TimeOfDay.Instance.currentDayTimeStarted = true;
                    TimeOfDay.Instance.movingGlobalTimeForward = true;
                }
            }
            catch { }

            try
            {
                if (!round.shipHasLanded)
                {
                    try { _miOnShipLandedMiscEvents?.Invoke(round, null); } catch { }
                    try { round.SetPlayerObjectExtrapolate(false); } catch { }
                    round.shipHasLanded = true;
                }
            }
            catch { }

            try
            {
                var allLevers = Resources.FindObjectsOfTypeAll<StartMatchLever>();
                if (allLevers != null)
                {
                    foreach (var lever in allLevers)
                    {
                        if (lever == null || !lever.gameObject.scene.isLoaded) continue;
                        lever.CancelShakingEffects();
                        lever.hasDisplayedTimeWarning = false;
                        if (lever.triggerScript != null)
                        {
                            lever.triggerScript.animationString = "SA_PushLeverBack";
                            lever.triggerScript.interactable = true;
                        }
                    }
                }
            }
            catch { }
        }

        private static IEnumerator SafeOpeningDoorsWrapper(StartOfRound round, IEnumerator inner)
        {
            if (inner == null)
            {
                ForceCompleteShipLandingAndOpenDoors(round, "null openingDoorsSequence enumerator");
                yield break;
            }

            float elapsed = 0f;
            bool doorsVerifiedAfterDelay = false;

            while (true)
            {
                bool hasNext = false;
                object currentYield = null;
                try
                {
                    EnsureTimeOfDayEffectsSafe(round);
                    hasNext = inner.MoveNext();
                    if (hasNext)
                    {
                        currentYield = inner.Current;
                    }
                }
                catch (Exception ex)
                {
                    CustomPatchesPlugin.Log.LogError($"[Watchdog] Exception inside openingDoorsSequence (rescuing ship doors immediately): {ex}");
                    ForceCompleteShipLandingAndOpenDoors(round, "exception in openingDoorsSequence");
                    yield break;
                }

                if (!hasNext)
                {
                    break;
                }

                elapsed += 0.25f;
                // Vanilla opens shipDoorsAnimator at ~2.05s into openingDoorsSequence.
                // Verify HangarShipDoor animator also receives Closed=false right after ~2.5s without re-calling openingDoorsSequence!
                if (!doorsVerifiedAfterDelay && elapsed >= 1.25f && round != null && round.shipDoorsEnabled)
                {
                    doorsVerifiedAfterDelay = true;
                    try
                    {
                        round.hangarDoorsClosed = false;
                        round.shipDoorsAnimator?.SetBool("Closed", false);
                        var allDoors = Resources.FindObjectsOfTypeAll<HangarShipDoor>();
                        foreach (var door in allDoors)
                        {
                            if (door == null || !door.gameObject.scene.isLoaded) continue;
                            _fDoorPlayersManager?.SetValue(door, round);
                            door.SetDoorButtonsEnabled(true);
                            door.shipDoorsAnimator?.SetBool("Closed", false);
                        }
                        _doorsPhysicallyOpenedThisRound = true;
                    }
                    catch { }
                }

                yield return currentYield;
            }

            // Ensure final state is consistent when coroutine completes normally
            if (round != null && (!_doorsPhysicallyOpenedThisRound || round.hangarDoorsClosed || !round.shipHasLanded))
            {
                ForceCompleteShipLandingAndOpenDoors(round, "post-sequence verification");
            }
            else
            {
                _doorsPhysicallyOpenedThisRound = true;
            }
        }

        [HarmonyPatch(typeof(StartOfRound), "openingDoorsSequence")]
        [HarmonyPrefix]
        private static bool OpeningDoorsSequence_Prefix(StartOfRound __instance, ref IEnumerator __result)
        {
            if (_doorsSequenceStartedThisRound)
            {
                CustomPatchesPlugin.Log.LogInfo("[Watchdog] Blocked duplicate openingDoorsSequence() call.");
                __result = EmptyRoutine();
                return false;
            }
            _doorsSequenceStartedThisRound = true;
            EnsureTimeOfDayEffectsSafe(__instance);
            return true;
        }

        [HarmonyPatch(typeof(StartOfRound), "openingDoorsSequence")]
        [HarmonyPostfix]
        private static void OpeningDoorsSequence_Postfix(StartOfRound __instance, ref IEnumerator __result)
        {
            if (__result == null || __instance == null) return;
            // Do not wrap EmptyRoutine from blocked duplicate calls
            if (__result.GetType().Name.Contains("EmptyRoutine")) return;
            __result = SafeOpeningDoorsWrapper(__instance, __result);
        }

        [HarmonyPatch(typeof(StartOfRound), "ShipLeave")]
        [HarmonyPostfix]
        private static void ShipLeave_Postfix()
        {
            _doorsSequenceStartedThisRound = false;
            _doorsPhysicallyOpenedThisRound = false;
        }

        [HarmonyPatch(typeof(StartOfRound), "Start")]
        [HarmonyPostfix]
        private static void StartOfRound_Start_Postfix()
        {
            watchdogCoroutine = null;
            _doorsSequenceStartedThisRound = false;
            _doorsPhysicallyOpenedThisRound = false;
        }

        [HarmonyPatch(typeof(StartOfRound), "StartGame")]
        [HarmonyPostfix]
        private static void StartGame_Postfix(StartOfRound __instance)
        {
            if (__instance == null) return;
            _doorsSequenceStartedThisRound = false;
            _doorsPhysicallyOpenedThisRound = false;
            if (watchdogCoroutine != null)
            {
                try { __instance.StopCoroutine(watchdogCoroutine); } catch { }
            }
            watchdogCoroutine = __instance.StartCoroutine(LevelLoadWatchdogRoutine(__instance));
            CustomPatchesPlugin.Log.LogInfo("[Watchdog] Level loading watchdog timer started.");
        }

        private static IEnumerator LevelLoadWatchdogRoutine(StartOfRound round)
        {
            float timer = 0f;
            float maxWait = 25f; // Generous timeout so SpawnScrapInLevel never gets cut off
            float postGenStallTimer = 0f;
            float postDoorStartTimer = 0f;

            var fCompleted = AccessTools.Field(typeof(RoundManager), "dungeonCompletedGenerating");
            var fPlayersFinished = AccessTools.Field(typeof(RoundManager), "playersFinishedGeneratingFloor");

            while (timer < maxWait)
            {
                if (round == null) yield break;

                if (round.shipHasLanded && !round.hangarDoorsClosed && _doorsPhysicallyOpenedThisRound)
                {
                    CustomPatchesPlugin.Log.LogInfo("[Watchdog] Ship landed and hangar doors verified open.");
                    yield break;
                }

                if (_doorsSequenceStartedThisRound)
                {
                    postDoorStartTimer += 0.5f;
                    // In vanilla, doors open ~2.05s after openingDoorsSequence begins, and shipHasLanded is set ~20s later.
                    // If 6s have elapsed since openingDoorsSequence started and doors are still closed, force doors open!
                    if (postDoorStartTimer >= 6f && (!_doorsPhysicallyOpenedThisRound || round.hangarDoorsClosed))
                    {
                        CustomPatchesPlugin.Log.LogWarning("[Watchdog] openingDoorsSequence started >6s ago but hangar doors are still closed; forcing doors open.");
                        ForceCompleteShipLandingAndOpenDoors(round, "watchdog >6s door stall");
                        yield break;
                    }
                    if (_doorsPhysicallyOpenedThisRound && !round.hangarDoorsClosed)
                    {
                        CustomPatchesPlugin.Log.LogInfo("[Watchdog] Hangar doors opened normally.");
                        yield break;
                    }
                }
                else
                {
                    var rm = RoundManager.Instance;
                    if (rm != null)
                    {
                        bool dCompleted = false;
                        try { dCompleted = (bool)(fCompleted?.GetValue(rm) ?? false); } catch { }

                        if (dCompleted)
                        {
                            postGenStallTimer += 0.5f;
                            if (rm.IsServer)
                            {
                                var list = fPlayersFinished?.GetValue(rm) as List<ulong>;
                                if (list != null)
                                {
                                    ulong localId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0;
                                    if (!list.Contains(localId))
                                    {
                                        list.Add(localId);
                                    }
                                }
                            }

                            if (postGenStallTimer >= 12f)
                            {
                                CustomPatchesPlugin.Log.LogWarning("[Watchdog] Dungeon generated but ship stalled >12s; triggering early recovery.");
                                break;
                            }
                        }
                    }
                }

                timer += 0.5f;
                yield return new WaitForSeconds(0.5f);
            }

            // If we exceeded timeout and ship is still frozen in atmosphere
            if (!round.shipHasLanded && !_doorsSequenceStartedThisRound)
            {
                CustomPatchesPlugin.Log.LogWarning("[Watchdog] Level load timed out! Forcing dungeon completion and enemy initialization...");
                var rm = RoundManager.Instance;
                if (rm != null)
                {
                    AccessTools.Field(typeof(RoundManager), "dungeonCompletedGenerating")?.SetValue(rm, true);
                    AccessTools.Field(typeof(RoundManager), "dungeonIsGenerating")?.SetValue(rm, false);
                    AccessTools.Field(typeof(RoundManager), "dungeonFinishedGeneratingForAllPlayers")?.SetValue(rm, true);

                    try
                    {
                        var list = AccessTools.Field(typeof(RoundManager), "playersFinishedGeneratingFloor")?.GetValue(rm) as List<ulong>;
                        list?.Clear();
                    }
                    catch { }

                    try
                    {
                        rm.RefreshEnemyVents();
                        rm.RefreshLightsList();
                        AccessTools.Method(typeof(RoundManager), "RefreshEnemiesList")?.Invoke(rm, null);
                        AccessTools.Method(typeof(RoundManager), "ResetEnemySpawningVariables")?.Invoke(rm, null);
                    }
                    catch (Exception ex)
                    {
                        CustomPatchesPlugin.Log.LogError("[Watchdog] Error refreshing enemy vents/lists: " + ex);
                    }

                    try
                    {
                        AccessTools.Method(typeof(RoundManager), "FinishGeneratingNewLevelClientRpc")?.Invoke(rm, null);
                    }
                    catch (Exception ex)
                    {
                        CustomPatchesPlugin.Log.LogError("[Watchdog] FinishGeneratingNewLevelClientRpc exception: " + ex);
                    }

                    // Settle dungeon/vents/enemy/RPC state before opening ship doors
                    yield return new WaitForSeconds(0.5f);
                }

                if (!round.shipHasLanded && !_doorsSequenceStartedThisRound)
                {
                    try
                    {
                        round.StartCoroutine(round.openingDoorsSequence());
                    }
                    catch (Exception ex)
                    {
                        CustomPatchesPlugin.Log.LogError("[Watchdog] Error starting openingDoorsSequence, forcing direct landing: " + ex);
                        ForceCompleteShipLandingAndOpenDoors(round, "timeout fallback");
                    }
                }
            }
            else if (!round.shipHasLanded || round.hangarDoorsClosed || !_doorsPhysicallyOpenedThisRound)
            {
                ForceCompleteShipLandingAndOpenDoors(round, "timeout post-start recovery");
            }
        }

        // Safety fallback: ensure enemy vents and spawning are ALWAYS ready when level finishes
        [HarmonyPatch(typeof(RoundManager), "FinishGeneratingNewLevelClientRpc")]
        [HarmonyPostfix]
        private static void FinishGeneratingNewLevelClientRpc_Postfix(RoundManager __instance)
        {
            if (__instance == null) return;
            try
            {
                if (__instance.IsServer)
                {
                    if (__instance.allEnemyVents == null || __instance.allEnemyVents.Length == 0)
                    {
                        CustomPatchesPlugin.Log.LogInfo("[Watchdog] allEnemyVents was empty, refreshing vents...");
                        __instance.RefreshEnemyVents();
                    }
                    AccessTools.Method(typeof(RoundManager), "RefreshEnemiesList")?.Invoke(__instance, null);
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogError("[Watchdog] FinishGeneratingNewLevelClientRpc_Postfix error: " + ex);
            }
        }

        [HarmonyPatch(typeof(RoundManager), "Update")]
        [HarmonyPrefix]
        private static void RoundManager_Update_Prefix(RoundManager __instance)
        {
            if (__instance == null || !__instance.IsServer) return;

            var timeScript = __instance.timeScript;
            if (timeScript != null && timeScript.currentDayTime > 85f && !__instance.begunSpawningEnemies)
            {
                if (__instance.allEnemyVents == null || __instance.allEnemyVents.Length == 0)
                {
                    __instance.RefreshEnemyVents();
                }
            }
        }

        // Fix scan sometimes not displaying scrap value:
        [HarmonyPatch(typeof(GrabbableObject), "Start")]
        [HarmonyPostfix]
        private static void GrabbableObject_Start_Postfix(GrabbableObject __instance)
        {
            if (__instance == null) return;
            var scanNode = __instance.GetComponentInChildren<ScanNodeProperties>();
            if (scanNode != null && scanNode.nodeType == 2)
            {
                EnsureScanNodePrice(scanNode);
            }
        }

        [HarmonyPatch(typeof(GrabbableObject), "SetScrapValue")]
        [HarmonyPostfix]
        private static void GrabbableObject_SetScrapValue_Postfix(GrabbableObject __instance, int setValueTo)
        {
            if (__instance == null) return;
            var scanNode = __instance.GetComponentInChildren<ScanNodeProperties>();
            if (scanNode != null && scanNode.nodeType == 2)
            {
                scanNode.scrapValue = setValueTo;
                scanNode.subText = $"Value: ${setValueTo}";
            }
        }

        [HarmonyPatch(typeof(HUDManager), "AssignNodeToUIElement")]
        [HarmonyPrefix]
        private static void HUDManager_AssignNodeToUIElement_Prefix(ScanNodeProperties node)
        {
            EnsureScanNodePrice(node);
        }

        private static void EnsureScanNodePrice(ScanNodeProperties node)
        {
            if (node == null || node.nodeType != 2) return;

            var grabbable = node.GetComponentInParent<GrabbableObject>();
            if (grabbable != null)
            {
                int val = grabbable.scrapValue;
                if (val <= 0 && grabbable.itemProperties != null && string.IsNullOrEmpty(node.subText))
                {
                    val = grabbable.itemProperties.minValue;
                }

                if (node.scrapValue != val || string.IsNullOrEmpty(node.subText) || !node.subText.Contains("$"))
                {
                    node.scrapValue = val;
                    node.subText = $"Value: ${val}";
                }
            }
        }
    }
}
