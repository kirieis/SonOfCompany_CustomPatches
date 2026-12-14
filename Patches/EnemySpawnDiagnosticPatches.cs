using System;
using System.IO;
using System.Text;
using HarmonyLib;

namespace SonOfCompany_CustomPatches.Patches
{
    /// <summary>
    /// Diagnostic exporter: writes each moon's inside/outside/daytime enemy spawn pools
    /// and base enemy HP/immortality status to BepInEx/*.txt, and logs indoor vent spawn rolls.
    /// </summary>
    [HarmonyPatch]
    public static class EnemySpawnDiagnosticPatches
    {
        private static bool _dumpedLevels = false;

        [HarmonyPatch(typeof(StartOfRound), "Start")]
        [HarmonyPostfix]
        private static void StartOfRound_Start_DumpLevels(StartOfRound __instance)
        {
            if (_dumpedLevels || __instance == null || __instance.levels == null) return;
            _dumpedLevels = true;

            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"=== MOON MONSTER SPAWN LIST ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
                sb.AppendLine($"Total levels: {__instance.levels.Length}");
                sb.AppendLine();

                foreach (var lvl in __instance.levels)
                {
                    if (lvl == null) continue;
                    sb.AppendLine($"--- {lvl.PlanetName} (InsideMaxPower={lvl.maxEnemyPowerCount}, OutsideMaxPower={lvl.maxOutsideEnemyPowerCount}, DaytimeMaxPower={lvl.maxDaytimeEnemyPowerCount}) ---");

                    sb.Append("  [Inside]: ");
                    if (lvl.Enemies == null || lvl.Enemies.Count == 0) sb.AppendLine("NONE");
                    else
                    {
                        for (int i = 0; i < lvl.Enemies.Count; i++)
                        {
                            var e = lvl.Enemies[i];
                            if (e?.enemyType == null) continue;
                            if (i > 0) sb.Append(", ");
                            sb.Append($"{e.enemyType.enemyName}(r={e.rarity},p={e.enemyType.PowerLevel})");
                        }
                        sb.AppendLine();
                    }

                    sb.Append("  [Outside]: ");
                    if (lvl.OutsideEnemies == null || lvl.OutsideEnemies.Count == 0) sb.AppendLine("NONE");
                    else
                    {
                        for (int i = 0; i < lvl.OutsideEnemies.Count; i++)
                        {
                            var e = lvl.OutsideEnemies[i];
                            if (e?.enemyType == null) continue;
                            if (i > 0) sb.Append(", ");
                            sb.Append($"{e.enemyType.enemyName}(r={e.rarity},p={e.enemyType.PowerLevel})");
                        }
                        sb.AppendLine();
                    }

                    sb.Append("  [Daytime]: ");
                    if (lvl.DaytimeEnemies == null || lvl.DaytimeEnemies.Count == 0) sb.AppendLine("NONE");
                    else
                    {
                        for (int i = 0; i < lvl.DaytimeEnemies.Count; i++)
                        {
                            var e = lvl.DaytimeEnemies[i];
                            if (e?.enemyType == null) continue;
                            if (i > 0) sb.Append(", ");
                            sb.Append($"{e.enemyType.enemyName}(r={e.rarity},p={e.enemyType.PowerLevel})");
                        }
                        sb.AppendLine();
                    }
                    sb.AppendLine();
                }

                string outPath = Path.Combine(BepInEx.Paths.BepInExRootPath, "MoonMonsterSpawnList.txt");
                File.WriteAllText(outPath, sb.ToString());
                CustomPatchesPlugin.Log.LogInfo($"[EnemyDiag] Exported moon monster spawn list ({__instance.levels.Length} levels) to {outPath}");

                // Dump all EnemyType base HP & canDie (immortal status)
                var hpSb = new StringBuilder();
                hpSb.AppendLine($"=== ALL ENEMY HP & IMMORTAL STATUS ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
                var allEnemies = UnityEngine.Resources.FindObjectsOfTypeAll<EnemyType>();
                Array.Sort(allEnemies, (a, b) => string.Compare(a?.enemyName, b?.enemyName, StringComparison.OrdinalIgnoreCase));
                foreach (var et in allEnemies)
                {
                    if (et == null) continue;
                    var ai = et.enemyPrefab != null ? et.enemyPrefab.GetComponent<EnemyAI>() : null;
                    int baseHp = ai != null ? ai.enemyHP : -1;
                    bool isSpore = ai is PufferAI || (ai != null && ai.GetType().Name == "PufferAI");
                    string hpNote = isSpore ? "30 (modpack override)" : (baseHp >= 0 ? baseHp.ToString() : "N/A");
                    string status = et.canDie ? "Killable" : "IMMORTAL (canDie=false)";
                    hpSb.AppendLine($"- {et.enemyName} | HP: {hpNote} | {status} | Power: {et.PowerLevel} | MaxCount: {et.MaxCount}");
                }
                string hpPath = Path.Combine(BepInEx.Paths.BepInExRootPath, "EnemyHPList.txt");
                File.WriteAllText(hpPath, hpSb.ToString());
                CustomPatchesPlugin.Log.LogInfo($"[EnemyDiag] Exported {allEnemies.Length} enemy HP entries to {hpPath}");
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[EnemyDiag] Error dumping moon monster list: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(RoundManager), "BeginEnemySpawning")]
        [HarmonyPostfix]
        private static void BeginEnemySpawning_Postfix(RoundManager __instance)
        {
            if (__instance == null || __instance.currentLevel == null) return;
            int insideCount = __instance.currentLevel.Enemies != null ? __instance.currentLevel.Enemies.Count : 0;
            int ventCount = __instance.allEnemyVents != null ? __instance.allEnemyVents.Length : 0;
            CustomPatchesPlugin.Log.LogInfo($"[EnemyDiag] BeginEnemySpawning on '{__instance.currentLevel.PlanetName}': insidePool={insideCount}, vents={ventCount}, maxInsidePower={__instance.currentLevel.maxEnemyPowerCount}");
        }

        [HarmonyPatch(typeof(RoundManager), "AssignRandomEnemyToVent")]
        [HarmonyPostfix]
        private static void AssignRandomEnemyToVent_Postfix(RoundManager __instance, EnemyVent vent, float spawnTime, bool __result)
        {
            if (!__result || vent == null || __instance?.currentLevel?.Enemies == null) return;
            try
            {
                int idx = vent.enemyTypeIndex;
                string name = (idx >= 0 && idx < __instance.currentLevel.Enemies.Count && __instance.currentLevel.Enemies[idx]?.enemyType != null)
                    ? __instance.currentLevel.Enemies[idx].enemyType.enemyName
                    : $"index={idx}";
                CustomPatchesPlugin.Log.LogInfo($"[EnemyDiag] Assigned random indoor enemy '{name}' to vent at spawnTime={spawnTime:F1} (currentPower={__instance.currentEnemyPower})");
            }
            catch { }
        }
    }
}
