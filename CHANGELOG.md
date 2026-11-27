# Changelog

## [1.4.2] - 2026-11-27
### Added
- **LethalRPG - Sharp Eyes (Body Tab)**:
  - New Body skill: MaxLevel `5`, BasePrice `$70`, PriceMultiplier `2.0`, `+10%` fog visibility per level (all configurable).
  - **Trained Eyes** prerequisite updated from Marksman to **Sharp Eyes Lv5**.
- **Utility Belt Ammo Storage**:
  - Rifle Magazines and standard Revolver Bullets (excluding Execution Bullets) can be stored in Utility Belt (`BeltBagItem`) and used directly for reloading.
- **Company Casino 50% Chance**:
  - 50% chance for Casino to spawn when landing at the Company Building, synced and reset every fulfilled Quota.

### Changed & Fixed
- **Broken Revolver Scrap**: Interior Revolver scrap drops renamed to **Broken Revolver** ($31 - $91) with all gun functions disabled.
- **Execution Bullet & Execution Revolver**: Fixed `ReloadedGun` Prefix/Postfix state tracking so Execution Bullets reliably activate Execution Revolver mode.
- **Store & Pricing**: **Jet Wings** completely removed from the store; **Zappinator** price set to **$600**.
- **Removed Custom Items**: Removed Speedloader, Revolver Ammo Box, and Tactical Belt.
- **FPS Fix**: Cached `AccessTools.TypeByName()` calls in `CombatModeEnhancedPatches` instead of running per-frame.
- **Removed Weather Fog Mechanic**: Removed `SetPlayerInsideFactory` patch from `WeatherRegistryPatches`.

## [1.4.0] - 2026-11-19
### Added
- **Execution Bullet & Execution Revolver System**:
  - Added new special ammunition **Execution Bullet** to the Terminal Store for **$9999**.
  - Reloading an Execution Bullet into the Revolver converts it into the **Execution Revolver**.
  - **Instant Kill**: Any shot fired from an Execution Revolver instantly eliminates ANY monster, including immortal/unkillable entities (Passenger, Snipjack, Simon Says, Hushdoll, etc.).
  - **Safety & Lock**: The Russian Roulette mechanic is automatically disabled while in Execution status. Only further Execution Bullets can be loaded into an Execution Revolver.
  - **Auto-Revert**: As soon as all loaded Execution Bullets are fired/spent, the Revolver immediately reverts back to a standard Revolver, re-enabling regular ammunition and Russian Roulette.
- **Interior Oxygen Stations**:
  - Automatically spawns stationary oxygen refilling units inside interiors on moons with hazard level **B or higher** (B, A, S, S+).
  - Stations are fixed in place (cannot be moved or carried).
  - Provides **2 uses** per station, each refilling **50% of the player's oxygen tank**.
- **Enemy & Moon Scaling**:
  - **Spore Lizard (PufferAI)** base health buffed to **30 hits** (was 3).
  - **Progressive Enemy Health**: All monsters gain **+1 HP** for every **3 quotas fulfilled**.
  - **Progressive Scrap Spawning**: All moons gain **+2 min and +2 max scrap** for every **4 quotas fulfilled**.
- **CombatMode Enhancements**:
  - Added configurable **Toggle Mode** (`ToggleStance = true`): Pressing the stance key once activates/deactivates Combat Mode instead of requiring the player to hold it down.
  - **LethalRPG Brawler Lv3 Synergy**: Reaching Brawler Level 3 now increases unarmed punch damage in CombatMode by **+1** per hit.
- **Scrap Spawning & Value Bug Fixes**:
  - **Scrap Anomaly Fix**: Permanently blocked vanilla jackpot anomaly roll (`AnomalyRandom <= 20`), preventing bugged runs where all scrap spawns as identical items (e.g., wine bottles).
  - **Zero Scrap / Blank Scan Node Fix**: Removed vanilla 11-second coroutine delay on `SyncScrapValuesClientRpc`. Scrap value is now synchronized immediately upon spawn, preventing $0 values in the scan HUD and Performance Report.

### Changed & Fixed
- **Russian Roulette Updates**:
  - Keybind changed from **[E]** to **[R]** to avoid accidental triggers while picking up items or interacting with objects.
  - Removed all intrusive HUD roulette popup notification windows for a cleaner, more immersive gameplay experience.
- **Weapon & Store Price Overhaul**:
  - **Revolver**: Set to **$888**.
  - **M16A Rifle**: Set to **$999**.
  - **Double-Barreled Shotgun**: Set to **$800**.
  - **Zappinator**: Price updated to **$650**.
  - **Jet Wings**: Completely removed from the store.
  - **Ammunition Store Removal & Scrap Drop Transition**:
    - Revolver Ammo, Rifle Magazines, and Shotgun Shells can no longer be purchased in the store.
    - Ammunition now drops organically as moon scrap:
      - Revolver Bullet: Rarity **70**
      - Rifle Magazine: Rarity **70**
      - Shotgun Shell: Rarity **50**
