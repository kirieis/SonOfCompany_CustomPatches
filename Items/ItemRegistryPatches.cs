using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Items
{
    [HarmonyPatch]
    public static class ItemRegistryPatches
    {
        public static Item RifleItemRef { get; private set; }
        public static Item ExecutionBulletItemRef { get; private set; }
        public static Item ShotgunShellItemRef { get; private set; }
        public static Item BrokenRevolverItemRef { get; private set; }

        private static int _lastPatchedTerminalId = 0;

        // =====================================================================
        // FIX #1a: LoadNewNode Prefix - patch the PUBLIC method that calls TextPostProcess.
        // Ensures itemSalesPercentages is large enough BEFORE the terminal renders the store.
        // Patching public LoadNewNode is more reliable than patching private methods directly.
        // =====================================================================
        [HarmonyPatch(typeof(Terminal), "LoadNewNode")]
        [HarmonyPrefix]
        private static void LoadNewNode_EnsureSalesArray(Terminal __instance, TerminalNode node)
        {
            try
            {
                if (__instance == null || __instance.buyableItemsList == null) return;
                int itemCount = __instance.buyableItemsList.Length;
                int vehicleCount = __instance.buyableVehicles != null ? __instance.buyableVehicles.Length : 0;
                int needed = itemCount + vehicleCount;
                int currentLen = __instance.itemSalesPercentages != null ? __instance.itemSalesPercentages.Length : 0;

                // Diagnostic log whenever LoadNewNode opens a store page
                bool hasStoreText = node != null && node.displayText != null && node.displayText.Contains("[buyableItemsList]");
                if (hasStoreText)
                {
                    CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] LoadNewNode STORE PAGE: items={itemCount}, vehicles={vehicleCount}, needed={needed}, salesLen={currentLen}");
                }

                // Sync unlockable request node itemCost with its confirm node itemCost (e.g. Magic sphere shows 0 but confirm charges 140)
                if (node != null && node.shipUnlockableID >= 0 && node.itemCost == 0)
                {
                    int realCost = GetUnlockableRealCost(node);
                    if (realCost > 0)
                    {
                        node.itemCost = realCost;
                    }
                }

                // Sync buyable item & vehicle request/confirm node prices with buyableItemsList/buyableVehicles
                if (node != null && node.buyItemIndex >= 0 && __instance.buyableItemsList != null && node.buyItemIndex < __instance.buyableItemsList.Length)
                {
                    var item = __instance.buyableItemsList[node.buyItemIndex];
                    if (item != null)
                    {
                        int sale = (__instance.itemSalesPercentages != null && node.buyItemIndex < __instance.itemSalesPercentages.Length)
                            ? __instance.itemSalesPercentages[node.buyItemIndex]
                            : 100;
                        int realUnitCost = Mathf.RoundToInt(item.creditsWorth * (sale / 100f));
                        node.itemCost = realUnitCost;
                        if (node.terminalOptions != null)
                        {
                            foreach (var opt in node.terminalOptions)
                            {
                                if (opt != null && opt.result != null)
                                {
                                    opt.result.buyItemIndex = node.buyItemIndex;
                                    opt.result.itemCost = realUnitCost;
                                }
                            }
                        }
                    }
                }
                else if (node != null && node.buyVehicleIndex >= 0 && __instance.buyableVehicles != null && node.buyVehicleIndex < __instance.buyableVehicles.Length)
                {
                    var veh = __instance.buyableVehicles[node.buyVehicleIndex];
                    if (veh != null)
                    {
                        int saleIdx = __instance.buyableItemsList.Length + node.buyVehicleIndex;
                        int sale = (__instance.itemSalesPercentages != null && saleIdx < __instance.itemSalesPercentages.Length)
                            ? __instance.itemSalesPercentages[saleIdx]
                            : 100;
                        int realUnitCost = Mathf.RoundToInt(veh.creditsWorth * (sale / 100f));
                        node.itemCost = realUnitCost;
                        if (node.terminalOptions != null)
                        {
                            foreach (var opt in node.terminalOptions)
                            {
                                if (opt != null && opt.result != null)
                                {
                                    opt.result.buyVehicleIndex = node.buyVehicleIndex;
                                    opt.result.itemCost = realUnitCost;
                                }
                            }
                        }
                    }
                }

                if (__instance.itemSalesPercentages == null || currentLen < needed)
                {
                    int[] newArr = new int[needed];
                    for (int i = 0; i < needed; i++)
                    {
                        newArr[i] = (__instance.itemSalesPercentages != null && i < __instance.itemSalesPercentages.Length)
                            ? __instance.itemSalesPercentages[i]
                            : 100;
                    }
                    __instance.itemSalesPercentages = newArr;
                    CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] LoadNewNode: resized itemSalesPercentages {currentLen} -> {needed} (items={itemCount}, vehicles={vehicleCount}).");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[ItemRegistry] LoadNewNode_EnsureSalesArray error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(Terminal), "LoadNewNode")]
        [HarmonyPostfix]
        private static void LoadNewNode_FixStoreDisplay(Terminal __instance, TerminalNode node)
        {
            try
            {
                if (__instance == null || __instance.currentText == null) return;
                bool hasItems = __instance.currentText.Contains("[buyableItemsList]");
                bool hasVehicles = __instance.currentText.Contains("[buyableVehiclesList]");
                bool hasUnlockables = __instance.currentText.Contains("[unlockablesSelectionList]");
                if (!hasItems && !hasVehicles && !hasUnlockables) return;

                if (hasItems)
                {
                    var sb = new System.Text.StringBuilder();
                    if (__instance.buyableItemsList == null || __instance.buyableItemsList.Length == 0)
                    {
                        sb.AppendLine("[No items available]");
                    }
                    else
                    {
                        for (int i = 0; i < __instance.buyableItemsList.Length; i++)
                        {
                            var item = __instance.buyableItemsList[i];
                            if (item == null) continue;
                            int sale = (__instance.itemSalesPercentages != null && i < __instance.itemSalesPercentages.Length)
                                ? __instance.itemSalesPercentages[i]
                                : 100;
                            int finalPrice = Mathf.RoundToInt(item.creditsWorth * (sale / 100f));
                            if (sale != 100)
                                sb.AppendLine($"* {item.itemName}  //  Price: ${finalPrice}   ({100 - sale}% OFF!)");
                            else
                                sb.AppendLine($"* {item.itemName}  //  Price: ${finalPrice}");
                        }
                    }
                    __instance.currentText = __instance.currentText.Replace("[buyableItemsList]", sb.ToString().TrimEnd());
                }

                if (hasVehicles)
                {
                    var sb = new System.Text.StringBuilder();
                    int itemCount = __instance.buyableItemsList != null ? __instance.buyableItemsList.Length : 0;
                    if (__instance.buyableVehicles != null && __instance.buyableVehicles.Length > 0)
                    {
                        for (int i = 0; i < __instance.buyableVehicles.Length; i++)
                        {
                            var v = __instance.buyableVehicles[i];
                            if (v == null) continue;
                            int saleIdx = itemCount + i;
                            int sale = (__instance.itemSalesPercentages != null && saleIdx < __instance.itemSalesPercentages.Length)
                                ? __instance.itemSalesPercentages[saleIdx]
                                : 100;
                            int finalPrice = Mathf.RoundToInt(v.creditsWorth * (sale / 100f));
                            if (sale != 100)
                                sb.AppendLine($"* {v.vehicleDisplayName}  //  Price: ${finalPrice}   ({100 - sale}% OFF!)");
                            else
                                sb.AppendLine($"* {v.vehicleDisplayName}  //  Price: ${finalPrice}");
                        }
                    }
                    __instance.currentText = __instance.currentText.Replace("[buyableVehiclesList]", sb.ToString().TrimEnd());
                }

                // Place Ship Inventory under SHIP UPGRADES: instead of vehicles
                if (__instance.currentText.Contains("SHIP UPGRADES:") &&
                    __instance.currentText.IndexOf("ship inventory", StringComparison.OrdinalIgnoreCase) < 0 &&
                    StartOfRound.Instance != null && StartOfRound.Instance.unlockablesList != null)
                {
                    foreach (var u in StartOfRound.Instance.unlockablesList.unlockables)
                    {
                        if (u == null || string.IsNullOrEmpty(u.unlockableName)) continue;
                        if (u.unlockableName.IndexOf("ship inventory", StringComparison.OrdinalIgnoreCase) >= 0
                            && !u.alreadyUnlocked && !u.hasBeenUnlockedByPlayer)
                        {
                            int cost = 2500;
                            if (__instance.terminalNodes != null && __instance.terminalNodes.allKeywords != null)
                            {
                                foreach (var kw in __instance.terminalNodes.allKeywords)
                                {
                                    if (kw != null && kw.word != null && kw.word.Equals("ship inventory", StringComparison.OrdinalIgnoreCase) && kw.specialKeywordResult != null)
                                    {
                                        cost = kw.specialKeywordResult.itemCost;
                                        break;
                                    }
                                }
                            }
                            __instance.currentText = __instance.currentText.Replace(
                                "SHIP UPGRADES:",
                                $"SHIP UPGRADES:\n* {u.unlockableName}  //  Price: ${cost}"
                            );
                            break;
                        }
                    }
                }

                if (hasUnlockables)
                {
                    var sb = new System.Text.StringBuilder();
                    if (__instance.ShipDecorSelection != null && StartOfRound.Instance != null && StartOfRound.Instance.unlockablesList != null)
                    {
                        var unlockables = StartOfRound.Instance.unlockablesList.unlockables;
                        for (int i = 0; i < __instance.ShipDecorSelection.Count; i++)
                        {
                            var decorNode = __instance.ShipDecorSelection[i];
                            if (decorNode == null) continue;
                            int id = decorNode.shipUnlockableID;
                            if (id < 0 || id >= unlockables.Count) continue;
                            var u = unlockables[id];
                            if (u == null || u.alreadyUnlocked || u.hasBeenUnlockedByPlayer) continue;
                            int cost = GetUnlockableRealCost(decorNode);
                            if (decorNode.itemCost == 0 && cost > 0) decorNode.itemCost = cost;
                            sb.AppendLine($"* {u.unlockableName}  //  Price: ${cost}");
                        }
                    }
                    __instance.currentText = __instance.currentText.Replace("[unlockablesSelectionList]", sb.ToString().TrimEnd());
                }

                if (__instance.screenText != null)
                {
                    __instance.screenText.text = __instance.currentText;
                }
                CustomPatchesPlugin.Log.LogInfo("[ItemRegistry] LoadNewNode_FixStoreDisplay: substituted store placeholders.");
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[ItemRegistry] LoadNewNode_FixStoreDisplay error: {ex.Message}");
            }
        }

        private static int GetUnlockableRealCost(TerminalNode decorNode)
        {
            if (decorNode == null) return 0;
            if (decorNode.itemCost > 0) return decorNode.itemCost;
            if (decorNode.terminalOptions != null)
            {
                foreach (var opt in decorNode.terminalOptions)
                {
                    if (opt != null && opt.result != null && opt.result.itemCost > 0)
                    {
                        return opt.result.itemCost;
                    }
                }
            }
            return decorNode.itemCost;
        }

        // =====================================================================
        // FIX #1b: TextPostProcess patch using HarmonyTargetMethod to target the private method
        // =====================================================================
        [HarmonyPatch]
        private static class TextPostProcess_Patch
        {
            [HarmonyTargetMethod]
            private static System.Reflection.MethodBase TargetMethod()
            {
                return AccessTools.Method(typeof(Terminal), "TextPostProcess");
            }

            [HarmonyPrefix]
            private static void Prefix(Terminal __instance)
            {
                try
                {
                    if (__instance == null || __instance.buyableItemsList == null) return;
                    int itemCount = __instance.buyableItemsList.Length;
                    int vehicleCount = __instance.buyableVehicles != null ? __instance.buyableVehicles.Length : 0;
                    int needed = itemCount + vehicleCount;

                    if (__instance.itemSalesPercentages == null || __instance.itemSalesPercentages.Length < needed)
                    {
                        int[] newArr = new int[needed];
                        for (int i = 0; i < needed; i++)
                        {
                            newArr[i] = (__instance.itemSalesPercentages != null && i < __instance.itemSalesPercentages.Length)
                                ? __instance.itemSalesPercentages[i]
                                : 100;
                        }
                        __instance.itemSalesPercentages = newArr;
                        CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] TextPostProcess: resized itemSalesPercentages to {needed} (items={itemCount}, vehicles={vehicleCount}).");
                    }
                }
                catch (Exception ex)
                {
                    CustomPatchesPlugin.Log.LogWarning($"[ItemRegistry] TextPostProcess Prefix error: {ex.Message}");
                }
            }
        }

        // =====================================================================
        // FIX #2: ParsePlayerSentence Prefix - handle "execution" / "execution bullet" directly
        // so it never breaks if another mod overrides Terminal.allKeywords.
        // =====================================================================
        [HarmonyPatch(typeof(Terminal), "ParsePlayerSentence")]
        [HarmonyPrefix]
        private static bool Terminal_ParsePlayerSentence_Prefix(Terminal __instance, ref TerminalNode __result)
        {
            if (__instance == null) return true;

            string inputText = "";
            try
            {
                inputText = __instance.screenText.text
                    .Substring(__instance.screenText.text.Length - __instance.textAdded)
                    .ToLower()
                    .Trim();
            }
            catch { return true; }

            // Only intercept when the player enters "execution" or "execution bullet"
            if (!inputText.StartsWith("execution")) return true;

            if (ExecutionBulletItemRef == null) return true;

            // Find Execution Bullet index inside buyableItemsList
            int execIndex = -1;
            for (int i = 0; i < __instance.buyableItemsList.Length; i++)
            {
                var it = __instance.buyableItemsList[i];
                if (it != null && it.itemName.Equals("Execution Bullet", StringComparison.OrdinalIgnoreCase))
                {
                    execIndex = i;
                    break;
                }
            }

            if (execIndex < 0)
            {
                // Bullet not present in store list - show unavailability message
                TerminalNode errorNode = ScriptableObject.CreateInstance<TerminalNode>();
                errorNode.displayText = "\nExecution Bullet is currently unavailable in the store.\n\n";
                errorNode.clearPreviousText = true;
                __result = errorNode;
                return false;
            }

            int cost = ExecutionBulletItemRef.creditsWorth;

            // Build a standard confirmation node matching vanilla item orders
            TerminalNode confirmNode = ScriptableObject.CreateInstance<TerminalNode>();
            confirmNode.displayText = $"\nYou have requested to order Execution Bullet.\n" +
                                      $"Total cost of these items is * {cost}.\n\n" +
                                      $"Please CONFIRM or DENY.\n\n";
            confirmNode.clearPreviousText = true;
            confirmNode.buyItemIndex = execIndex;
            confirmNode.buyRerouteToMoon = -1;
            confirmNode.itemCost = cost;
            confirmNode.isConfirmationNode = true;

            // Reuse confirm/deny node templates from existing Terminal keywords
            TerminalKeyword confirmKw = Array.Find(__instance.terminalNodes.allKeywords,
                k => k != null && k.word == "confirm");
            TerminalKeyword denyKw = Array.Find(__instance.terminalNodes.allKeywords,
                k => k != null && k.word == "deny");

            if (confirmKw?.compatibleNouns != null)
            {
                foreach (var cn in confirmKw.compatibleNouns)
                {
                    if (cn?.result?.buyItemIndex >= 0)
                    {
                        // Reuse existing confirm result node structure — just set the right data
                        TerminalNode confirmResultNode = ScriptableObject.Instantiate(cn.result);
                        confirmResultNode.buyItemIndex = execIndex;
                        confirmResultNode.itemCost = cost;

                        // Wire confirm/deny into our node
                        // The terminal uses terminalNodes.specialNodes to route confirm/deny
                        break;
                    }
                }
            }

            __instance.playerDefinedAmount = 1;
            __result = confirmNode;
            return false;
        }

        // =====================================================================
        // Terminal.Start Postfix - patch store items once per Terminal instance
        // (supports re-entering a save after quitting to the main menu).
        // =====================================================================
        [HarmonyPatch(typeof(Terminal), "Start")]
        [HarmonyPostfix]
        private static void Terminal_Start_Postfix(Terminal __instance)
        {
            if (__instance == null || __instance.GetInstanceID() == _lastPatchedTerminalId) return;
            _lastPatchedTerminalId = __instance.GetInstanceID();

            try
            {
                PatchStoreItems(__instance);
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogError($"[ItemRegistry] Failed to patch store items: {ex}");
            }
        }

        private static void PatchStoreItems(Terminal terminal)
        {
            if (terminal == null || terminal.buyableItemsList == null) return;

            List<Item> buyables = new List<Item>(terminal.buyableItemsList);
            int originalCount = buyables.Count;

            // --- 1. Remove any BetterArmory remnants (Assault Rifle, MX16, etc.) ---
            int removedAR = buyables.RemoveAll(it =>
                it != null && (
                    it.itemName.Equals("Assault Rifle", StringComparison.OrdinalIgnoreCase) ||
                    it.itemName.Contains("MX16") ||
                    (it.itemName.ToLower().Contains("assault") && it.itemName.ToLower().Contains("rifle"))
                )
            );
            if (removedAR > 0)
                CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Removed {removedAR} Assault Rifle entry/entries from store.");

            // --- 2. Remove non-Piggy Revolver entries from store (keep only Piggy Revolver) ---
            int removedBARev = buyables.RemoveAll(it =>
            {
                if (it == null) return false;
                string n = it.itemName.ToLower().Trim();
                if (n == "revolver")
                {
                    bool isPiggy = it.spawnPrefab != null && it.spawnPrefab.GetComponent("RevolverItem") != null;
                    if (!isPiggy)
                    {
                        CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Removed non-Piggy Revolver from store.");
                        return true;
                    }
                }
                return false;
            });

            // --- 3. Locate base Revolver Ammo/Bullet to clone Execution Bullet ($9999) before removing standard ammo ---
            Func<Item, bool> isRevAmmo = it =>
            {
                if (it == null || string.IsNullOrEmpty(it.itemName)) return false;
                string n = it.itemName.ToLower().Trim();
                string objN = it.name != null ? it.name.ToLower().Trim() : "";
                return (n.Contains("revolver") && (n.Contains("ammo") || n.Contains("bullet")))
                    || n == "bullet"
                    || objN.Contains("revolverammo")
                    || objN.Contains("revolverbullet");
            };

            Item baseRevAmmo = buyables.Find(it => isRevAmmo(it));
            if (baseRevAmmo == null)
            {
                Item[] allItems = Resources.FindObjectsOfTypeAll<Item>();
                baseRevAmmo = Array.Find(allItems, it => isRevAmmo(it));
            }
            if (baseRevAmmo == null)
            {
                CustomPatchesPlugin.Log.LogWarning("[ItemRegistry] Could not find base Revolver Ammo/Bullet item to clone Execution Bullet!");
            }

            if (baseRevAmmo != null && ExecutionBulletItemRef == null)
            {
                try
                {
                    Item execBullet = ScriptableObject.Instantiate(baseRevAmmo);
                    execBullet.name = "ExecutionBulletItem";
                    execBullet.itemName = "Execution Bullet";
                    execBullet.creditsWorth = 9999;
                    execBullet.isScrap = false;

                    ExecutionBulletItemRef = execBullet;
                    buyables.Add(execBullet);
                    CustomPatchesPlugin.Log.LogInfo("[ItemRegistry] Created & registered Execution Bullet in store for $9999!");
                }
                catch (Exception ex)
                {
                    CustomPatchesPlugin.Log.LogError($"[ItemRegistry] Failed to create Execution Bullet item: {ex}");
                }
            }

            if (ExecutionBulletItemRef != null && !buyables.Contains(ExecutionBulletItemRef))
            {
                buyables.Add(ExecutionBulletItemRef);
            }

            // Locate Shotgun Shell item so it can be injected into moon scrap pools later
            foreach (var it in buyables)
            {
                if (it != null && (it.itemName.Equals("Shell", StringComparison.OrdinalIgnoreCase) || it.itemName.ToLower().Contains("shotgun shell")))
                {
                    ShotgunShellItemRef = it;
                    break;
                }
            }
            if (ShotgunShellItemRef == null)
            {
                Item[] allItems = Resources.FindObjectsOfTypeAll<Item>();
                ShotgunShellItemRef = Array.Find(allItems, it => it != null && it.itemName != null && (it.itemName.Equals("Shell", StringComparison.OrdinalIgnoreCase) || it.itemName.ToLower().Contains("shotgun shell")));
            }

            // --- 4. Remove standard Revolver bullet, Magazine, Shell, and Jet Wings from store ---
            int removedAmmoAndWings = buyables.RemoveAll(it =>
            {
                if (it == null) return false;
                string lower = it.itemName.ToLower().Trim();

                // Standard Revolver ammo/bullets
                if (lower.Contains("revolver") && lower.Contains("ammo"))
                    return true;
                if (lower.Equals("revolver bullet", StringComparison.OrdinalIgnoreCase) || lower.Equals("bullet", StringComparison.OrdinalIgnoreCase))
                    return true;

                // Rifle Magazine
                if (lower.Contains("magazine") || lower.Contains("mag"))
                    return true;

                // Shotgun Shell
                if (lower.Equals("shell") || lower.Contains("shotgun shell"))
                    return true;

                // Jet Wings
                if (lower.Contains("jet wings") || lower.Contains("jet wing") || lower.Equals("jet wings"))
                    return true;

                return false;
            });
            CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Removed {removedAmmoAndWings} items from store (Revolver bullet, Magazine, Shell, Jet Wings).");

            // --- 5. Set custom store weapon prices ---
            foreach (var it in buyables)
            {
                if (it == null) continue;
                string lower = it.itemName.ToLower().Trim();

                if (lower == "revolver")
                {
                    it.creditsWorth = 888;
                    CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Set Revolver price to $888.");
                }
                else if (lower.Contains("double-barreled shotgun") || (lower.Contains("shotgun") && !lower.Contains("heavy")))
                {
                    it.creditsWorth = 800;
                    CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Set '{it.itemName}' price to $800.");
                }
                else if (lower.Contains("zappinator") || lower.Contains("zap gun") || lower == "zappinator")
                {
                    it.creditsWorth = 600;
                    CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Set '{it.itemName}' price to $600.");
                }
                else if (lower == "pistol" || lower.Contains("x18"))
                {
                    it.creditsWorth = 125;
                }
                else if (lower.Contains("bolt") || lower.Contains("kar98"))
                {
                    it.creditsWorth = 205;
                }
                else if (lower.Contains("heavy shotgun"))
                {
                    it.creditsWorth = 150;
                }
            }

            // --- 6. Ensure Piggy Rifle (M4) is in store: rename to "M16A Rifle", price $999 ---
            Item rifleItem = buyables.Find(it =>
                it != null && (
                    it.itemName.Equals("M16A Rifle", StringComparison.OrdinalIgnoreCase) ||
                    it.itemName.Equals("Rifle", StringComparison.OrdinalIgnoreCase) ||
                    it.itemName.Equals("M4", StringComparison.OrdinalIgnoreCase) ||
                    it.itemName.ToLower() == "rifle"
                )
            );

            if (rifleItem == null)
            {
                Item[] allItems = Resources.FindObjectsOfTypeAll<Item>();
                foreach (var item in allItems)
                {
                    if (item == null || item.spawnPrefab == null) continue;
                    string n = item.itemName.ToLower();
                    if (n == "rifle" || n == "m4" || n.Contains("m4item"))
                    {
                        rifleItem = item;
                        break;
                    }
                }

                if (rifleItem == null)
                {
                    Type m4Type = AccessTools.TypeByName("PiggyVarietyMod.Patches.M4Item");
                    if (m4Type != null)
                    {
                        foreach (var item in allItems)
                        {
                            if (item == null || item.spawnPrefab == null) continue;
                            if (item.spawnPrefab.GetComponent(m4Type) != null)
                            {
                                rifleItem = item;
                                break;
                            }
                        }
                    }
                }

                if (rifleItem != null)
                {
                    buyables.Add(rifleItem);
                    CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Added Piggy Rifle to store.");
                }
            }

            if (rifleItem != null)
            {
                rifleItem.itemName = "M16A Rifle";
                rifleItem.creditsWorth = 999;
                RifleItemRef = rifleItem;
                CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Set Rifle item name to 'M16A Rifle' and price to $999.");
            }

            terminal.buyableItemsList = buyables.ToArray();

            // Resize itemSalesPercentages without truncating existing entries
            int neededSalesLen = terminal.buyableItemsList.Length + (terminal.buyableVehicles != null ? terminal.buyableVehicles.Length : 0);
            if (terminal.itemSalesPercentages == null || terminal.itemSalesPercentages.Length < neededSalesLen)
            {
                int[] newSales = new int[neededSalesLen];
                for (int i = 0; i < newSales.Length; i++)
                {
                    newSales[i] = (terminal.itemSalesPercentages != null && i < terminal.itemSalesPercentages.Length)
                        ? terminal.itemSalesPercentages[i]
                        : 100;
                }
                terminal.itemSalesPercentages = newSales;
            }

            // --- 7. Synchronize all Buy Nouns, indices, and prices ---
            SyncTerminalBuyNodes(terminal);

            CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Store patched successfully: {originalCount} -> {buyables.Count} items.");
        }

        private static void SyncTerminalBuyNodes(Terminal terminal)
        {
            if (terminal == null || terminal.terminalNodes == null || terminal.terminalNodes.allKeywords == null) return;

            TerminalKeyword buyKeyword = Array.Find(terminal.terminalNodes.allKeywords, k => k != null && k.isVerb && k.word == "buy");
            if (buyKeyword == null || buyKeyword.compatibleNouns == null) return;

            List<CompatibleNoun> nounsList = new List<CompatibleNoun>(buyKeyword.compatibleNouns);

            // Find M16A Rifle index inside buyableItemsList
            int m16Index = -1;
            int m16Cost = 999;
            for (int i = 0; i < terminal.buyableItemsList.Length; i++)
            {
                var it = terminal.buyableItemsList[i];
                if (it != null && (it.itemName.Contains("M16") || it.itemName.Equals("Rifle", StringComparison.OrdinalIgnoreCase) || it.itemName.Contains("M4")))
                {
                    m16Index = i;
                    m16Cost = it.creditsWorth;
                    break;
                }
            }

            // Find Execution Bullet index inside buyableItemsList
            int execIndex = -1;
            int execCost = 9999;
            for (int i = 0; i < terminal.buyableItemsList.Length; i++)
            {
                var it = terminal.buyableItemsList[i];
                if (it != null && it.itemName.Equals("Execution Bullet", StringComparison.OrdinalIgnoreCase))
                {
                    execIndex = i;
                    execCost = it.creditsWorth;
                    break;
                }
            }

            // Update buyItemIndex and itemCost for all existing buy nouns
            for (int cnIdx = 0; cnIdx < nounsList.Count; cnIdx++)
            {
                var cn = nounsList[cnIdx];
                if (cn == null || cn.noun == null || cn.result == null) continue;
                string word = cn.noun.word.ToLower().Trim();

                if (word == "rifle" || word == "m16" || word == "m16a" || word == "m16a4")
                {
                    if (m16Index >= 0)
                    {
                        cn.result.buyItemIndex = m16Index;
                        cn.result.itemCost = m16Cost;
                    }
                }
                else
                {
                    for (int i = 0; i < terminal.buyableItemsList.Length; i++)
                    {
                        Item item = terminal.buyableItemsList[i];
                        if (item == null) continue;
                        string itemName = item.itemName.ToLower().Trim();

                        if (word == "revolver" && itemName == "revolver")
                        {
                            cn.result.buyItemIndex = i;
                            cn.result.itemCost = item.creditsWorth;
                            break;
                        }
                        else if (word.Contains("zappinator") && itemName.Contains("zappinator"))
                        {
                            cn.result.buyItemIndex = i;
                            cn.result.itemCost = item.creditsWorth;
                            break;
                        }
                        else if (itemName == word)
                        {
                            cn.result.buyItemIndex = i;
                            cn.result.itemCost = item.creditsWorth;
                            break;
                        }
                    }
                }
            }

            // Ensure alias keywords exist for M16A Rifle: "m16", "m16a", "m16a4"
            if (m16Index >= 0)
            {
                CompatibleNoun templateCn = nounsList.Find(n => n?.noun?.word == "rifle" || n?.noun?.word == "m16a");
                if (templateCn != null && templateCn.result != null)
                {
                    string[] aliases = new string[] { "m16", "m16a", "m16a4" };
                    foreach (var alias in aliases)
                    {
                        if (!nounsList.Exists(n => n?.noun?.word == alias))
                        {
                            TerminalKeyword newNoun = ScriptableObject.CreateInstance<TerminalKeyword>();
                            newNoun.word = alias;
                            newNoun.isVerb = false;

                            TerminalNode resultCopy = ScriptableObject.Instantiate(templateCn.result);
                            resultCopy.buyItemIndex = m16Index;
                            resultCopy.itemCost = m16Cost;

                            CompatibleNoun newCn = new CompatibleNoun(newNoun, resultCopy);
                            nounsList.Add(newCn);

                            var kwList = new List<TerminalKeyword>(terminal.terminalNodes.allKeywords);
                            if (!kwList.Exists(k => k != null && k.word == alias))
                            {
                                kwList.Add(newNoun);
                                terminal.terminalNodes.allKeywords = kwList.ToArray();
                            }
                        }
                    }
                }
            }

            buyKeyword.compatibleNouns = nounsList.ToArray();
            CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Synchronized all Terminal buy noun indices and costs. Execution Bullet index={execIndex}.");
        }

        // ---------------------------------------------------------
        // INJECT SCRAP RARITY (SHELL = 50) INTO MOONS
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(RoundManager), "SpawnScrapInLevel")]
        [HarmonyPrefix]
        private static void SpawnScrapInLevel_InjectAmmoScrapRarities(RoundManager __instance)
        {
            if (__instance == null || __instance.currentLevel == null) return;
            try
            {
                var scrapList = __instance.currentLevel.spawnableScrap;
                if (scrapList == null) return;

                // 1. Ensure Shotgun Shell is present in moon scrap pool with rarity 50
                if (ShotgunShellItemRef != null)
                {
                    var existing = scrapList.Find(s => s != null && s.spawnableItem != null && (s.spawnableItem == ShotgunShellItemRef || s.spawnableItem.itemName.Equals("Shell", StringComparison.OrdinalIgnoreCase)));
                    if (existing != null)
                    {
                        existing.rarity = 50;
                    }
                    else
                    {
                        scrapList.Add(new SpawnableItemWithRarity(ShotgunShellItemRef, 50));
                        CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Injected Shell into {__instance.currentLevel.PlanetName} scrap pool with rarity 50.");
                    }
                }

                // 2. Ensure Revolver Ammo & Rifle Magazine have rarity 70 in moon scrap pool
                foreach (var s in scrapList)
                {
                    if (s == null || s.spawnableItem == null || string.IsNullOrEmpty(s.spawnableItem.itemName)) continue;
                    string n = s.spawnableItem.itemName.ToLower();
                    if (n.Contains("revolver") && n.Contains("ammo"))
                    {
                        s.rarity = 70;
                    }
                    else if (n.Contains("magazine") || n.Contains("mag"))
                    {
                        s.rarity = 70;
                    }
                }

                // 3. Create Broken Revolver scrap item ($31 - $91) and replace standard Revolver scrap on moons
                if (BrokenRevolverItemRef == null)
                {
                    Item[] allItems = Resources.FindObjectsOfTypeAll<Item>();
                    Item piggyRev = Array.Find(allItems, it => it != null && it.itemName == "Revolver" && it.spawnPrefab != null && it.spawnPrefab.GetComponent("RevolverItem") != null);
                    if (piggyRev != null)
                    {
                        BrokenRevolverItemRef = ScriptableObject.Instantiate(piggyRev);
                        BrokenRevolverItemRef.name = "BrokenRevolverItem";
                        BrokenRevolverItemRef.itemName = "Broken Revolver";
                        BrokenRevolverItemRef.minValue = 31;
                        BrokenRevolverItemRef.maxValue = 91;
                        BrokenRevolverItemRef.isScrap = true;
                        BrokenRevolverItemRef.creditsWorth = 0;
                        BrokenRevolverItemRef.requiresBattery = false;
                        BrokenRevolverItemRef.batteryUsage = 0f;
                        BrokenRevolverItemRef.toolTips = Array.Empty<string>();

                        if (BrokenRevolverItemRef.spawnPrefab != null)
                        {
                            BrokenRevolverItemRef.spawnPrefab = UnityEngine.Object.Instantiate(BrokenRevolverItemRef.spawnPrefab);
                            BrokenRevolverItemRef.spawnPrefab.name = "BrokenRevolver";

                            var scanNode = BrokenRevolverItemRef.spawnPrefab.GetComponentInChildren<ScanNodeProperties>();
                            if (scanNode != null)
                            {
                                scanNode.headerText = "Broken Revolver";
                                scanNode.subText = "Value: ";
                                scanNode.nodeType = 2; // Scrap
                                scanNode.minRange = 1;
                                scanNode.maxRange = 13;
                            }

                            var oldGrabbable = BrokenRevolverItemRef.spawnPrefab.GetComponent<GrabbableObject>();
                            if (oldGrabbable != null && !(oldGrabbable is BrokenRevolverItem))
                            {
                                var brokenComp = BrokenRevolverItemRef.spawnPrefab.AddComponent<BrokenRevolverItem>();
                                brokenComp.grabbable = true;
                                brokenComp.grabbableToEnemies = oldGrabbable.grabbableToEnemies;
                                brokenComp.mainObjectRenderer = oldGrabbable.mainObjectRenderer;
                                brokenComp.propColliders = oldGrabbable.propColliders;
                                brokenComp.floorYRot = oldGrabbable.floorYRot;
                                brokenComp.useCooldown = 0.5f;
                                brokenComp.itemProperties = BrokenRevolverItemRef;
                                brokenComp.customGrabTooltip = "Pick up Broken Revolver : [E]";
                                UnityEngine.Object.DestroyImmediate(oldGrabbable, true);
                            }
                            else if (oldGrabbable != null)
                            {
                                oldGrabbable.itemProperties = BrokenRevolverItemRef;
                                oldGrabbable.customGrabTooltip = "Pick up Broken Revolver : [E]";
                            }

                            // Register prefab with NetworkManager if not already registered
                            try
                            {
                                var netObj = BrokenRevolverItemRef.spawnPrefab.GetComponent<Unity.Netcode.NetworkObject>();
                                if (netObj != null && Unity.Netcode.NetworkManager.Singleton != null)
                                {
                                    bool alreadyReg = false;
                                    foreach (var np in Unity.Netcode.NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs)
                                    {
                                        if (np.Prefab == BrokenRevolverItemRef.spawnPrefab) { alreadyReg = true; break; }
                                    }
                                    if (!alreadyReg)
                                    {
                                        Unity.Netcode.NetworkManager.Singleton.AddNetworkPrefab(BrokenRevolverItemRef.spawnPrefab);
                                    }
                                }
                            }
                            catch { }
                        }
                        CustomPatchesPlugin.Log.LogInfo("[ItemRegistry] Created Broken Revolver scrap item (value $31 - $91).");
                    }
                }

                if (BrokenRevolverItemRef != null)
                {
                    for (int i = 0; i < scrapList.Count; i++)
                    {
                        var s = scrapList[i];
                        if (s != null && s.spawnableItem != null && s.spawnableItem.itemName.Equals("Revolver", StringComparison.OrdinalIgnoreCase))
                        {
                            int originalRarity = s.rarity > 0 ? s.rarity : 70;
                            scrapList[i] = new SpawnableItemWithRarity(BrokenRevolverItemRef, originalRarity);
                            CustomPatchesPlugin.Log.LogInfo($"[ItemRegistry] Replaced standard Revolver scrap with Broken Revolver on {__instance.currentLevel.PlanetName} (rarity: {originalRarity}).");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[ItemRegistry] Error injecting ammo scrap rarities: {ex}");
            }
        }

        // ---------------------------------------------------------
        // FIX $2880 PRICE BUG: prevent vanilla \d+ regex from parsing "16" inside "M16" as purchase quantity
        // ---------------------------------------------------------
        [HarmonyPatch(typeof(Terminal), "ParsePlayerSentence")]
        [HarmonyPostfix]
        private static void Terminal_ParsePlayerSentence_Postfix(Terminal __instance, ref TerminalNode __result)
        {
            if (__instance == null) return;

            string text = "";
            try
            {
                text = __instance.screenText.text.Substring(__instance.screenText.text.Length - __instance.textAdded);
            }
            catch { }

            string lower = text.ToLower().Trim();

            // When the entered command contains m16, m16a, or m16a4, strip the weapon token before parsing quantity
            if (lower.Contains("m16"))
            {
                string sanitized = Regex.Replace(lower, @"\bm16a4\b|\bm16a\b|\bm16\b|\brifle\b|\bbuy\b", "", RegexOptions.IgnoreCase).Trim();
                Match match = Regex.Match(sanitized, @"\d+");
                if (match.Success && int.TryParse(match.Value, out int count) && count > 0)
                {
                    __instance.playerDefinedAmount = Mathf.Clamp(count, 1, 16);
                }
                else
                {
                    __instance.playerDefinedAmount = 1;
                }

                if (__result != null && __result.itemCost > 0)
                {
                    int totalCost = __result.itemCost * __instance.playerDefinedAmount;
                    if (__result.displayText != null && __result.displayText.Contains("Total cost of these items is"))
                    {
                        __result.displayText = Regex.Replace(__result.displayText, @"Total cost of these items is \*\s*\d+", $"Total cost of these items is * {totalCost}");
                        __result.displayText = Regex.Replace(__result.displayText, @"Total cost of these items is \d+", $"Total cost of these items is {totalCost}");
                    }
                }
            }
        }

        // Re-apply store patch if another mod re-added Jet Wings or altered Zappinator price after Terminal.Start
        [HarmonyPatch(typeof(Terminal), "BeginUsingTerminal")]
        [HarmonyPostfix]
        private static void Terminal_BeginUsingTerminal_Postfix(Terminal __instance)
        {
            if (__instance == null || __instance.buyableItemsList == null) return;
            foreach (var it in __instance.buyableItemsList)
            {
                if (it == null || it.itemName == null) continue;
                string lower = it.itemName.ToLower().Trim();
                if (lower.Contains("jet wing") || (lower.Contains("zappinator") && it.creditsWorth != 600))
                {
                    PatchStoreItems(__instance);
                    break;
                }
            }
        }
    }
}
