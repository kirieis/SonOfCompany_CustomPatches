using System;
using HarmonyLib;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    /// <summary>
    /// Controls the 50% spawn chance for the Company Casino when landing at the Company Building (Gordion).
    /// The enabled/disabled roll is reset once per fulfilled quota (keyed on timesFulfilledQuota)
    /// and uses a deterministic seed shared between Host and Clients.
    /// </summary>
    [HarmonyPatch]
    public static class CompanyCasinoPatches
    {
        private static int _lastCheckedQuota = -1;
        private static bool _casinoEnabledThisQuota = true;

        public static bool IsCasinoEnabledThisQuota()
        {
            if (TimeOfDay.Instance == null || StartOfRound.Instance == null)
                return true;

            int quotaCount = TimeOfDay.Instance.timesFulfilledQuota;
            if (_lastCheckedQuota != quotaCount)
            {
                _lastCheckedQuota = quotaCount;
                // Synchronize the roll between Host and Clients using a deterministic seed derived from map seed + quota count
                int seed = StartOfRound.Instance.randomMapSeed + (quotaCount * 7919);
                var rng = new System.Random(seed);
                _casinoEnabledThisQuota = rng.NextDouble() < 0.5;
                CustomPatchesPlugin.Log.LogInfo($"[CompanyCasino] Quota #{quotaCount}: Casino enabled = {_casinoEnabledThisQuota} (50% chance).");
            }
            return _casinoEnabledThisQuota;
        }

        [HarmonyPatch(typeof(StartOfRound), "OnShipLandedMiscEvents")]
        [HarmonyPostfix]
        private static void OnShipLanded_Postfix(StartOfRound __instance)
        {
            ApplyCasinoState(__instance);
        }

        [HarmonyPatch(typeof(RoundManager), "FinishGeneratingNewLevelClientRpc")]
        [HarmonyPostfix]
        private static void FinishGeneratingLevel_Postfix()
        {
            ApplyCasinoState(StartOfRound.Instance);
        }

        private static void ApplyCasinoState(StartOfRound sor)
        {
            if (sor == null || sor.currentLevel == null) return;

            string planet = sor.currentLevel.PlanetName ?? "";
            if (!planet.Contains("Company", StringComparison.OrdinalIgnoreCase) && sor.currentLevel.levelID != 3)
                return;

            bool enabled = IsCasinoEnabledThisQuota();
            if (enabled) return;

            try
            {
                int disabledCount = 0;
                var allObjects = UnityEngine.Object.FindObjectsOfType<GameObject>(true);
                foreach (var go in allObjects)
                {
                    if (go == null) continue;
                    string n = go.name;
                    if (n.IndexOf("Casino", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("RouletteTable", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("SlotMachine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Blackjack", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("LethalCasino", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (go.activeSelf)
                        {
                            go.SetActive(false);
                            disabledCount++;
                        }
                    }
                }
                CustomPatchesPlugin.Log.LogInfo($"[CompanyCasino] Disabled {disabledCount} Casino objects for this quota.");
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[CompanyCasino] Error toggling casino objects: {ex.Message}");
            }
        }
    }
}
