# SonOfCompany Custom Patches

Version: 1.5.1 | BepInEx Plugin | Lethal Company v81+

Source code repository for the companion Harmony patch plugin of the **SonOfCompany** Thunderstore modpack. This repository contains only C# source code, assets (`roulette_spin.mp3`), and the `build_all.bat` compiler script (no precompiled `.dll` binaries are stored in this repository).

---

## Requirements to Compile
1. Install the **.NET SDK** (supporting `netstandard2.1`, with `dotnet` available in `PATH`).
2. Have **Lethal Company** and the **SonOfCompany** modpack installed (via Thunderstore Mod Manager, r2modman, or manually in your game folder).

---

## How to Compile and Patch into the Game

### Step 1: Download the Source Repository
Clone or download this repository as a ZIP and extract it to any folder on your PC.

### Step 2: Set Your Game & BepInEx Paths
By default, `SonOfCompany_CustomPatches.csproj` and `build_all.bat` look for:
- `LETHAL_COMPANY_MANAGED`: `<GameFolder>\Lethal Company_Data\Managed`
- `BEPINEX_DIR`: `<ProfileOrGameFolder>\BepInEx`

If your Lethal Company installation or Thunderstore/r2modman profile is in a different location, either:
- **Option A (Recommended - Command Prompt)**: Set the two environment variables before running `build_all.bat`:
  ```bat
  set LETHAL_COMPANY_MANAGED=C:\Program Files (x86)\Steam\steamapps\common\Lethal Company\Lethal Company_Data\Managed
  set BEPINEX_DIR=C:\Users\YOUR_NAME\AppData\Roaming\r2modmanPlus-local\LethalCompany\profiles\SonOfCompany\BepInEx
  ```
- **Option B (Edit File)**: Open `build_all.bat` (or `SonOfCompany_CustomPatches.csproj`) in a text editor and replace the default `LETHAL_COMPANY_MANAGED` and `BEPINEX_DIR` paths with your own paths.

### Step 3: Compile the DLL (`build_all.bat`)
Run one of the following commands from the repository root:
- **Compile only** (outputs clean DLLs to `compiled_dlls\SonOfCompany_CustomPatches\SonOfCompany_CustomPatches.dll`):
  ```bat
  build_all.bat
  ```
