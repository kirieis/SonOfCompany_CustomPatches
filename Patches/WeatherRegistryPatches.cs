using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WeatherRegistry;

namespace SonOfCompany_CustomPatches.Patches
{
    [HarmonyPatch]
    public static class WeatherRegistryPatches
    {
        private static WeatherEffect[] _cachedCleanVanillaEffects = null;
        private static bool _startupPatched = false;

        public static void ApplyPatches(Harmony harmony)
        {
            if (_startupPatched || harmony == null) return;
            _startupPatched = true;

            try
            {
                Type startupType = AccessTools.TypeByName("WeatherRegistry.Managers.StartupManager");
                MethodInfo initMethod = startupType != null ? AccessTools.Method(startupType, "Init") : null;
                if (initMethod != null)
                {
                    harmony.Patch(
                        initMethod,
                        prefix: new HarmonyMethod(typeof(WeatherRegistryPatches), nameof(StartupManager_Init_Prefix)),
                        finalizer: new HarmonyMethod(typeof(WeatherRegistryPatches), nameof(StartupManager_Init_Finalizer))
                    );
                    CustomPatchesPlugin.Log.LogInfo("[WeatherRegistryFix] Patched StartupManager.Init with null-effect sanitizer and finalizer.");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[WeatherRegistryFix] Failed to patch StartupManager.Init: {ex.Message}");
            }
        }

        private static bool IsForsakenName(string name)
        {
            return !string.IsNullOrEmpty(name) && name.IndexOf("Forsaken", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Before StartupManager.Init runs on Terminal.Start, sanitize TimeOfDay.Instance.effects
        // so Lobby #2+ never crashes on null/modded gaps left over from Lobby #1!
        private static void StartupManager_Init_Prefix()
        {
            try
            {
                var tod = TimeOfDay.Instance;
                if (tod == null || tod.effects == null) return;

                // Capture clean 6 vanilla effects on first run if all 6 are non-null
                if (_cachedCleanVanillaEffects == null && tod.effects.Length >= 6)
                {
                    bool firstSixValid = true;
                    for (int i = 0; i < 6; i++)
                    {
                        if (tod.effects[i] == null) { firstSixValid = false; break; }
                    }
                    if (firstSixValid)
                    {
                        _cachedCleanVanillaEffects = new WeatherEffect[6];
                        for (int i = 0; i < 6; i++)
                        {
                            var src = tod.effects[i];
                            _cachedCleanVanillaEffects[i] = new WeatherEffect
                            {
                                name = src.name,
                                effectObject = src.effectObject,
                                effectPermanentObject = src.effectPermanentObject,
                                sunAnimatorBool = src.sunAnimatorBool,
                                effectEnabled = false,
                                lerpPosition = src.lerpPosition,
                                transitioning = false
                            };
                        }
                    }
                }

                // Ensure no null entries exist in TimeOfDay.Instance.effects (StartupManager.Init dereferences effect.effectObject without null check!)
                bool hasNullOrExtended = tod.effects.Length > 6;
                for (int i = 0; i < tod.effects.Length; i++)
                {
                    if (tod.effects[i] == null)
                    {
                        hasNullOrExtended = true;
                        break;
                    }
                }

                if (hasNullOrExtended)
                {
                    int vanillaLen = Mathf.Min(6, tod.effects.Length);
                    var clean = new List<WeatherEffect>(vanillaLen);
                    for (int i = 0; i < vanillaLen; i++)
                    {
                        var eff = tod.effects[i];
                        if (eff == null && _cachedCleanVanillaEffects != null && i < _cachedCleanVanillaEffects.Length)
                        {
                            var c = _cachedCleanVanillaEffects[i];
                            eff = new WeatherEffect
                            {
                                name = c.name,
                                effectObject = c.effectObject,
                                effectPermanentObject = c.effectPermanentObject,
                                sunAnimatorBool = c.sunAnimatorBool,
                                effectEnabled = false,
                                lerpPosition = c.lerpPosition,
                                transitioning = false
                            };
                        }
                        else if (eff == null)
                        {
                            eff = new WeatherEffect { name = ((LevelWeatherType)i).ToString(), effectEnabled = false };
                        }
                        clean.Add(eff);
                    }
                    tod.effects = clean.ToArray();
                    CustomPatchesPlugin.Log.LogInfo($"[WeatherRegistryFix] Sanitized TimeOfDay.effects to {tod.effects.Length} non-null vanilla entries before StartupManager.Init.");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[WeatherRegistryFix] StartupManager_Init_Prefix warning: {ex.Message}");
            }
        }

        // Never allow an exception in StartupManager.Init to abort subsequent Terminal.Start postfixes (such as LethalMoonUnlocks)!
        private static Exception StartupManager_Init_Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                CustomPatchesPlugin.Log.LogWarning($"[WeatherRegistryFix] Caught exception in StartupManager.Init (preventing Terminal.Start chain abort): {__exception}");
                try
                {
                    if (!WeatherRegistry.WeatherManager.IsSetupFinished)
                    {
                        AccessTools.PropertySetter(typeof(WeatherRegistry.WeatherManager), "IsSetupFinished")?.Invoke(null, new object[] { true });
                    }
                }
                catch { }
            }

            PurgeForsakenWeather();
            return null;
        }

        // Completely eliminate Forsaken and Forsaken Storm from active moon weathers, random pools, and weights
        // (including weathers loaded from an existing save file!).
        public static void PurgeForsakenWeather()
        {
            try
            {
                var weathers = WeatherRegistry.WeatherManager.Weathers;
                if (weathers != null)
                {
                    foreach (var w in weathers)
                    {
                        if (w == null || !IsForsakenName(w.Name)) continue;
                        try
                        {
                            object cfgObj = w.Config;
                            if (cfgObj != null)
                            {
                                object defWeight = AccessTools.Field(cfgObj.GetType(), "DefaultWeight")?.GetValue(cfgObj)
                                                ?? AccessTools.Property(cfgObj.GetType(), "DefaultWeight")?.GetValue(cfgObj);
                                if (defWeight != null)
                                {
                                    AccessTools.PropertySetter(defWeight.GetType(), "Value")?.Invoke(defWeight, new object[] { 0 });
                                }
                            }
                        }
                        catch { }
                    }
                }

                var sor = StartOfRound.Instance;
                if (sor == null || sor.levels == null) return;

                int clearedCount = 0;
                foreach (var lvl in sor.levels)
                {
                    if (lvl == null) continue;

                    // Remove Forsaken from level.randomWeathers
                    if (lvl.randomWeathers != null && lvl.randomWeathers.Length > 0)
                    {
                        var filtered = new List<RandomWeatherWithVariables>(lvl.randomWeathers.Length);
                        bool removedAny = false;
                        foreach (var rw in lvl.randomWeathers)
                        {
                            if (rw == null) continue;
                            bool isForsaken = false;
                            try
                            {
                                var wObj = WeatherRegistry.WeatherManager.GetWeather(rw.weatherType);
                                if (wObj != null && IsForsakenName(wObj.Name)) isForsaken = true;
                            }
                            catch { }
                            if (!isForsaken && IsForsakenName(rw.weatherType.ToString())) isForsaken = true;

                            if (isForsaken)
                                removedAny = true;
                            else
                                filtered.Add(rw);
                        }
                        if (removedAny)
                        {
                            lvl.randomWeathers = filtered.ToArray();
                        }
                    }

                    // If current weather on this moon is Forsaken (e.g. restored from save file), clear it to None!
                    string curName = null;
                    try
                    {
                        var curW = WeatherRegistry.WeatherManager.GetCurrentWeather(lvl);
                        curName = curW != null ? curW.Name : lvl.currentWeather.ToString();
                    }
                    catch
                    {
                        curName = lvl.currentWeather.ToString();
                    }

                    if (IsForsakenName(curName))
                    {
                        lvl.currentWeather = LevelWeatherType.None;
                        try
                        {
                            if (WeatherRegistry.WeatherManager.CurrentWeathers != null && WeatherRegistry.WeatherManager.NoneWeather != null)
                            {
                                WeatherRegistry.WeatherManager.CurrentWeathers.SetWeather(lvl, WeatherRegistry.WeatherManager.NoneWeather);
                            }
                        }
                        catch { }
                        clearedCount++;
                    }
                }

                if (clearedCount > 0)
                {
                    try { WeatherRegistry.WeatherManager.CurrentWeathers?.Refresh(); } catch { }
                    CustomPatchesPlugin.Log.LogInfo($"[WeatherRegistryFix] Cleared Forsaken weather -> None on {clearedCount} moon(s).");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[WeatherRegistryFix] PurgeForsakenWeather warning: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(StartOfRound), "SetPlanetsWeather")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void StartOfRound_SetPlanetsWeather_Postfix()
        {
            PurgeForsakenWeather();
        }

        // 1. Ensure GetCurrentWeather never returns null, even if called before setup is finished
        [HarmonyPatch(typeof(WeatherRegistry.WeatherManager), "GetCurrentWeather")]
        [HarmonyPrefix]
        private static bool WeatherManager_GetCurrentWeather_Prefix(SelectableLevel level, ref WeatherRegistry.Weather __result)
        {
            if (level != null && WeatherRegistry.WeatherManager.CurrentWeathers != null)
            {
                try
                {
                    var w = WeatherRegistry.WeatherManager.CurrentWeathers.GetLevelWeather(level);
                    if (w != null)
                    {
                        __result = w;
                        return false;
                    }
                }
                catch { }
            }

            __result = WeatherRegistry.WeatherManager.NoneWeather;
            return false;
        }

        // 2. Ensure GetCurrentWeatherName never crashes with NullReferenceException
        [HarmonyPatch(typeof(WeatherRegistry.WeatherManager), "GetCurrentWeatherName")]
        [HarmonyPrefix]
        private static bool WeatherManager_GetCurrentWeatherName_Prefix(SelectableLevel level, bool ignoreOverride, ref string __result)
        {
            try
            {
                string overrideStr = WeatherRegistry.WeatherManager.WeatherDisplayOverride(level);
                if (!string.IsNullOrEmpty(overrideStr) && !ignoreOverride)
                {
                    if (IsForsakenName(overrideStr))
                    {
                        __result = "None";
                        return false;
                    }
                    __result = overrideStr;
                    return false;
                }

                var weather = WeatherRegistry.WeatherManager.GetCurrentWeather(level);
                if (weather != null && !string.IsNullOrEmpty(weather.Name))
                {
                    __result = IsForsakenName(weather.Name) ? "None" : weather.Name;
                    return false;
                }

                if (level != null)
                {
                    string raw = level.currentWeather.ToString();
                    __result = IsForsakenName(raw) ? "None" : raw;
                    return false;
                }
            }
            catch { }

            __result = "None";
            return false;
        }
    }
}
