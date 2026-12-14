using System;
using HarmonyLib;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    [HarmonyPatch]
    public static class EnemyScalingPatches
    {
        private static int _lastAppliedScrapBoost = 0;
        private static bool _savedScrapValueValid = false;
        private static float _savedScrapValueMultiplier = 0.4f;

        // ---------------------------------------------------------
        // 1. SPORE LIZARD HP = 30 & MONSTER HP += 1 PER 3 QUOTAS
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(EnemyAI), "Start")]
        [HarmonyPostfix]
        private static void EnemyAI_Start_Scaling(EnemyAI __instance)
        {
            if (__instance == null) return;

            try
            {
                int quotaHPScaling = 0;
                if (TimeOfDay.Instance != null && TimeOfDay.Instance.timesFulfilledQuota > 0)
                {
                    quotaHPScaling = TimeOfDay.Instance.timesFulfilledQuota / 3;
                }

                // Spore Lizard (PufferAI) uses a custom base HP of 30 hits plus quota scaling
                if (__instance is PufferAI || __instance.GetType().Name == "PufferAI")
                {
                    __instance.enemyHP = 30 + quotaHPScaling;
                    CustomPatchesPlugin.Log.LogInfo($"[EnemyScaling] Spore Lizard spawned with {__instance.enemyHP} HP (base 30 + quota scaling {quotaHPScaling}).");
                    return;
                }

                // Every other monster gains +1 base HP per 3 fulfilled quotas
                if (quotaHPScaling > 0)
                {
                    int oldHP = __instance.enemyHP;
                    __instance.enemyHP += quotaHPScaling;
                    CustomPatchesPlugin.Log.LogInfo($"[EnemyScaling] Scaled {__instance.enemyType?.enemyName ?? __instance.name} HP: {oldHP} -> {__instance.enemyHP} (+{quotaHPScaling} from {TimeOfDay.Instance.timesFulfilledQuota} quotas).");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[EnemyScaling] Error in EnemyAI_Start_Scaling: {ex}");
            }
        }

        // ---------------------------------------------------------
        // 2. SCRAP MIN & MAX += 2 PER 4 QUOTAS & VALUE x1.15 BASE + x1.15 PER 2 QUOTAS
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(RoundManager), "SpawnScrapInLevel")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        private static void SpawnScrapInLevel_QuotaScaling_Prefix(RoundManager __instance)
        {
            _lastAppliedScrapBoost = 0;
            _savedScrapValueValid = false;
            if (__instance == null || __instance.currentLevel == null) return;

            try
            {
                int fulfilledQuotas = TimeOfDay.Instance != null ? TimeOfDay.Instance.timesFulfilledQuota : 0;

                if (fulfilledQuotas >= 4)
                {
                    int cycles = fulfilledQuotas / 4;
                    _lastAppliedScrapBoost = cycles * 2;

                    if (_lastAppliedScrapBoost > 0)
                    {
                        __instance.currentLevel.minScrap += _lastAppliedScrapBoost;
                        __instance.currentLevel.maxScrap += _lastAppliedScrapBoost;
                        CustomPatchesPlugin.Log.LogInfo($"[EnemyScaling] Moon {__instance.currentLevel.PlanetName} min/max scrap increased by +{_lastAppliedScrapBoost} for round ({fulfilledQuotas} quotas fulfilled).");
                    }
                }

                // Scale scrap values: default baseline = original * 1.15, then multiply by 1.15 every 2 fulfilled quotas
                float baseMult = CustomPatchesPlugin.ScrapValueBaseMultiplier != null ? CustomPatchesPlugin.ScrapValueBaseMultiplier.Value : 1.15f;
                float quotaStepMult = CustomPatchesPlugin.ScrapValueQuotaMultiplier != null ? CustomPatchesPlugin.ScrapValueQuotaMultiplier.Value : 1.15f;
                int quotaInterval = CustomPatchesPlugin.ScrapValueQuotaInterval != null ? Mathf.Max(1, CustomPatchesPlugin.ScrapValueQuotaInterval.Value) : 2;
                int valueCycles = fulfilledQuotas >= quotaInterval ? (fulfilledQuotas / quotaInterval) : 0;
                float combinedValueFactor = baseMult * Mathf.Pow(quotaStepMult, valueCycles);

                _savedScrapValueMultiplier = __instance.scrapValueMultiplier;
                _savedScrapValueValid = true;
                __instance.scrapValueMultiplier *= combinedValueFactor;
                CustomPatchesPlugin.Log.LogInfo($"[EnemyScaling] Scrap value multiplier scaled by x{combinedValueFactor:F4} (base x{baseMult:F2}, {valueCycles} cycles @ x{quotaStepMult:F2} per {quotaInterval} quotas): {_savedScrapValueMultiplier:F4} -> {__instance.scrapValueMultiplier:F4}.");
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[EnemyScaling] Error in SpawnScrapInLevel_QuotaScaling_Prefix: {ex}");
            }
        }

        [HarmonyPatch(typeof(RoundManager), "SpawnScrapInLevel")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.First)]
        private static void SpawnScrapInLevel_QuotaScaling_Postfix(RoundManager __instance)
        {
            if (__instance == null || __instance.currentLevel == null) return;

            try
            {
                if (_lastAppliedScrapBoost > 0)
                {
                    // Restore base min/max scrap count on ScriptableObject so boosts don't permanently stack
                    __instance.currentLevel.minScrap -= _lastAppliedScrapBoost;
                    __instance.currentLevel.maxScrap -= _lastAppliedScrapBoost;
                    _lastAppliedScrapBoost = 0;
                }

                if (_savedScrapValueValid)
                {
                    // Restore scrapValueMultiplier after spawning completes
                    __instance.scrapValueMultiplier = _savedScrapValueMultiplier;
                    _savedScrapValueValid = false;
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[EnemyScaling] Error restoring moon scrap values: {ex}");
            }
        }
    }
}
