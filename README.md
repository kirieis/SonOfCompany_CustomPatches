# SonOfCompany Custom Patches

Version: 1.5.0 | BepInEx Plugin | Lethal Company v81+

Companion Harmony patch plugin for the **SonOfCompany** Thunderstore modpack. Fixes engine and cross-mod bugs, rebalances store items and weapons, and adds custom gameplay mechanics.

---

## How to Patch GitHub Files into the Game
1. Download the packaged files from this repository:
   - `SonOfCompany_CustomPatches.dll`
   - `roulette_spin.mp3` (if included)
2. Open your **SonOfCompany** profile folder in Thunderstore Mod Manager / r2modman (`Settings` -> `Browse profile folder`), then open `BepInEx\plugins\`.
3. Create (or open) the folder `BepInEx\plugins\SonOfCompany_CustomPatches\` and paste `SonOfCompany_CustomPatches.dll` (and `roulette_spin.mp3`) inside it, overwriting any existing files.

---

## Build from Source (Optional)
If you prefer to compile `SonOfCompany_CustomPatches.dll` yourself from source:
1. Install **.NET SDK** (supporting `netstandard2.1`).
2. Ensure `SonOfCompany_CustomPatches.csproj` references point to your Lethal Company `Managed\` and `BepInEx\core\` + `BepInEx\plugins\` assemblies.
3. Run:
   ```
   dotnet build SonOfCompany_CustomPatches.csproj -c Release
   ```
4. Copy the compiled `bin\Release\netstandard2.1\SonOfCompany_CustomPatches.dll` into `BepInEx\plugins\SonOfCompany_CustomPatches\`.

---

## License
`SonOfCompany_CustomPatches` (original patch code and configuration) is licensed under the **MIT License**.
All third-party mods remain the property of their respective authors and are not redistributed in this repository; Thunderstore Mod Manager downloads them directly from their official pages.

---

## What's New in v1.5.0
- **Broken Revolver Component Overhaul**: Replaced `RevolverItem` on Broken Revolver scrap with dedicated `BrokenRevolverItem` (`BrokenReload`, `BrokenOpenCylinder`, `BrokenCloseCylinder`, `BrokenSpinCylinder`, `BrokenShoot`, `BrokenCheckAmmo` no-op methods) — zero gun UI and zero revolver actions.
- **Dropship Full Ammo & Bonus Magazine**: Purchased Revolver drops with 6 bullets loaded; purchased M16A Rifle drops with 30 bullets loaded plus 1 additional Magazine.
- **M16A Rifle Exact Ammo Counter**: Fixed `[HarmonyPatch]` attribute on `PiggyPatches` so `[Q]` displays exact `[<ammosLoaded>/30]` instead of `<10` / `<20` / `<30`.
- **Map Loading Freeze & Scrap Summary Fix**: Fixed `WeatherRegistry.WeatherManager.GetCurrentWeather` NRE on disconnect/re-land, tuned `LevelLoadingWatchdog` (25s total timeout, 12s post-gen stall recovery, 0.5s settle delay), blocked duplicate `openingDoorsSequence()` calls, fixed blank `Value:` scan nodes, and added `totalScrapValueInLevel` recalculation fallback to prevent `COLLECTED: X / 0`.
- **ResolutionAdjust Patch**: Hooks `Pixel Resolution` `TMP_Dropdown` to add `1070x647 (Mid)` between Vanilla (`860x520`) and HD (`1280x774`), and removes/caps options above Full HD (`1920x1161`).
- **Performance Optimizations**: Enabled mipmap streaming, async texture upload tuning, `Physics.reuseCollisionCallbacks`, and `ThreadPriority.BelowNormal` background loading without altering gameplay mechanics.
- **Store & Terminal Fixes**: Fallback substitution for `[buyableItemsList]`, `[buyableVehiclesList]`, `[unlockablesSelectionList]`; `Ship Inventory` moved under `SHIP UPGRADES:`; synced request and confirm prices across all items, vehicles, and unlockables.
- **Modpack Additions**: Added `seechela-Camera_Overhaul-1.4.1`.

---

## Modpack Dependencies & Licenses

| Mod | Author | License |
|---|---|---|
| BepInExPack | BepInEx | LGPL-2.1 |
| LethalLevelLoader | IAmBatby | MIT |
| LethalLib | Evaisa | MIT |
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
| Other included mods | Respective Authors | See each mod's Thunderstore / GitHub page |
