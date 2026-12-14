using System;
using HarmonyLib;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    /// <summary>
    /// Ensures spawned Landmine objects always have active child GameObjects, enabled Renderers,
    /// and valid non-error Materials/Shaders so mines never appear invisible in interiors.
    /// </summary>
    [HarmonyPatch]
    public static class LandmineVisibilityFixPatches
    {
        [HarmonyPatch(typeof(Landmine), "Start")]
        [HarmonyPostfix]
        private static void Landmine_Start_Postfix(Landmine __instance)
        {
            if (__instance == null) return;
            try
            {
                var renderers = __instance.GetComponentsInChildren<Renderer>(true);
                foreach (var r in renderers)
                {
                    if (r == null) continue;
                    if (!r.gameObject.activeSelf)
                    {
                        r.gameObject.SetActive(true);
                    }
                    if (!r.enabled)
                    {
                        r.enabled = true;
                    }

                    // Ensure valid material/shader if missing or error shader
                    var mats = r.sharedMaterials;
                    bool needsFix = mats == null || mats.Length == 0;
                    if (!needsFix)
                    {
                        foreach (var m in mats)
                        {
                            if (m == null || m.shader == null || m.shader.name == "Hidden/InternalErrorShader")
                            {
                                needsFix = true;
                                break;
                            }
                        }
                    }

                    if (needsFix)
                    {
                        var shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
                        if (shader != null)
                        {
                            var fallbackMat = new Material(shader);
                            fallbackMat.color = new Color(0.35f, 0.35f, 0.35f, 1f);
                            r.sharedMaterial = fallbackMat;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[LandmineFix] Error in Landmine_Start_Postfix: {ex.Message}");
            }
        }
    }
}
