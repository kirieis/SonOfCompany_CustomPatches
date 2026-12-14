using System;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    /// <summary>
    /// Dedicated fix for the Terminal Moons Catalogue after quitting to main menu and re-entering a save (Lobby #2+).
    /// Kept completely separate from Store patching in ItemRegistryPatches so Store logic remains untouched.
    ///
    /// Root causes fixed:
    /// 1. Dawn.Internal.TerminalPatches.<HideResults>b__6_6 throws NullReferenceException inside Terminal.TextPostProcess
    ///    whenever a runtime-cloned Item (such as Execution Bullet) has no DawnItemInfo, aborting TextPostProcess before
    ///    [companyBuyingPercent] and [planetTime] are substituted.
    /// 2. Dawn.Internal.TerminalRefs caches static MoonCatalogueNode / _instance from Lobby #1; if MoonCatalogueNode
    ///    no longer matches the active moons keyword node on Lobby #2, Dawn.MoonRegistrationHandler.DynamicMoonCatalogue
    ///    skips rendering all modded moons.
    /// 3. LethalLevelLoader.TerminalManager and LethalMoonUnlocks skip or miss Terminal re-binding on Lobby #2.
    /// </summary>
    [HarmonyPatch]
    public static class MoonsCatalogueFixPatches
    {
        private static bool _dynamicPatched = false;
        private static MethodInfo _miGetDawnInfo = null;

        private static Type _tDawnTerminalRefs = null;
        private static FieldInfo _fDawnTerminalInstance = null;
        private static PropertyInfo _pDawnTerminalInstance = null;
        private static PropertyInfo _pDawnMoonCatalogueNode = null;
        private static PropertyInfo _pDawnMoonsKeyword = null;

        private static Type _tLLLPatches = null;
        private static PropertyInfo _pLLLTerminal = null;
        private static Type _tLLLTerminalManager = null;
        private static MethodInfo _miLLLCacheRefs = null;
        private static MethodInfo _miLLLGetMoonsText = null;

        private static Type _tLMUUnlockManager = null;
        private static PropertyInfo _pLMUInstance = null;
        private static PropertyInfo _pLMUTerminal = null;
        private static MethodInfo _miLMUTerminalStartPatch = null;

        private static bool _refsResolved = false;

        private static void EnsureReflectionCached()
        {
            if (_refsResolved) return;
            _refsResolved = true;

            try
            {
                _tDawnTerminalRefs = AccessTools.TypeByName("Dawn.Internal.TerminalRefs");
                if (_tDawnTerminalRefs != null)
                {
                    _fDawnTerminalInstance = AccessTools.Field(_tDawnTerminalRefs, "_instance");
                    _pDawnTerminalInstance = AccessTools.Property(_tDawnTerminalRefs, "Instance");
                    _pDawnMoonCatalogueNode = AccessTools.Property(_tDawnTerminalRefs, "MoonCatalogueNode");
                    _pDawnMoonsKeyword = AccessTools.Property(_tDawnTerminalRefs, "MoonsKeyword");
                }
            }
            catch { }

            try
            {
                _tLLLPatches = AccessTools.TypeByName("LethalLevelLoader.Patches");
                if (_tLLLPatches != null)
                {
                    _pLLLTerminal = AccessTools.Property(_tLLLPatches, "Terminal");
                }
                _tLLLTerminalManager = AccessTools.TypeByName("LethalLevelLoader.TerminalManager");
                if (_tLLLTerminalManager != null)
                {
                    _miLLLCacheRefs = AccessTools.Method(_tLLLTerminalManager, "CacheTerminalReferences");
                    _miLLLGetMoonsText = AccessTools.Method(_tLLLTerminalManager, "GetMoonsTerminalText");
                }
            }
            catch { }

            try
            {
                _tLMUUnlockManager = AccessTools.TypeByName("LethalMoonUnlocks.UnlockManager");
                if (_tLMUUnlockManager != null)
                {
                    _pLMUInstance = AccessTools.Property(_tLMUUnlockManager, "Instance");
                    _pLMUTerminal = AccessTools.Property(_tLMUUnlockManager, "Terminal");
                }
                Type tLMUTermPatch = AccessTools.TypeByName("LethalMoonUnlocks.Patches.TerminalPatch");
                if (tLMUTermPatch != null)
                {
                    _miLMUTerminalStartPatch = AccessTools.Method(tLMUTermPatch, "TerminalStartPatch");
                }
            }
            catch { }
        }

        public static void ApplyPatches(Harmony harmony)
        {
            if (_dynamicPatched || harmony == null) return;
            _dynamicPatched = true;

            try
            {
                Type itemExtType = AccessTools.TypeByName("Dawn.ItemExtensions");
                if (itemExtType != null)
                {
                    _miGetDawnInfo = AccessTools.Method(itemExtType, "GetDawnInfo", new Type[] { typeof(Item) });
                }

                Type dawnTermPatches = AccessTools.TypeByName("Dawn.Internal.TerminalPatches");
                if (dawnTermPatches != null)
                {
                    foreach (var nt in dawnTermPatches.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        foreach (var m in nt.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                        {
                            if (m.Name.Contains("<HideResults>") && m.ReturnType == typeof(bool))
                            {
                                var pars = m.GetParameters();
                                if (pars.Length == 1 && pars[0].ParameterType == typeof(Item))
                                {
                                    harmony.Patch(
                                        m,
                                        prefix: new HarmonyMethod(typeof(MoonsCatalogueFixPatches), nameof(DawnHideResults_Item_Prefix)),
                                        finalizer: new HarmonyMethod(typeof(MoonsCatalogueFixPatches), nameof(DawnHideResults_Finalizer))
                                    );
                                    CustomPatchesPlugin.Log.LogInfo($"[MoonsFix] Patched DawnLib {nt.Name}.{m.Name} against null DawnItemInfo.");
                                }
                                else if (pars.Length == 1 && pars[0].ParameterType == typeof(TerminalNode))
                                {
                                    harmony.Patch(
                                        m,
                                        finalizer: new HarmonyMethod(typeof(MoonsCatalogueFixPatches), nameof(DawnHideResults_Finalizer))
                                    );
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] Failed to patch DawnLib HideResults lambda: {ex.Message}");
            }

            // Guard MrovLib.ContentManager.Init so a missing buy/confirm node pair on Lobby #2+
            // never aborts Terminal.Start() (which previously blocked WeatherRegistry.StartupManager.Init,
            // LethalMoonUnlocks.TerminalStartPatch, ItemRegistryPatches, and MoonsCatalogueFixPatches).
            try
            {
                Type mrovContentMgr = AccessTools.TypeByName("MrovLib.ContentManager");
                MethodInfo mrovInit = mrovContentMgr != null ? AccessTools.Method(mrovContentMgr, "Init", new Type[] { typeof(Terminal) }) : null;
                if (mrovInit != null)
                {
                    harmony.Patch(
                        mrovInit,
                        finalizer: new HarmonyMethod(typeof(MoonsCatalogueFixPatches), nameof(MrovContentManager_Init_Finalizer))
                    );
                    CustomPatchesPlugin.Log.LogInfo("[MoonsFix] Patched MrovLib.ContentManager.Init with Terminal.Start abort guard.");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] Failed to patch MrovLib.ContentManager.Init: {ex.Message}");
            }

            // Guard Dawn.DawnMoonInfo.GetCurrentWeather against out-of-range TimeOfDay.effects indices
            // so DynamicMoonCatalogue never throws IndexOutOfRangeException and breaks [planetTime] / [companyBuyingPercent].
            try
            {
                Type dawnMoonInfoType = AccessTools.TypeByName("Dawn.DawnMoonInfo");
                MethodInfo getCurrentWeather = dawnMoonInfoType != null ? AccessTools.Method(dawnMoonInfoType, "GetCurrentWeather") : null;
                if (getCurrentWeather != null)
                {
                    harmony.Patch(
                        getCurrentWeather,
                        prefix: new HarmonyMethod(typeof(MoonsCatalogueFixPatches), nameof(DawnMoonInfo_GetCurrentWeather_Prefix)),
                        finalizer: new HarmonyMethod(typeof(MoonsCatalogueFixPatches), nameof(DawnMoonInfo_GetCurrentWeather_Finalizer))
                    );
                    CustomPatchesPlugin.Log.LogInfo("[MoonsFix] Patched Dawn.DawnMoonInfo.GetCurrentWeather with bounds guard.");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] Failed to patch DawnMoonInfo.GetCurrentWeather: {ex.Message}");
            }

            // Guard LethalLevelLoader.TerminalManager.RefreshMoonsCataloguePage against uncaught exceptions
            // so Terminal.LoadNewNode Postfix chain never aborts before fallback runs.
            try
            {
                Type lllTermMgr = AccessTools.TypeByName("LethalLevelLoader.TerminalManager");
                MethodInfo refreshMoons = lllTermMgr != null ? AccessTools.Method(lllTermMgr, "RefreshMoonsCataloguePage") : null;
                if (refreshMoons != null)
                {
                    harmony.Patch(
                        refreshMoons,
                        finalizer: new HarmonyMethod(typeof(MoonsCatalogueFixPatches), nameof(LLL_RefreshMoonsCataloguePage_Finalizer))
                    );
                    CustomPatchesPlugin.Log.LogInfo("[MoonsFix] Patched LethalLevelLoader.TerminalManager.RefreshMoonsCataloguePage with finalizer.");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] Failed to patch LLL RefreshMoonsCataloguePage: {ex.Message}");
            }

            // Guard WeatherRegistry StartOfRoundDisablePatch against NRE on lobby disconnect when effects are already destroyed.
            try
            {
                Type wrDisable = AccessTools.TypeByName("WeatherRegistry.Patches.StartOfRoundDisablePatch");
                MethodInfo disableWeathers = wrDisable != null ? AccessTools.Method(wrDisable, "DisableWeathersPatch") : null;
                if (disableWeathers != null)
                {
                    harmony.Patch(
                        disableWeathers,
                        finalizer: new HarmonyMethod(typeof(MoonsCatalogueFixPatches), nameof(SuppressException_Finalizer))
                    );
                    CustomPatchesPlugin.Log.LogInfo("[MoonsFix] Patched WeatherRegistry.DisableWeathersPatch with disconnect finalizer.");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] Failed to patch WeatherRegistry.DisableWeathersPatch: {ex.Message}");
            }
        }

        private static Exception MrovContentManager_Init_Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] Caught MrovLib.ContentManager.Init error on Lobby reload (preventing Terminal.Start abort): {__exception.Message}");
                try
                {
                    Type mrovContentMgr = AccessTools.TypeByName("MrovLib.ContentManager");
                    PropertyInfo isInitProp = mrovContentMgr != null ? AccessTools.Property(mrovContentMgr, "IsInitialized") : null;
                    MethodInfo setter = isInitProp?.GetSetMethod(true);
                    setter?.Invoke(null, new object[] { true });
                }
                catch { }
            }
            return null;
        }

        private static PropertyInfo _pDawnMoonLevel = null;

        private static bool DawnMoonInfo_GetCurrentWeather_Prefix(object __instance, ref object __result)
        {
            try
            {
                if (__instance == null)
                {
                    __result = null;
                    return false;
                }
                if (_pDawnMoonLevel == null)
                {
                    _pDawnMoonLevel = AccessTools.Property(__instance.GetType(), "Level");
                }
                var lvl = _pDawnMoonLevel?.GetValue(__instance) as SelectableLevel;
                if (lvl == null)
                {
                    __result = null;
                    return false;
                }
                int weatherIdx = (int)lvl.currentWeather;
                if (weatherIdx == -1)
                {
                    __result = null;
                    return false;
                }
                var tod = TimeOfDay.Instance;
                if (tod == null || tod.effects == null || weatherIdx < 0 || weatherIdx >= tod.effects.Length || tod.effects[weatherIdx] == null)
                {
                    __result = null;
                    return false;
                }
            }
            catch
            {
                __result = null;
                return false;
            }
            return true;
        }

        private static Exception DawnMoonInfo_GetCurrentWeather_Finalizer(Exception __exception, ref object __result)
        {
            if (__exception != null)
            {
                __result = null;
                return null;
            }
            return null;
        }

        private static Exception LLL_RefreshMoonsCataloguePage_Finalizer(Exception __exception, ref bool __result)
        {
            if (__exception != null)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] Caught LLL RefreshMoonsCataloguePage error: {__exception.Message}");
                __result = true;
                return null;
            }
            return null;
        }

        private static Exception SuppressException_Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                return null;
            }
            return null;
        }

        // Prevent NullReferenceException on runtime items (like Execution Bullet) that have no DawnItemInfo
        private static bool DawnHideResults_Item_Prefix(Item item, ref bool __result)
        {
            if (item == null)
            {
                __result = false;
                return false;
            }
            if (_miGetDawnInfo != null)
            {
                try
                {
                    object info = _miGetDawnInfo.Invoke(null, new object[] { item });
                    if (info == null)
                    {
                        __result = true; // Keep item visible and skip null dereference
                        return false;
                    }
                }
                catch
                {
                    __result = true;
                    return false;
                }
            }
            return true;
        }

        private static Exception DawnHideResults_Finalizer(Exception __exception, ref bool __result)
        {
            if (__exception != null)
            {
                __result = true;
                return null;
            }
            return null;
        }

        private static void RefreshTerminalMoonBindings(Terminal terminal)
        {
            if (terminal == null) return;
            EnsureReflectionCached();

            // 1. Refresh DawnLib TerminalRefs so MoonCatalogueNode points to the active moons node on Lobby #2+
            try
            {
                if (_tDawnTerminalRefs != null)
                {
                    _fDawnTerminalInstance?.SetValue(null, null);
                    _ = _pDawnTerminalInstance?.GetValue(null);

                    if (terminal.terminalNodes != null && terminal.terminalNodes.allKeywords != null)
                    {
                        TerminalKeyword moonsKw = Array.Find(terminal.terminalNodes.allKeywords,
                            k => k != null && string.Equals(k.word, "moons", StringComparison.OrdinalIgnoreCase));
                        if (moonsKw != null)
                        {
                            _pDawnMoonsKeyword?.SetValue(null, moonsKw);
                            if (moonsKw.specialKeywordResult != null)
                            {
                                _pDawnMoonCatalogueNode?.SetValue(null, moonsKw.specialKeywordResult);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] DawnLib TerminalRefs refresh warning: {ex.Message}");
            }

            // 2. Refresh LethalLevelLoader TerminalManager references on Lobby #2+
            try
            {
                if (_pLLLTerminal != null && _pLLLTerminal.CanWrite)
                {
                    _pLLLTerminal.SetValue(null, terminal);
                }
                _miLLLCacheRefs?.Invoke(null, null);
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] LLL CacheTerminalReferences warning: {ex.Message}");
            }

            // 3. Ensure LethalMoonUnlocks booted for this Terminal instance
            try
            {
                if (_pLMUInstance != null && _pLMUTerminal != null && _miLMUTerminalStartPatch != null)
                {
                    object lmuInst = _pLMUInstance.GetValue(null);
                    if (lmuInst != null)
                    {
                        var boundTerm = _pLMUTerminal.GetValue(lmuInst) as Terminal;
                        if (boundTerm == null || boundTerm != terminal)
                        {
                            object[] args = new object[] { terminal };
                            _miLMUTerminalStartPatch.Invoke(null, args);
                            CustomPatchesPlugin.Log.LogInfo("[MoonsFix] Re-initialized LethalMoonUnlocks for new Terminal instance.");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] LMU re-init warning: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(Terminal), "Start")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Terminal_Start_MoonsFix_Postfix(Terminal __instance)
        {
            if (__instance == null) return;

            // If WeatherRegistry setup somehow still did not finish, force StartupManager.Init now
            try
            {
                if (!WeatherRegistry.WeatherManager.IsSetupFinished)
                {
                    Type startupType = AccessTools.TypeByName("WeatherRegistry.Managers.StartupManager");
                    MethodInfo initMethod = startupType != null ? AccessTools.Method(startupType, "Init") : null;
                    if (initMethod != null)
                    {
                        var pars = initMethod.GetParameters();
                        initMethod.Invoke(null, pars.Length == 1 ? new object[] { __instance } : null);
                        CustomPatchesPlugin.Log.LogInfo("[MoonsFix] Invoked WeatherRegistry StartupManager.Init fallback on Terminal.Start.");
                    }
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] WeatherRegistry fallback init warning: {ex.Message}");
            }

            WeatherRegistryPatches.PurgeForsakenWeather();
            RefreshTerminalMoonBindings(__instance);
        }

        // Before loading the moons node, ensure DawnLib's MoonCatalogueNode matches `node` so DynamicMoonCatalogue always runs
        [HarmonyPatch(typeof(Terminal), "LoadNewNode")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static void Terminal_LoadNewNode_MoonsPrefix(Terminal __instance, TerminalNode node)
        {
            if (__instance == null || node == null || string.IsNullOrEmpty(node.displayText)) return;
            if (!node.displayText.Contains("Welcome to the exomoons catalogue") && !node.displayText.Contains("[planetTime]"))
                return;

            EnsureReflectionCached();
            try
            {
                if (_pDawnMoonCatalogueNode != null)
                {
                    var currentCat = _pDawnMoonCatalogueNode.GetValue(null) as TerminalNode;
                    if (currentCat != node)
                    {
                        _pDawnMoonCatalogueNode.SetValue(null, node);
                    }
                }
            }
            catch { }
        }

        // Safety fallback ONLY for moons catalogue / [planetTime] / [companyBuyingPercent]
        [HarmonyPatch(typeof(Terminal), "LoadNewNode")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Terminal_LoadNewNode_MoonsPostfix(Terminal __instance, TerminalNode node)
        {
            if (__instance == null || string.IsNullOrEmpty(__instance.currentText)) return;

            bool hasPlanetTime = __instance.currentText.Contains("[planetTime]");
            bool hasCompanyPct = __instance.currentText.Contains("[companyBuyingPercent]");
            if (!hasPlanetTime && !hasCompanyPct) return;

            try
            {
                EnsureReflectionCached();

                // If the moons page fell back to the raw 9-moon vanilla template (still has [planetTime]),
                // rebuild the full modded moons list from StartOfRound.Instance.levels / LLL if possible!
                if (hasPlanetTime && __instance.currentText.Contains("Welcome to the exomoons catalogue"))
                {
                    string rebuilt = TryBuildFullMoonsCatalogueText(__instance);
                    if (!string.IsNullOrEmpty(rebuilt))
                    {
                        __instance.currentText = rebuilt;
                        hasPlanetTime = __instance.currentText.Contains("[planetTime]");
                        hasCompanyPct = __instance.currentText.Contains("[companyBuyingPercent]");
                    }
                }

                if (hasCompanyPct && StartOfRound.Instance != null)
                {
                    int pct = Mathf.RoundToInt(StartOfRound.Instance.companyBuyingRate * 100f);
                    __instance.currentText = __instance.currentText.Replace("[companyBuyingPercent]", $"{pct}%");
                }

                if (hasPlanetTime)
                {
                    __instance.currentText = SubstitutePlanetTimePerLine(__instance.currentText, __instance);
                }

                if (__instance.screenText != null)
                {
                    __instance.screenText.text = __instance.currentText;
                }
                CustomPatchesPlugin.Log.LogInfo("[MoonsFix] Applied moons catalogue fallback substitution cleanly.");
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[MoonsFix] Terminal_LoadNewNode_MoonsPostfix warning: {ex.Message}");
            }
        }

        private static string TryBuildFullMoonsCatalogueText(Terminal terminal)
        {
            // First try LethalLevelLoader.TerminalManager.GetMoonsTerminalText()
            try
            {
                if (_miLLLGetMoonsText != null)
                {
                    string lllListings = _miLLLGetMoonsText.Invoke(null, null) as string;
                    if (!string.IsNullOrWhiteSpace(lllListings) && !lllListings.Contains("[planetTime]"))
                    {
                        int pct = StartOfRound.Instance != null ? Mathf.RoundToInt(StartOfRound.Instance.companyBuyingRate * 100f) : 100;
                        var sb = new StringBuilder();
                        sb.AppendLine();
                        sb.AppendLine("Welcome to the exomoons catalogue.");
                        sb.AppendLine("To route the autopilot to a moon, use the word ROUTE.");
                        sb.AppendLine("To learn about any moon, use INFO.");
                        sb.AppendLine("____________________________");
                        sb.AppendLine();
                        sb.AppendLine($"* The Company building   //   Buying at {pct}%.");
                        sb.AppendLine();
                        sb.Append(lllListings.Trim());
                        sb.AppendLine();
                        sb.AppendLine();
                        return sb.ToString();
                    }
                }
            }
            catch { }

            // Next, build directly from StartOfRound.Instance.levels (respecting DawnLib / LMU visibility if available)
            try
            {
                var sor = StartOfRound.Instance;
                if (sor == null || sor.levels == null || sor.levels.Length == 0) return null;

                int pct = Mathf.RoundToInt(sor.companyBuyingRate * 100f);
                var sb = new StringBuilder();
                sb.AppendLine();
                sb.AppendLine("Welcome to the exomoons catalogue.");
                sb.AppendLine("To route the autopilot to a moon, use the word ROUTE.");
                sb.AppendLine("To learn about any moon, use INFO.");
                sb.AppendLine("____________________________");
                sb.AppendLine();
                sb.AppendLine($"* The Company building   //   Buying at {pct}%.");
                sb.AppendLine();

                int inGroup = 0;
                foreach (var lvl in sor.levels)
                {
                    if (lvl == null || string.IsNullOrWhiteSpace(lvl.PlanetName)) continue;
                    string pName = lvl.PlanetName.Trim();
                    if (pName.IndexOf("Gordion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pName.IndexOf("Company", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pName.IndexOf("Liquidation", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;

                    // Strip leading digits (e.g. "41 Experimentation" -> "Experimentation")
                    string displayName = StripLeadingNumber(pName);
                    string weatherStr = GetSafeMoonWeatherDisplay(lvl);
                    if (!string.IsNullOrEmpty(weatherStr))
                        sb.AppendLine($"* {displayName} ({weatherStr})");
                    else
                        sb.AppendLine($"* {displayName}");

                    inGroup++;
                    if (inGroup >= 3)
                    {
                        sb.AppendLine();
                        inGroup = 0;
                    }
                }
                sb.AppendLine();
                return sb.ToString();
            }
            catch
            {
                return null;
            }
        }

        private static string StripLeadingNumber(string planetName)
        {
            if (string.IsNullOrEmpty(planetName)) return "";
            int idx = 0;
            while (idx < planetName.Length && (char.IsDigit(planetName[idx]) || planetName[idx] == '-'))
                idx++;
            if (idx > 0 && idx < planetName.Length && planetName[idx] == ' ')
                return planetName.Substring(idx + 1).Trim();
            return planetName.Trim();
        }

        private static string GetSafeMoonWeatherDisplay(SelectableLevel lvl)
        {
            if (lvl == null) return "";
            try
            {
                string w = WeatherRegistry.WeatherManager.GetCurrentWeatherName(lvl, false);
                if (!string.IsNullOrWhiteSpace(w) &&
                    !w.Equals("None", StringComparison.OrdinalIgnoreCase) &&
                    w.IndexOf("Forsaken", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return w.Trim();
                }
            }
            catch { }

            if (lvl.currentWeather != LevelWeatherType.None)
            {
                string raw = lvl.currentWeather.ToString();
                if (raw.IndexOf("Forsaken", StringComparison.OrdinalIgnoreCase) < 0)
                    return raw;
            }
            return "";
        }

        private static string SubstitutePlanetTimePerLine(string text, Terminal terminal)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || sor.levels == null) return text.Replace("[planetTime]", "");

            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (!lines[i].Contains("[planetTime]")) continue;
                string replacement = "";
                foreach (var lvl in sor.levels)
                {
                    if (lvl == null || string.IsNullOrEmpty(lvl.PlanetName)) continue;
                    string clean = StripLeadingNumber(lvl.PlanetName);
                    if (!string.IsNullOrEmpty(clean) && lines[i].IndexOf(clean, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string w = GetSafeMoonWeatherDisplay(lvl);
                        if (!string.IsNullOrEmpty(w)) replacement = $"({w})";
                        break;
                    }
                }
                lines[i] = lines[i].Replace("[planetTime]", replacement).Replace("  ", " ");
            }
            return string.Join("\n", lines);
        }
    }
}
