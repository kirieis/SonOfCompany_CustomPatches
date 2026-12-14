using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using PiggyVarietyMod.Patches;
using Unity.Netcode;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    /// <summary>
    /// Cho phép cất Magazine (Rifle) và Revolver Bullet (trừ Execution Bullet) vào Utility Belt (BeltBagItem),
    /// đồng thời cho phép Revolver và M16A Rifle reload trực tiếp từ đạn/băng đạn nằm trong Utility Belt.
    /// </summary>
    [HarmonyPatch]
    public static class UtilityBeltAmmoPatches
    {
        private class PendingBeltAmmo
        {
            public BeltBagItem Bag;
            public GrabbableObject Ammo;
            public int BagSlot;
        }

        private static readonly Dictionary<object, PendingBeltAmmo> _pendingAmmo = new Dictionary<object, PendingBeltAmmo>();

        public static bool IsStandardRevolverBullet(GrabbableObject item)
        {
            if (item == null || item.itemProperties == null) return false;
            if (PiggyPatches.IsExecutionBullet(item)) return false;
            string n = item.itemProperties.itemName?.ToLower() ?? "";
            return (n.Contains("revolver") && n.Contains("ammo")) || n == "revolver bullet" || n == "bullet";
        }

        public static bool IsRifleMagazine(GrabbableObject item)
        {
            if (item == null || item.itemProperties == null) return false;
            string n = item.itemProperties.itemName?.ToLower() ?? "";
            return n.Contains("magazine") || n == "mag";
        }

        public static bool IsAllowedAmmoForBelt(GrabbableObject item)
        {
            return IsStandardRevolverBullet(item) || IsRifleMagazine(item);
        }

        // 1. Cho phép bỏ Magazine & Revolver Bullet vào BeltBagItem (Utility Belt)
        [HarmonyPatch(typeof(BeltBagItem), "TryAddObjectToBag")]
        [HarmonyPrefix]
        private static void BeltBagItem_TryAddObjectToBag_Prefix(GrabbableObject gObject, out bool __state)
        {
            __state = false;
            if (gObject != null && gObject.itemProperties != null && IsAllowedAmmoForBelt(gObject))
            {
                if (gObject.itemProperties.isScrap)
                {
                    __state = true;
                    gObject.itemProperties.isScrap = false; // Tạm thời tắt isScrap để BeltBagItem chấp nhận
                }
            }
        }

        [HarmonyPatch(typeof(BeltBagItem), "TryAddObjectToBag")]
        [HarmonyPostfix]
        private static void BeltBagItem_TryAddObjectToBag_Postfix(GrabbableObject gObject, bool __state)
        {
            if (__state && gObject != null && gObject.itemProperties != null)
            {
                gObject.itemProperties.isScrap = true;
            }
        }

        // 2. Revolver: Tìm đạn trong Utility Belt nếu túi ngoài không có
        [HarmonyPatch(typeof(RevolverItem), "FindAmmoInInventory")]
        [HarmonyPostfix]
        private static void Revolver_FindAmmo_Postfix(RevolverItem __instance, ref int __result)
        {
            if (__result != -1 || __instance == null || __instance.playerHeldBy == null) return;
            if (PiggyPatches.IsBrokenRevolver(__instance)) return;

            var state = PiggyPatches.GetRouletteState(__instance);
            if (state != null && state.isExecutionMode) return; // Execution Revolver không dùng đạn thường trong Utility Belt

            var player = __instance.playerHeldBy;
            for (int i = 0; i < player.ItemSlots.Length; i++)
            {
                if (player.ItemSlots[i] is BeltBagItem bag && bag.objectsInBag != null)
                {
                    foreach (var obj in bag.objectsInBag)
                    {
                        if (IsStandardRevolverBullet(obj))
                        {
                            _pendingAmmo[__instance] = new PendingBeltAmmo { Bag = bag, Ammo = obj, BagSlot = i };
                            __result = i;
                            return;
                        }
                    }
                }
            }
        }

        // 3. M4/M16A Rifle: Tìm Magazine trong Utility Belt nếu túi ngoài không có
        [HarmonyPatch(typeof(M4Item), "FindAmmoInInventory")]
        [HarmonyPostfix]
        private static void M4_FindAmmo_Postfix(M4Item __instance, ref int __result)
        {
            if (__result != -1 || __instance == null || __instance.playerHeldBy == null) return;

            var player = __instance.playerHeldBy;
            for (int i = 0; i < player.ItemSlots.Length; i++)
            {
                if (player.ItemSlots[i] is BeltBagItem bag && bag.objectsInBag != null)
                {
                    foreach (var obj in bag.objectsInBag)
                    {
                        if (IsRifleMagazine(obj))
                        {
                            _pendingAmmo[__instance] = new PendingBeltAmmo { Bag = bag, Ammo = obj, BagSlot = i };
                            __result = i;
                            return;
                        }
                    }
                }
            }
        }

        // 4. Chặn DestroyItemInSlot phá hủy nhầm BeltBagItem khi reload từ túi
        [HarmonyPatch(typeof(PlayerControllerB), "DestroyItemInSlotAndSync")]
        [HarmonyPrefix]
        private static bool DestroyItemInSlotAndSync_Prefix(PlayerControllerB __instance, int itemSlot)
        {
            if (__instance == null || itemSlot < 0 || itemSlot >= __instance.ItemSlots.Length) return true;
            if (!(__instance.ItemSlots[itemSlot] is BeltBagItem bag)) return true;

            // Kiểm tra xem có gun nào đang pending reload từ bag này không
            object matchedGun = null;
            PendingBeltAmmo matchedPending = null;
            foreach (var kv in _pendingAmmo)
            {
                if (kv.Value.Bag == bag && kv.Value.BagSlot == itemSlot)
                {
                    matchedGun = kv.Key;
                    matchedPending = kv.Value;
                    break;
                }
            }

            if (matchedGun != null && matchedPending != null)
            {
                _pendingAmmo.Remove(matchedGun);
                if (matchedPending.Ammo != null)
                {
                    bag.objectsInBag.Remove(matchedPending.Ammo);
                    var netObj = matchedPending.Ammo.GetComponent<NetworkObject>();
                    if (netObj != null && netObj.IsSpawned)
                    {
                        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                            netObj.Despawn(true);
                        else
                            UnityEngine.Object.Destroy(matchedPending.Ammo.gameObject);
                    }
                    else
                    {
                        UnityEngine.Object.Destroy(matchedPending.Ammo.gameObject);
                    }
                }
                return false; // Không hủy BeltBagItem!
            }

            return true;
        }
    }
}