- **Compile and automatically install into the game** (builds and copies `SonOfCompany_CustomPatches.dll` + `roulette_spin.mp3` into `%BEPINEX_DIR%\plugins\SonOfCompany_CustomPatches\`):
  ```bat
  build_all.bat deploy
  ```
- **Compile a specific project** (if multiple mod folders exist in the repository):
  ```bat
  build_all.bat SonOfCompany_CustomPatches
  ```

### Step 4: Manual Patching (if you used `build_all.bat` without `deploy`)
1. Open your **SonOfCompany** profile folder in Thunderstore Mod Manager / r2modman (`Settings` -> `Browse profile folder`), then open `BepInEx\plugins\`.
2. Create (or open) the folder `BepInEx\plugins\SonOfCompany_CustomPatches\`.
3. Copy both files into that folder (overwrite if prompted):
   - `compiled_dlls\SonOfCompany_CustomPatches\SonOfCompany_CustomPatches.dll`
   - `roulette_spin.mp3` (from the repository root)

---

## License
`SonOfCompany_CustomPatches` (original patch code and configuration) is licensed under the **MIT License**.
All third-party mods remain the property of their respective authors and are not redistributed in this repository; Thunderstore Mod Manager downloads them directly from their official pages.

---

## What's New in v1.5.1
- **Harmony Patch Recovery & Resilience (`Plugin.cs`, `PiggyPatches.cs`)**:
  - Fixed `PiggyPatches` targeting explicit interface `EnemyAICollisionDetect.IHittable.Hit` cleanly via `ApplyManualWeaponPatches` and isolated each `[HarmonyPatch]` class inside per-class `try/catch` blocks, restoring full execution of `ItemRegistryPatches` (`buyableItemsList`, `Execution Bullet`, custom weapon prices, `Ship Inventory` under `SHIP UPGRADES:`), `ResolutionAdjustPatches` (`1070x647` Mid preset and `1920x1161` cap), `CombatModeEnhancedPatches` (stance toggle + Brawler Lv3 synergy), `InteriorOxyStationPatches`, and `ScrapSpawningFixPatches`.
- **Scrap Value Scaling (`EnemyScalingPatches.cs`)**:
  - Default scrap value baseline raised to **1.15x** original value (`Scrap.BaseValueMultiplier = 1.15`), multiplying by another **1.15x** every **2** fulfilled quotas (`Scrap.QuotaValueMultiplier = 1.15`, `Scrap.QuotaValueInterval = 2`).
- **Expanded Weather Combinations (`zigzag.combinedweatherstoolkit.cfg`, `mrov.WeatherRegistry.cfg`)**:
  - Registered 16 Vanilla + Wesley combined/progressing weathers (keeping `Hallowed` and `Forsaken` disabled), raised `Global weight modifier` to `1.0`, and rebalanced `Default weight` + `WeatherToWeather weights` for diverse random weather progression.
- **BaconMemory Removed**:
  - Removed `BaconMemory` completely from the modpack dependencies, game plugins, and configs.

## Highlights from v1.5.0
- **Quit-to-Menu Moons Catalogue & Ship Door Recovery**:
  - Added `MoonsCatalogueFixPatches`: prevents `NullReferenceException` in `DawnLib` `HideResults` when runtime-cloned items lack `DawnItemInfo`, refreshes `Dawn.Internal.TerminalRefs` (`MoonCatalogueNode`), re-binds `LethalLevelLoader.TerminalManager` and `LethalMoonUnlocks` on Lobby #2+, and resolves `[planetTime]` / `[companyBuyingPercent]` without touching Store logic.
  - Updated `WeatherRegistryPatches`: sanitizes `TimeOfDay.effects` before `StartupManager.Init` on Lobby #2+ and prevents startup exceptions from aborting subsequent `Terminal.Start` patches.
  - Updated `LevelLoadingWatchdogPatches`: wraps `openingDoorsSequence()` in `SafeOpeningDoorsWrapper`, guards `TimeOfDay.effects` bounds, directly opens `HangarShipDoor` animators if `openingDoorsSequence` stalls or throws mid-coroutine, and blocks duplicate `openingDoorsSequence()` calls.
- **Distance-Independent Weapon Hit Damage**:
  - Intercepts `EnemyAICollisionDetect.Hit`, `EnemyAI.HitEnemyOnLocalClient`, and `EnemyAI.HitEnemy` (plus point-blank spherecast fallback) so **M16A Rifle** always deals **2** hit damage and **Store Revolver (normal ammo)** always deals **5** hit damage regardless of distance, while **Execution Revolver** always instant-kills all monsters (including immortal anomalies, even on the final Execution Bullet).
- **Landmine Placement Validation & Cap**:
  - Added `LandminePlacementFixPatches`: validates flat floor normal, 4-corner disc footprint support (despawns mines perched in mid-air on narrow wall beams), walkable NavMesh proximity, and 1.85m minimum spacing, and caps landmines at 12 per round on normal weather (40 on Minefield).
  - Added `LandmineVisibilityFixPatches`: ensures `Landmine` renderers and materials are enabled and valid on spawn.
- **Forsaken & Hallowed Weather Removal**:
  - Disabled `Forsaken`, `Forsaken Storm`, `Hallowed`, `Flooded + Hallowed`, and `Hallowed Eclipse` in `mrov.WeatherRegistry.cfg` (`Default weight = 0`) and added runtime `PurgeForsakenWeather()` to clear `Forsaken` even from existing save files.
- **Beetle Bull HP Sync**:
  - Bound configurable `BeetleBullHP` (default **8** hits, matching `y4ngz.lethalcompany.beetlebull.cfg`).
- **Broken Revolver Component Overhaul**:
  - Replaced `RevolverItem` on Broken Revolver scrap with dedicated `BrokenRevolverItem` no-op methods and zero gun UI.
- **Dropship Full Ammo & Exact Rifle Ammo Counter**:
  - Purchased Revolver drops with 6 bullets loaded; purchased M16A Rifle drops with 30 bullets loaded plus 1 bonus Magazine; pressing `[Q]` on M16A Rifle shows exact `[<ammosLoaded>/30]`.
- **Store, LethalRPG Team Budget, Resolution & Performance**:
  - Fallback substitution for `[buyableItemsList]`, `[buyableVehiclesList]`, `[unlockablesSelectionList]`; `Ship Inventory` under `SHIP UPGRADES:`; full request/confirm price sync.
  - LethalRPG `UpgradeOwnership = Team`, `TakeShareFromGroupCredits = false`, Team Budget = `50% surplus + 50% overtime bonus`.
  - ResolutionAdjust patched with `1070x647 (Mid)` preset and Full HD (`1920x1161`) cap.
  - Safe CPU/RAM/GPU optimizations plus `CameraOverhaul` v81 per-frame `MissingFieldException` suppression and Unity `InputSystem` fix for Russian Roulette `[R]`.

---

## Modpack Dependencies & Licenses

| Mod | Author | License |
|---|---|---|
| BepInExPack | BepInEx | LGPL-2.1 |
| LethalLevelLoader | IAmBatby | MIT |
| LethalLib | Evaisa | MIT |
| DawnLib | TeamXiaolan | MIT (see mod page) |
| MrovLib / WeatherRegistry | mrov | LGPL-3.0 |
| BiggerShip / WeatherTweaks | mrov | CC BY-NC-ND 4.0 |
| CSync | Sigurd | CC BY-NC-SA 4.0 |
| OdinSerializer | Lordfirespeed | Apache-2.0 |
| LethalNetworkAPI | xilophor | LGPL-3.0 |
| LethalCompany_InputUtils | Rune580 | LGPL-3.0 |
| LethalModDataLib | MaxWasUnavailable | LGPL-3.0 |
| AsyncLoggers / MonkeyInjectionLibrary | mattymatty | LGPL-3.0 |
| MonoDetour / MonoDetour_BepInEx_5 | MonoDetour | MIT |
| AutoHookGenPatcher / TypeLoadExceptionFixer | Hamunii | MIT |
| OpenLib / darmuhsTerminalStuff | darmuh | MIT |
| LethalRPG | Cucumis | MIT |
| EladsHUDPlus | SleepyMiles | GPL-3.0 |
| ResolutionAdjust | SleepyMiles | See mod's Thunderstore / GitHub page |
| LethalSponge | Scoops | MIT |
| OpenBodyCams / PathfindingLagFix / PathfindingLib | Zaggy1024 | MIT |
| CombatMode | Borgez | MIT |
| DungeonGenerationPlus | Alice | MIT |
| JLL | JacobG5 | MIT |
| itolib | pacoito | MIT |
| Extend_Deadline / Scrap_Insurance | WhiteSpike | MIT |
| TooManySuits | Verity | MIT |
| MaskedInvisFix | VirusTLNR | MIT |
| Y4NGZInteractions | Y4NGZ313 | MIT |
| MirageCore / OpusDotNet | qwbarch | MIT |
| Mirage | qwbarch | CC BY-NC-ND 4.0 |
| Concentus | qwbarch | BSD-3-Clause (Various) |
| NAudio | Bobbie / NAudio | MIT |
| Universal_Radar | ScienceBird | CC0 1.0 |
| TerraMesh | v0xx | CC BY-NC 4.0 |
| LCCutscene | IntegrityChaos | CC BY-NC-SA 4.0 |
| AddonFusion | Lega | CC BY-NC-SA 4.0 |
| CullFactory | fumiko | Custom (Copyright 2024 CullFactory Team) |
| LethalCasinoPlus | cernymatnyskutr | GPL (ffmpeg) / See mod page |
| Camera_Overhaul / Operator / MuchBetterEmotes | seechela | See mod's Thunderstore / GitHub page |
| LazyMoons | 9_7_8 | See mod's Thunderstore / GitHub page |
| AlwaysPickup | NutNutty | See mod's Thunderstore / GitHub page |
| BeegOptimizations | TheDrillTeam | See mod's Thunderstore / GitHub page |
| Other included mods | Respective Authors | See each mod's Thunderstore / GitHub page |
