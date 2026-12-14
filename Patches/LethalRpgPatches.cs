using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using LethalRPG;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    public static class LethalRpgPatches
    {
        // ---------------------------------------------------------
        // 4.1 & 4.2 PROGRESSIVE STRENGTH CAPACITY FORMULA
        // Formula: Strength(L) = 5 + L * i0 + L * (L - 1) lb
        // ---------------------------------------------------------
        public static float CalculateStrengthCapacity(int level)
        {
            float baseL0 = 5.0f;
            if (level <= 0)
                return baseL0;

            float i0 = CustomPatchesPlugin.StrengthInitialStep?.Value ?? 1.0f;
            // Strength(L) = 5 + L * i0 + L * (L - 1)
            float capacity = baseL0 + (level * i0) + (level * (level - 1));
            return (float)Math.Round(capacity, 2);
        }

        public static float GetPlayerStrengthCapacity(PlayerControllerB player)
        {
            if (player == null) return 5.0f;
            int level = RpgState.Level(player, UpgradeType.Strength);
            return CalculateStrengthCapacity(level);
        }

        // ---------------------------------------------------------
        // 4.3 WEIGHT PENALTY - ONLY COUNT WEIGHT EXCEEDING STRENGTH CAPACITY
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(RpgState), "AdjustCarryWeight")]
        public static class RpgState_AdjustCarryWeight_Patch
        {
            [HarmonyPrefix]
            private static bool Prefix(float weight, PlayerControllerB player, ref float __result)
            {
                if (weight <= 1.0f)
                {
                    __result = 1.0f;
                    return false;
                }

                float totalWeightLb = Mathf.Max(0f, (weight - 1.0f) * 105f);
                float strengthCapacityLb = GetPlayerStrengthCapacity(player);

                if (totalWeightLb <= strengthCapacityLb)
                {
                    __result = 1.0f;
                    return false;
                }

                float excessLb = totalWeightLb - strengthCapacityLb;
                __result = 1.0f + (excessLb / 105f);
                return false;
            }
        }

        [HarmonyPatch(typeof(RpgState), "EffectiveCarryWeight")]
        public static class RpgState_EffectiveCarryWeight_Patch
        {
            [HarmonyPrefix]
            private static bool Prefix(PlayerControllerB player, ref float __result)
            {
                if (player == null)
                {
                    __result = 1.0f;
                    return false;
                }
                __result = RpgState.AdjustCarryWeight(player.carryWeight, player);
                return false;
            }
        }

        // ---------------------------------------------------------
        // 4.4 UI LETHALRPG - STRENGTH & MARKSMAN & UNIQUE/ULTIMATE XP
        // ---------------------------------------------------------
        private static bool _xpAdjusted = false;

        public static void ApplySkillsUi()
        {
            try
            {
                // Strength UI
                var strDef = Upgrades.Get(UpgradeType.Strength);
                if (strDef != null)
                {
                    strDef.Description = "Carry weight up to Strength threshold has zero movement penalty.";
                    strDef.FormatTotal = (float effect, int level) =>
                    {
                        float cap = CalculateStrengthCapacity(level);
                        return $"{cap:0.##} lb weight";
                    };
                    strDef.Params = Array.Empty<SkillParam>();
                }

                // Marksman UI: applies to all firearms (Shotgun, Revolver, M16A Rifle)
                var marksmanDef = Upgrades.Get(UpgradeType.Marksman);
                if (marksmanDef != null)
                {
                    marksmanDef.Description = "Reload all guns faster (Shotgun, Revolver, Rifle).";
                }

                // Brawler UI: applies to all melee weapons (Shovel, Sign, Knife, Axe, etc.)
                var brawlerDef = Upgrades.Get(UpgradeType.Brawler);
                if (brawlerDef != null)
                {
                    brawlerDef.Description = "Shovels, signs, knives, axes and all melee weapons hit harder with full bonus.";
                }

                // Unique / Ultimate XP requirement += 25
                if (!_xpAdjusted && Upgrades.All != null)
                {
                    _xpAdjusted = true;
                    foreach (var def in Upgrades.All)
                    {
                        if (def != null && (def.Category == UpgradeCategory.Unique || def.Category == UpgradeCategory.Ultimate))
                        {
                            def.DefaultXpPrice += 25;
                        }
                    }
                    CustomPatchesPlugin.Log.LogInfo("[LethalRPG] Applied +25 XP requirement to all Unique and Ultimate skills.");
                }

                // Trained Eyes: set prerequisite to Sharp Eyes Lv5
                UpdateTrainedEyesPrerequisite();
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[LethalRPG] Error updating skills UI: {ex}");
            }
        }

        private static void UpdateTrainedEyesPrerequisite()
        {
            var trainedEyesDef = Upgrades.Get(UpgradeType.TrainedEyes);
            if (trainedEyesDef != null && trainedEyesDef.Requires != SharpEyesType)
            {
                trainedEyesDef.Requires = SharpEyesType;
                trainedEyesDef.DefaultRequiredLevel = 5;
                CustomPatchesPlugin.Log.LogInfo("[LethalRPG] Trained Eyes prerequisite updated to Sharp Eyes Lv5.");
            }
        }

        // Patch RpgSettings.XpPrice to guarantee +25 XP in all menu, sorting, and buy calculations
        [HarmonyPatch]
        public static class RpgSettings_XpPrice_Patch
        {
            [HarmonyTargetMethod]
            private static MethodBase TargetMethod()
            {
                Type t = AccessTools.TypeByName("LethalRPG.RpgSettings");
                return AccessTools.Method(t, "XpPrice", new Type[] { typeof(UpgradeType) });
            }

            [HarmonyPostfix]
            private static void Postfix(UpgradeType type, ref int __result)
            {
                try
                {
                    var def = Upgrades.Get(type);
                    if (def != null && (def.Category == UpgradeCategory.Unique || def.Category == UpgradeCategory.Ultimate))
                    {
                        __result += 25;
                    }
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(StartOfRound), "Awake")]
        public static class StartOfRound_Awake_LethalRpgPatch
        {
            [HarmonyPostfix]
            private static void Postfix()
            {
                ApplySkillsUi();
            }
        }

        // Ensure Strength max level respects custom plugin configuration
        [HarmonyPatch(typeof(Upgrades), "Leveled")]
        public static class Upgrades_Leveled_StrengthPatch
        {
            [HarmonyPostfix]
            private static void Postfix(UpgradeType type, UpgradeDef __result)
            {
                if (type == UpgradeType.Strength && __result != null)
                {
                    if (CustomPatchesPlugin.StrengthMaxLevel != null)
                    {
                        __result.DefaultMaxLevel = CustomPatchesPlugin.StrengthMaxLevel.Value;
                    }
                }
            }
        }

        // ---------------------------------------------------------
        // BRAWLER / TOOL UPGRADE APPLIED TO ALL MELEE WEAPONS (AXE, KNIFE, ETC.)
        // ---------------------------------------------------------
        [HarmonyPatch]
        public static class AxeItem_HitAxe_BrawlerPatch
        {
            [HarmonyTargetMethod]
            private static MethodBase TargetMethod() => AccessTools.Method("PiggyVarietyMod.Patches.AxeItem:HitAxe");

            [HarmonyPrefix]
            private static void Prefix(object __instance, out int __state)
            {
                __state = 0;
                try
                {
                    FieldInfo forceField = AccessTools.Field(__instance.GetType(), "axeHitForce");
                    __state = (int)forceField.GetValue(__instance);
                    FieldInfo holderField = AccessTools.Field(__instance.GetType(), "previousPlayerHeldBy");
                    PlayerControllerB player = (PlayerControllerB)holderField.GetValue(__instance);
                    if (player != null)
                    {
                        float bonus = RpgState.BrawlerBonus(player);
                        int intBonus = (int)Math.Round(bonus);
                        if (intBonus > 0)
                        {
                            forceField.SetValue(__instance, __state + intBonus);
                            CustomPatchesPlugin.Log.LogInfo($"[LethalRPG] Brawler bonus applied to Axe! Force: {__state} -> {__state + intBonus}");
                        }
                    }
                }
                catch { }
            }

            [HarmonyFinalizer]
            private static void Finalizer(object __instance, int __state)
            {
                try
                {
                    FieldInfo forceField = AccessTools.Field(__instance.GetType(), "axeHitForce");
                    forceField.SetValue(__instance, __state);
                }
                catch { }
            }
        }

        // Add the remaining 50% Brawler bonus to Knife so it matches Shovel's full 100% scaling
        // (vanilla LethalRPG only applies 50% of BrawlerBonus to KnifeItem).
        [HarmonyPatch(typeof(KnifeItem), "HitKnife")]
        public static class KnifeItem_HitKnife_FullBrawlerPatch
        {
            [HarmonyPrefix]
            private static void Prefix(KnifeItem __instance)
            {
                try
                {
                    var player = __instance.previousPlayerHeldBy;
                    if (player != null)
                    {
                        float bonus = RpgState.BrawlerBonus(player);
                        // LethalRPG already added 0.5f * bonus; add the remaining 0.5f * bonus so Knife reaches 1.0f (equal to Shovel)
                        int remainingBonus = (int)Math.Round(0.5f * bonus);
                        if (remainingBonus > 0)
                        {
                            __instance.knifeHitForce += remainingBonus;
                            CustomPatchesPlugin.Log.LogInfo($"[LethalRPG] Knife Brawler bonus boosted to 100% (equal to Shovel)! +{remainingBonus} extra force.");
                        }
                    }
                }
                catch { }
            }
        }

        // ---------------------------------------------------------
        // CUSTOM SKILLS: SHARP EYES (BODY)
        // UpgradeType 52 - do not mutate static readonly Upgrades.All;
        // instead patch Upgrades.Get / OnPage / Find and RpgSettings.For / ToSettings directly.
        // ---------------------------------------------------------
        public const UpgradeType SharpEyesType = (UpgradeType)52;

        private static UpgradeDef _sharpEyesDef;
        private static UpgradeDef GetOrCreateSharpEyesDef()
        {
            if (_sharpEyesDef != null) return _sharpEyesDef;

            int maxLv = CustomPatchesPlugin.SharpEyesMaxLevel?.Value ?? 5;
            int basePrice = CustomPatchesPlugin.SharpEyesBasePrice?.Value ?? 70;
            float mult = CustomPatchesPlugin.SharpEyesPriceMultiplier?.Value ?? 2.0f;
            float fogPer = CustomPatchesPlugin.SharpEyesFogBonusPerLevel?.Value ?? 0.1f;

            _sharpEyesDef = new UpgradeDef
            {
                Type = SharpEyesType,
                Category = UpgradeCategory.Body,
                Id = "sharpeyes",
                DisplayName = "Sharp Eyes",
                Aliases = new[] { "sharpeyes", "sharp", "eyes" },
                Description = $"Your eyes adapt to foggy conditions. Each level increases fog visibility by +{fogPer * 100f:0.#}%.",
                EffectDescription = $"Fog visibility bonus: +{fogPer * 100f:0.#}% per level.",
                DefaultMaxLevel = maxLv,
                DefaultBaseCost = basePrice,
                DefaultCostMultiplier = mult,
                DefaultEffectPerLevel = fogPer,
                EffectMin = 0f,
                EffectMax = 2f,
                FormatTotal = (float effect, int level) => $"+{level * fogPer:0.#} fog visibility",
                Params = Array.Empty<SkillParam>()
            };
            return _sharpEyesDef;
        }

        private static UpgradeSettings BuildSharpEyesSettings()
        {
            return new UpgradeSettings
            {
                Enabled = true,
                MaxLevel = CustomPatchesPlugin.SharpEyesMaxLevel?.Value ?? 5,
                BaseCost = CustomPatchesPlugin.SharpEyesBasePrice?.Value ?? 70,
                CostMultiplier = CustomPatchesPlugin.SharpEyesPriceMultiplier?.Value ?? 2.0f,
                EffectPerLevel = CustomPatchesPlugin.SharpEyesFogBonusPerLevel?.Value ?? 0.1f
            };
        }

        // Step 1: Patch RpgConfig.ToSettings Postfix to inject Sharp Eyes at RpgSettings.Upgrades[52]
        // and update Trained Eyes RequiredLevel = 5.
        [HarmonyPatch]
        public static class RpgConfig_ToSettings_SharpEyesPatch
        {
            [HarmonyTargetMethod]
            private static MethodBase TargetMethod()
            {
                Type t = AccessTools.TypeByName("LethalRPG.RpgConfig");
                return AccessTools.Method(t, "ToSettings");
            }

            [HarmonyPostfix]
            private static void Postfix(ref RpgSettings __result)
            {
                if (__result == null) return;
                try
                {
                    UpdateTrainedEyesPrerequisite();

                    var upgradesField = AccessTools.Field(typeof(RpgSettings), "Upgrades");
                    var arr = upgradesField?.GetValue(__result) as UpgradeSettings[];
                    if (arr == null) return;

                    int idx = (int)SharpEyesType; // 52
                    if (arr.Length <= idx)
                    {
                        var newArr = new UpgradeSettings[idx + 1];
                        Array.Copy(arr, newArr, arr.Length);
                        newArr[idx] = BuildSharpEyesSettings();
                        upgradesField.SetValue(__result, newArr);
                        arr = newArr;
                        CustomPatchesPlugin.Log.LogInfo("[LethalRPG] Sharp Eyes UpgradeSettings injected into RpgSettings.Upgrades[52].");
                    }
                    else if (arr[idx] == null)
                    {
                        arr[idx] = BuildSharpEyesSettings();
                    }

                    // Update Trained Eyes RequiredLevel = 5 in runtime settings
                    int trainedIdx = (int)UpgradeType.TrainedEyes; // 44
                    if (arr.Length > trainedIdx && arr[trainedIdx] != null)
                    {
                        arr[trainedIdx].RequiredLevel = 5;
                    }
                }
                catch (Exception ex)
                {
                    CustomPatchesPlugin.Log.LogWarning($"[LethalRPG] RpgConfig_ToSettings_SharpEyesPatch Postfix error: {ex}");
                }
            }
        }

        // Step 2: Patch RpgSettings.For() to return Sharp Eyes settings for index 52
        [HarmonyPatch(typeof(RpgSettings), "For")]
        public static class RpgSettings_For_SharpEyesPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(RpgSettings __instance, UpgradeType type, ref UpgradeSettings __result)
            {
                if (type != SharpEyesType) return true;

                if (__instance.Upgrades != null && (int)type < __instance.Upgrades.Length && __instance.Upgrades[(int)type] != null)
                {
                    __result = __instance.Upgrades[(int)type];
                    return false;
                }

                __result = BuildSharpEyesSettings();
                return false;
            }
        }

        // Step 3: Patch Upgrades.Get() to return the Sharp Eyes UpgradeDef
        [HarmonyPatch(typeof(Upgrades), "Get")]
        public static class Upgrades_Get_SharpEyesPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(UpgradeType type, ref UpgradeDef __result)
            {
                if (type != SharpEyesType) return true;

                __result = GetOrCreateSharpEyesDef();
                return false;
            }
        }

        // Step 4: Patch Upgrades.OnPage() so Sharp Eyes appears on the BODY tab.
        // Do not guard with IsEnabled because index 52 is custom and not in Upgrades.All;
        // always append it to the Body list if missing.
        [HarmonyPatch(typeof(Upgrades), "OnPage")]
        public static class Upgrades_OnPage_SharpEyesPatch
        {
            [HarmonyPostfix]
            private static void Postfix(UpgradeCategory page, RpgSettings settings, ref List<UpgradeDef> __result)
            {
                if (page != UpgradeCategory.Body || __result == null) return;
                if (!__result.Any(u => u != null && u.Type == SharpEyesType))
                {
                    __result.Add(GetOrCreateSharpEyesDef());
                }
            }
        }

        // Step 5: Patch Upgrades.Find() so terminal/chat skill lookup resolves Sharp Eyes aliases
        [HarmonyPatch(typeof(Upgrades), "Find")]
        public static class Upgrades_Find_SharpEyesPatch
        {
            [HarmonyPostfix]
            private static void Postfix(string word, ref UpgradeDef __result)
            {
                if (__result != null || string.IsNullOrWhiteSpace(word)) return;
                string w = word.Trim().ToLowerInvariant();
                if (w == "sharpeyes" || w == "sharp" || w == "sharp eyes")
                {
                    __result = GetOrCreateSharpEyesDef();
                }
            }
        }

        // ---------------------------------------------------------
        // SHARP EYES FOG EFFECT — Postfix TrainedEyes.Factor
        // Add Sharp Eyes fog visibility bonus into TrainedEyes.Factor
        // (Factor >= 1 scales view distance; adds sharpLv * fogPer).
        // ---------------------------------------------------------
        [HarmonyPatch]
        public static class TrainedEyes_Factor_SharpEyesPatch
        {
            [HarmonyTargetMethod]
            private static MethodBase TargetMethod() => AccessTools.Method("LethalRPG.TrainedEyes:Factor");

            [HarmonyPostfix]
            private static void Postfix(ref float __result)
            {
                try
                {
                    var localPlayer = GameNetworkManager.Instance?.localPlayerController;
                    if (localPlayer == null) return;

                    int sharpLv = RpgState.Level(localPlayer, SharpEyesType);
                    if (sharpLv <= 0) return;

                    float fogPer = CustomPatchesPlugin.SharpEyesFogBonusPerLevel?.Value ?? 0.1f;
                    __result += sharpLv * fogPer;
                }
                catch { }
            }
        }

        // ---------------------------------------------------------
        // SHARP EYES FOG TICK - Allow fog thinning to run even before the player
        // unlocks Trained Eyes (as long as Sharp Eyes >= 1).
        // ---------------------------------------------------------
        [HarmonyPatch]
        public static class TrainedEyes_Tick_SharpEyesPatch
        {
            [HarmonyTargetMethod]
            private static MethodBase TargetMethod() => AccessTools.Method("LethalRPG.TrainedEyes:Tick");

            private static MethodInfo _thinMethod;

            [HarmonyPrefix]
            private static bool Prefix(PlayerControllerB player)
            {
                if (player == null || player.isPlayerDead) return true;

                try
                {
                    bool hasTrainedEyes = RpgState.Has(player, UpgradeType.TrainedEyes);
                    if (hasTrainedEyes) return true;

                    int sharpLv = RpgState.Level(player, SharpEyesType);
                    if (sharpLv <= 0) return true;

                    if (_thinMethod == null)
                    {
                        _thinMethod = AccessTools.Method("LethalRPG.TrainedEyes:Thin");
                    }
                    _thinMethod?.Invoke(null, new object[] { player });
                    return false;
                }
                catch { }
                return true;
            }
        }

        // ---------------------------------------------------------
        // TEAM BUDGET: +50% OVERTIME BONUS (combined with 50% SurplusShare in config)
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(TimeOfDay), "SyncNewProfitQuotaClientRpc")]
        public static class TimeOfDay_SyncNewProfitQuota_OvertimeBudgetPatch
        {
            private static bool _searched = false;
            private static PropertyInfo _teamBudgetProp;
            private static FieldInfo _teamBudgetField;
            private static MethodInfo _addTeamBudgetMethod;

            private static void EnsureTeamBudgetMember()
            {
                if (_searched) return;
                _searched = true;
                try
                {
                    var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                    foreach (var t in typeof(RpgState).Assembly.GetTypes())
                    {
                        if (t == null) continue;
                        foreach (var m in t.GetMethods(flags))
                        {
                            if ((m.Name.IndexOf("TeamBudget", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 m.Name.IndexOf("AddBudget", StringComparison.OrdinalIgnoreCase) >= 0) &&
                                m.GetParameters().Length == 1 &&
                                m.GetParameters()[0].ParameterType == typeof(int))
                            {
                                _addTeamBudgetMethod = m;
                                return;
                            }
                        }
                        var prop = t.GetProperty("TeamBudget", flags);
                        if (prop != null && prop.PropertyType == typeof(int) && prop.CanRead && prop.CanWrite)
                        {
                            _teamBudgetProp = prop;
                            return;
                        }
                        var fld = t.GetField("TeamBudget", flags) ?? t.GetField("_teamBudget", flags) ?? t.GetField("teamBudget", flags);
                        if (fld != null && fld.FieldType == typeof(int))
                        {
                            _teamBudgetField = fld;
                            return;
                        }
                    }
                }
                catch (Exception ex)
                {
                    CustomPatchesPlugin.Log.LogWarning($"[LethalRPG] Error locating TeamBudget member: {ex.Message}");
                }
            }

            [HarmonyPostfix]
            private static void Postfix(TimeOfDay __instance, int newProfitQuota, int overtimeBonus, int fulfilledQuota)
            {
                if (overtimeBonus <= 0) return;
                if (__instance == null || !__instance.IsServer) return;

                try
                {
                    int extraBudget = Mathf.RoundToInt(overtimeBonus * 0.5f);
                    if (extraBudget <= 0) return;

                    EnsureTeamBudgetMember();

                    if (_addTeamBudgetMethod != null)
                    {
                        _addTeamBudgetMethod.Invoke(null, new object[] { extraBudget });
                        CustomPatchesPlugin.Log.LogInfo($"[LethalRPG] Added +${extraBudget} (50% of ${overtimeBonus} overtime bonus) to Team Budget via {_addTeamBudgetMethod.DeclaringType?.Name}.{_addTeamBudgetMethod.Name}.");
                    }
                    else if (_teamBudgetProp != null)
                    {
                        int cur = (int)_teamBudgetProp.GetValue(null);
                        _teamBudgetProp.SetValue(null, cur + extraBudget);
                        CustomPatchesPlugin.Log.LogInfo($"[LethalRPG] Added +${extraBudget} (50% of ${overtimeBonus} overtime bonus) to TeamBudget ({cur} -> {cur + extraBudget}).");
                    }
                    else if (_teamBudgetField != null)
                    {
                        int cur = (int)_teamBudgetField.GetValue(null);
                        _teamBudgetField.SetValue(null, cur + extraBudget);
                        CustomPatchesPlugin.Log.LogInfo($"[LethalRPG] Added +${extraBudget} (50% of ${overtimeBonus} overtime bonus) to TeamBudget ({cur} -> {cur + extraBudget}).");
                    }
                    else
                    {
                        CustomPatchesPlugin.Log.LogWarning("[LethalRPG] Could not locate TeamBudget member in LethalRPG assembly.");
                    }
                }
                catch (Exception ex)
                {
                    CustomPatchesPlugin.Log.LogWarning($"[LethalRPG] Error adding 50% overtime bonus to Team Budget: {ex.Message}");
                }
            }
        }
    }
}
