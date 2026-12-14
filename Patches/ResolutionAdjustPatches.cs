using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    /// <summary>
    /// Customizes Miles.ResolutionAdjust's Pixel Resolution dropdown:
    /// - Inserts a 1070x647 (Mid) preset between Vanilla (860x520) and HD (1280x774).
    /// - Caps maximum selectable resolution at Full HD (1920x1161) and removes options wider than 1920px.
    /// </summary>
    [HarmonyPatch]
    public static class ResolutionAdjustPatches
    {
        private const int MidResolutionWidth = 1070;
        private const int MidResolutionHeight = 647;
        private const int MaxResolutionWidth = 1920;
        private static ConfigEntry<int> _widthConfigEntry;
        private static bool _configSearched = false;

        private static ConfigEntry<int> GetResolutionAdjustWidthConfig()
        {
            if (_configSearched) return _widthConfigEntry;
            _configSearched = true;
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (asm.GetName().Name.IndexOf("ResolutionAdjust", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException rtle) { types = rtle.Types; }
                    if (types == null) continue;

                    foreach (var t in types)
                    {
                        if (t == null) continue;
                        foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                        {
                            if (typeof(ConfigEntry<int>).IsAssignableFrom(f.FieldType))
                            {
                                var cfg = f.GetValue(null) as ConfigEntry<int>;
                                if (cfg != null)
                                {
                                    _widthConfigEntry = cfg;
                                    if (cfg.Value > MaxResolutionWidth)
                                    {
                                        cfg.Value = MaxResolutionWidth;
                                    }
                                    return _widthConfigEntry;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        [HarmonyPatch(typeof(TMP_Dropdown), "Show")]
        [HarmonyPrefix]
        private static void TMP_Dropdown_Show_Prefix(TMP_Dropdown __instance)
        {
            if (__instance == null || __instance.options == null || __instance.options.Count == 0) return;

            try
            {
                bool hasVanilla = false;
                bool has720p = false;
                foreach (var opt in __instance.options)
                {
                    if (opt == null || string.IsNullOrEmpty(opt.text)) continue;
                    if (opt.text.StartsWith("860x", StringComparison.OrdinalIgnoreCase)) hasVanilla = true;
                    if (opt.text.StartsWith("1280x", StringComparison.OrdinalIgnoreCase)) has720p = true;
                }

                if (!hasVanilla || !has720p) return;

                GetResolutionAdjustWidthConfig();

                // 1. Remove any resolution wider than Full HD (1920)
                __instance.options.RemoveAll(opt =>
                {
                    if (opt == null || string.IsNullOrEmpty(opt.text)) return false;
                    var m = Regex.Match(opt.text, @"^(\d+)x\d+");
                    if (m.Success && int.TryParse(m.Groups[1].Value, out int w))
                    {
                        return w > MaxResolutionWidth;
                    }
                    return false;
                });

                // 2. Insert 1070x647 between 1280x774 (720p) and 860x520 (Vanilla) if not already present
                bool hasMid = __instance.options.Exists(o => o != null && o.text != null && o.text.StartsWith($"{MidResolutionWidth}x"));
                if (!hasMid)
                {
                    int insertIdx = __instance.options.FindIndex(o => o != null && o.text != null && o.text.StartsWith("860x"));
                    if (insertIdx < 0) insertIdx = __instance.options.Count;
                    __instance.options.Insert(insertIdx, new TMP_Dropdown.OptionData($"{MidResolutionWidth}x{MidResolutionHeight} (Mid)"));
                }

                // 3. Hook value changed to apply exact parsed width to ResolutionAdjust config
                __instance.onValueChanged.RemoveListener(OnResolutionDropdownChanged);
                __instance.onValueChanged.AddListener(OnResolutionDropdownChanged);

                // Keep selected value in bounds
                if (__instance.value >= __instance.options.Count)
                {
                    __instance.SetValueWithoutNotify(Mathf.Max(0, __instance.options.Count - 1));
                }
                __instance.RefreshShownValue();
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[ResolutionAdjustFix] TMP_Dropdown_Show_Prefix error: {ex.Message}");
            }
        }

        private static void OnResolutionDropdownChanged(int index)
        {
            try
            {
                var dropdowns = UnityEngine.Object.FindObjectsOfType<TMP_Dropdown>(true);
                foreach (var dd in dropdowns)
                {
                    if (dd == null || dd.options == null || index < 0 || index >= dd.options.Count) continue;
                    string txt = dd.options[index]?.text;
                    if (string.IsNullOrEmpty(txt)) continue;
                    if (!dd.options.Exists(o => o != null && o.text != null && o.text.StartsWith("860x"))) continue;

                    var m = Regex.Match(txt, @"^(\d+)x(\d+)");
                    if (m.Success && int.TryParse(m.Groups[1].Value, out int w) && int.TryParse(m.Groups[2].Value, out int h))
                    {
                        w = Mathf.Min(w, MaxResolutionWidth);
                        var cfg = GetResolutionAdjustWidthConfig();
                        if (cfg != null)
                        {
                            cfg.Value = w;
                        }
                        if (GameNetworkManager.Instance != null && GameNetworkManager.Instance.localPlayerController == null)
                        {
                            // Apply immediately if in menu; ResolutionAdjust also reads Width config
                            Screen.SetResolution(w, h, Screen.fullScreenMode);
                        }
                        CustomPatchesPlugin.Log.LogInfo($"[ResolutionAdjustFix] Applied Pixel Resolution {w}x{h}.");
                        break;
                    }
                }
            }
            catch { }
        }
    }
}