- **LethalRPG Rebalance**:
  - **Marksman Upgrade**: Now applies reload speed reduction to **ALL gun-type weapons** (Shotgun, Revolver, Rifle). Updated menu description accordingly.
  - **Skill XP Cost**: Increased required XP for all **Unique** and **Ultimate** skills by **+25 XP**.
- **Engine & Cross-Mod Compatibility**:
  - Fixed HarmonyX `GrabbableObject::SetScrapValue` signature mismatch error.
  - Fixed `LethalModDataLib` NullReferenceException during game startup.
  - Applied runtime patches for LethalLevelLoader 1.17.3+ and DawnLib/Accretion asset paths.

---

## [1.3.1] - 2026-11-11
### Added
- **Russian Roulette Mechanic (Piggy Revolver Exclusive)**:
  - Players holding the Piggy Revolver with **exactly 1 loaded bullet** and cylinder closed can press **[E]** to spin the cylinder.
  - Plays an authentic ratchet spin audio effect (`roulette_spin.mp3`).
  - The cylinder randomly places the single bullet into 1 of the 6 chambers and sets hammer to starting position.
  - Can only be spun once per cylinder closure. Opening the cylinder (**[Q]**) immediately cancels the roulette cycle.
  - Firing an empty chamber produces a metallic dry-fire click, advances the cylinder index sequentially (with wrap-around), and does not consume ammo or deal damage.
  - Firing the bullet chamber executes the original shot, deals full damage, and consumes the bullet.
  - Completely isolated per Revolver instance; BetterArmory Revolver and all other weapons remain completely unaffected.

### Changed & Fixed
- **Terminal Store Item Price & Index Desync Fixed**:
  - Dynamically synchronizes all `buy` keyword `CompatibleNouns` and `buyItemIndex` pointers in the Terminal with `buyableItemsList`.
  - Fixes the bug where purchasing Pistol at $80 wrongly prompted a $500 confirmation and purchased an RPG-7. All store items now purchase the exact target item at its authored price.
  - Set Pistol price to **$125**.
  - Rebalanced all firearm prices (+**$40** increase, excluding RPG and Grenade Launcher):
    - **Pistol**: **$125**
    - **Piggy Revolver**: **$120** (was $80)
    - **Piggy M16A Rifle**: **$240** (was $200)
    - **Bolt-Action Rifle**: **$205** (was $165)
    - **Heavy Shotgun**: **$150** (was $110)
    - **Double-Barreled Shotgun**: **$706** (was $666)
    - **Flame Thrower**: **$160** (was $120)
    - **RPG-7**: Unchanged at **$500**
- **Piggy Rifle Renamed to "M16A Rifle"**:
  - Renamed Piggy's Rifle in the store to **M16A Rifle** (priced at **$200**).
  - Terminal buy command noun updated to `m16a` / `m16a rifle` to prevent accidental conflict with `rifle rounds`.
- **Duplicate Revolver Removed from Store**:
  - Removed BetterArmory's Revolver from the Terminal Store (`Purchasable In Shop = false` in both config and native weapon registration).
  - Terminal store now cleanly lists only Piggy's Revolver at **$80**.
- **Piggy Revolver Monster Damage Rebalanced**:
  - `≤ 10m`: **5 damage**
  - `> 10m - <= 25m`: **4 damage**
  - `> 25m`: **3 damage**
- **Performance / Memory Optimization (Stutter/Lag Fix)**:
  - Removed the periodic 3-minute `Resources.UnloadUnusedAssets()` trigger during active gameplay.
  - Memory cleanup and asset unloading now runs **only when the ship leaves a moon** (`ShipHasLeft`), completely eliminating in-game freeze and stutter spikes.

---

## [1.3.0] - 2026-11-10
### Added
- **FairAI (`TheFluff-FairAI-1.6.1`)**: Added FairAI so monsters and traps interact fairly with each other and the environment.
- **Ship Inventory (`LethalCompanyModding-ShipInventoryUpdated-2.0.10`)**: Integrated ship inventory system for organized item storage and retrieval.
- **Piggy Magazine in Store**: Added Rifle "Magazine" to the Terminal Store with default price of $60 (`RifleMagPrice = 60`).

### Changed & Fixed
- **BetterArmory Weapon Animations Fixed**:
  - Patched `InteractionAnimationCoordinator.TryValidateBodyAnimatorOwnership` in `Y4NGZInteractions` to eliminate the `player_animator_owned_externally` rejection.
  - BetterArmory first-person weapon rigs and custom holding poses now activate reliably for all weapons.
