using System;
using System.Collections.Generic;
using HarmonyLib;
using PiggyVarietyMod.Patches;
using Unity.Netcode;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    /// <summary>
    /// Pre-loads purchased weapons delivered via ItemDropship:
    /// - Purchased Revolver arrives with 6 bullets loaded (full cylinder).
    /// - Purchased M16A Rifle arrives with 30 bullets loaded plus 1 bonus Magazine spawned at the dropship.
    /// </summary>
    [HarmonyPatch]
    public static class DropshipAmmoPatches
    {
        private static readonly HashSet<int> _existingRevolverIds = new HashSet<int>();
        private static readonly HashSet<int> _existingM4Ids = new HashSet<int>();
        private static Item _cachedMagazineItem = null;

        private static Item FindMagazineItem()
        {
            if (_cachedMagazineItem != null) return _cachedMagazineItem;
            foreach (var it in Resources.FindObjectsOfTypeAll<Item>())
            {
                if (it == null || it.spawnPrefab == null || string.IsNullOrEmpty(it.itemName)) continue;
                string n = it.itemName.ToLowerInvariant();
                if (n == "magazine" || (n.Contains("rifle") && n.Contains("mag")) || (n.Contains("m4") && n.Contains("mag")))
                {
                    _cachedMagazineItem = it;
                    return it;
                }
            }
            return null;
        }

        [HarmonyPatch(typeof(ItemDropship), "OpenShipDoorsOnServer")]
        [HarmonyPrefix]
        private static void OpenShipDoorsOnServer_Prefix(ItemDropship __instance)
        {
            _existingRevolverIds.Clear();
            _existingM4Ids.Clear();

            foreach (var rev in UnityEngine.Object.FindObjectsOfType<RevolverItem>())
            {
                if (rev != null) _existingRevolverIds.Add(rev.GetInstanceID());
            }
            foreach (var m4 in UnityEngine.Object.FindObjectsOfType<M4Item>())
            {
                if (m4 != null) _existingM4Ids.Add(m4.GetInstanceID());
            }
        }

        [HarmonyPatch(typeof(ItemDropship), "OpenShipDoorsOnServer")]
        [HarmonyPostfix]
        private static void OpenShipDoorsOnServer_Postfix(ItemDropship __instance)
        {
            if (__instance == null || !__instance.IsServer) return;

            try
            {
                int newRifleCount = 0;
                foreach (var rev in UnityEngine.Object.FindObjectsOfType<RevolverItem>())
                {
                    if (rev == null || _existingRevolverIds.Contains(rev.GetInstanceID())) continue;
                    if (PiggyPatches.IsBrokenRevolver(rev)) continue;

                    rev.ammosLoaded = 6;
                    CustomPatchesPlugin.Log.LogInfo("[DropshipAmmo] Pre-loaded purchased Revolver with 6 bullets.");
                }

                foreach (var m4 in UnityEngine.Object.FindObjectsOfType<M4Item>())
                {
                    if (m4 == null || _existingM4Ids.Contains(m4.GetInstanceID())) continue;

                    m4.ammosLoaded = 30;
                    newRifleCount++;
                    CustomPatchesPlugin.Log.LogInfo("[DropshipAmmo] Pre-loaded purchased M16A Rifle with 30 bullets.");
                }

                if (newRifleCount > 0)
                {
                    Item magItem = FindMagazineItem();
                    if (magItem != null && magItem.spawnPrefab != null)
                    {
                        Vector3 basePos = (__instance.itemSpawnPositions != null && __instance.itemSpawnPositions.Length > 0 && __instance.itemSpawnPositions[0] != null)
                            ? __instance.itemSpawnPositions[0].position
                            : __instance.transform.position;

                        for (int i = 0; i < newRifleCount; i++)
                        {
                            Vector3 spawnPos = basePos + new Vector3(0.15f * i, 0.25f, 0.15f * i);
                            GameObject magObj = UnityEngine.Object.Instantiate(magItem.spawnPrefab, spawnPos, Quaternion.identity);
                            var netObj = magObj.GetComponent<NetworkObject>();
                            if (netObj != null)
                            {
                                netObj.Spawn();
                            }
                            CustomPatchesPlugin.Log.LogInfo("[DropshipAmmo] Spawned 1 bonus Magazine with purchased M16A Rifle.");
                        }
                    }
                    else
                    {
                        CustomPatchesPlugin.Log.LogWarning("[DropshipAmmo] Could not find Magazine item prefab to spawn bonus magazine.");
                    }
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[DropshipAmmo] OpenShipDoorsOnServer_Postfix error: {ex}");
            }
            finally
            {
                _existingRevolverIds.Clear();
                _existingM4Ids.Clear();
            }
        }

        // Client-side sync: if a newly spawned Revolver/M4 appears right next to an already-landed ItemDropship,
        // initialize its loaded ammo count on the client as well so HUD/inspect UI stays in sync.
        [HarmonyPatch(typeof(RevolverItem), "Start")]
        [HarmonyPostfix]
        private static void RevolverItem_Start_Postfix(RevolverItem __instance)
        {
            if (__instance == null || PiggyPatches.IsBrokenRevolver(__instance)) return;
            try
            {
                var dropship = UnityEngine.Object.FindObjectOfType<ItemDropship>();
                if (dropship != null && dropship.shipLanded && Vector3.Distance(__instance.transform.position, dropship.transform.position) < 8f)
                {
                    if (__instance.ammosLoaded < 6)
                    {
                        __instance.ammosLoaded = 6;
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(M4Item), "Start")]
        [HarmonyPostfix]
        private static void M4Item_Start_Postfix(M4Item __instance)
        {
            if (__instance == null) return;
            try
            {
                var dropship = UnityEngine.Object.FindObjectOfType<ItemDropship>();
                if (dropship != null && dropship.shipLanded && Vector3.Distance(__instance.transform.position, dropship.transform.position) < 8f)
                {
                    if (__instance.ammosLoaded < 30)
                    {
                        __instance.ammosLoaded = 30;
                    }
                }
            }
            catch { }
        }
    }
}