- **Removed Assault Rifle from Store**: BetterArmory's Assault Rifle (MX16A4) is completely removed from the Terminal Store (`Purchasable In Shop = false`).
- **Piggy Rifle Ammo Check [Q]**: Pressing Q now displays the exact remaining ammo count (e.g., `[Check ammo : [Q] [18/30]]`) instead of approximate ranges (`<30`, `<20`, `<10`).
- **LethalRPG Strength UI in [J] Menu**:
  - Replaced the outdated percentage reduction display (`-40% > -60% weight`) with exact progression capacity thresholds (`9 lb > 14 lb weight`).
  - Removed outdated `// max reduction: 1` detail lines and updated skill description to clearly reflect the zero-movement-penalty weight threshold mechanism.
- **BetterArmory Fire Axe Rebalanced**:
  - Enemy hit force set to **5**.
  - Swinging consumes **0.20f stamina** (exactly 2x the stamina cost of Piggy's Axe at 0.10f).
- **Removed LateGameUpgrades**: Completely stripped `LateGameUpgrades` and all associated custom silver bullet banishment hooks from the modpack and custom patches.
- **LethalConstellations Routing Fix**: Resolved empty `defaultMoon` entries for generated constellations (`Argon`, `Bloody`, `Fun`, `MoonUnlockable`, `Oldred`, `Temple`, `Trials`, `Volcanic`) ensuring routing confirmation works without errors.

---

## [1.2.0] - 2026-11-09
### Added
- **Anomalies Mod (`Y4NGZ313-Anomalies-1.3.0` & `Y4NGZ313-Y4NGZCore-1.0.13`)**:
  - Integrated new anomalous creatures: Moder, Beetle Bull, Harmonic, Eye Monster, Crooked Choir, Hushdoll, Passenger, Snipjack, and Simon Says.
  - Rebalanced hits required to defeat killable mobs and enforced true unkillable immunity via `SonOfCompany_CustomPatches`.
- **SellBodiesFixed (`Entity378-SellBodiesFixed-1.14.1`)**:
  - Replaced Enhanced Monsters with the more stable SellBodiesFixed, allowing players to drag and sell defeated enemy corpses for scrap credits.
- **New Weapons & Gear**:
  - **Speedloader**: Quickly reloads 6 bullets into Piggy's Revolver when the cylinder is open ($80, 0.5 lb).
  - **Ammo Box**: Pre-packed box containing 4 Speedloaders ($300, 3 lb).
  - **Tactical Belt**: Ammunition belt with custom HUD reserve display, upgradeable via Terminal command `buy larger belt slot` ($50/level, max 6 slots).
- **Ghost Girl Banishment**: Silver Bullets ($500) can now shoot down and banish the Ghost Girl (`DressGirlAI`).

### Changed & Fixed
- **Replaced**: Removed `VELD-Enhanced_Monsters` in favor of `Entity378-SellBodiesFixed`.
- **LethalRPG Strength Rework**:
  - Implemented progressive arithmetic formula: `Strength(L) = 5 + L*i + L*(L-1)` lb carry weight limit.
  - Zero stamina penalty applied while carrying weight within your Strength threshold.
- **Weapon Stats Rebalance**:
  - Piggy Revolver: Distance-scaled damage (close/mid/far) with double damage headshots.
  - Piggy Axe: Sits at an exact average hit force of 2.5 (alternating 2 and 3).
  - BetterArmory: Tuned Grenade Launcher (8m radius), Kar98K, X18 Pistol, RPG-7 (5m/3m), Chainsaw (2 dmg/tick); removed MX16A4 from the Store.
  - Fixed player animator controller glitches when switching between Piggy weapons and BetterArmory firearms.
- **Performance & RAM Leak Fix**:
  - Automatic Garbage Collection (`GC.Collect()`) and visual asset unloading (`Resources.UnloadUnusedAssets()`) every 3 minutes, at round boundaries, during ship takeoff, and when despawning scrap.

---

## [1.1.0] - 2026-10-31
### Added
- **Moons & Variety**: Integrated Wesley's Moons, Wesley's Interiors, Custom Story Logs, and new enemy variants.
- **Upgrades**: Added LateGame Upgrades for deeper end-game progression.
- **Optimization**: Added CullFactory and AsyncLoggers for smoother performance and FPS boost.
- **QoL**: Added Ultrawide monitor support, customizable crosshairs, and TooManySuits.

### Changed & Fixed
- **Modpack Rebrand**: Officially renamed modpack to **SonOfCompany** with a new custom icon.
- **Weapon System & Store Balance**:
  - Renamed Better Armory revolver to **Armory Revolver** (uses *Small Caliber Rounds* from HUD reserve).
  - Added Piggy's manual cylinder **Revolver** (80 credits) and **Revolver Ammo** (20 credits/round) directly to the Terminal Store.
- **Configs Optimized**: Tuned OpenBodyCams (15 FPS cap, shorter render distance) to reduce stuttering on multi-cam ships.
