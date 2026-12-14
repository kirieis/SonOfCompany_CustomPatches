using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SonOfCompany_CustomPatches
{
    [BepInPlugin(ModGUID, ModName, ModVersion)]
    [BepInDependency("DevEisia.PiggyVarietyMod", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("cucumis.lethalrpg", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("FlipMods.BetterStamina", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Entity378.SellBodiesFixed", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("mrov.WeatherRegistry", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Borgez.CombatMode", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("consequential.Oxygen", BepInDependency.DependencyFlags.SoftDependency)]
    public class CustomPatchesPlugin : BaseUnityPlugin
    {
        public const string ModGUID = "com.sonofcompany.custompatches";
        public const string ModName = "SonOfCompany Custom Patches";
        public const string ModVersion = "1.5.0";

        public static CustomPatchesPlugin Instance { get; private set; }
        public static ManualLogSource Log => Instance.Logger;
        public static Harmony HarmonyInstance { get; private set; }

        // LethalRPG Strength Configs
        public static ConfigEntry<int> StrengthMaxLevel { get; private set; }
        public static ConfigEntry<float> StrengthInitialStep { get; private set; }

        // LethalRPG Sharp Eyes Configs
        public static ConfigEntry<int> SharpEyesMaxLevel { get; private set; }
        public static ConfigEntry<int> SharpEyesBasePrice { get; private set; }
        public static ConfigEntry<float> SharpEyesPriceMultiplier { get; private set; }
        public static ConfigEntry<float> SharpEyesFogBonusPerLevel { get; private set; }

        // Weapon damage
        public static ConfigEntry<int> RifleHitDamage { get; private set; }
        public static ConfigEntry<int> RevolverHitDamage { get; private set; }

        // Enemies
        public static ConfigEntry<int> BeetleBullHP { get; private set; }

        // Landmine generation
        public static ConfigEntry<bool> LandmineGroundCheck { get; private set; }
        public static ConfigEntry<int> LandmineMaxPerRound { get; private set; }
        public static ConfigEntry<int> LandmineMaxPerRoundMinefield { get; private set; }

        // Memory / Performance
        public static ConfigEntry<bool> AggressiveMemoryCleanup { get; private set; }

        private void Awake()
        {
            Instance = this;

            // Bind Configurations
            StrengthMaxLevel = Config.Bind("LethalRPG - Strength", "MaxLevel", 5, "Maximum level for Strength skill.");
            StrengthInitialStep = Config.Bind("LethalRPG - Strength", "InitialStep_i", 1.0f, "Initial progression increment 'i' (supports up to 2 decimal places, e.g. 1.00).");

            SharpEyesMaxLevel = Config.Bind("LethalRPG - Sharp Eyes", "MaxLevel", 5, "Maximum level for Sharp Eyes skill.");
            SharpEyesBasePrice = Config.Bind("LethalRPG - Sharp Eyes", "BasePrice", 70, "Base price ($) for Sharp Eyes.");
            SharpEyesPriceMultiplier = Config.Bind("LethalRPG - Sharp Eyes", "PriceMultiplier", 2.0f, "Price multiplier per level for Sharp Eyes.");
            SharpEyesFogBonusPerLevel = Config.Bind("LethalRPG - Sharp Eyes", "FogBonusPerLevel", 0.1f, "Fog visibility bonus per level (0.1 = +10% fog visibility).");

            RifleHitDamage = Config.Bind("Weapons", "RifleHitDamage", 2, "Fixed hit damage of the M16A Rifle against monsters, regardless of distance.");
            RevolverHitDamage = Config.Bind("Weapons", "RevolverHitDamage", 5, "Fixed hit damage of the Revolver (normal ammo) against monsters, regardless of distance. Execution Bullet still kills instantly.");

            BeetleBullHP = Config.Bind("Enemies", "BeetleBullHP", 8, "Base hit points (hits to kill) for Beetle Bull before quota scaling.");

            LandmineGroundCheck = Config.Bind("Landmines", "GroundCheck", true, "Despawn landmines that generated floating in mid-air, on narrow wall beams, or off walkable NavMesh.");
            LandmineMaxPerRound = Config.Bind("Landmines", "MaxPerRound", 12, "Maximum number of landmines per round when the weather is not Minefield (0 = no limit).");
            LandmineMaxPerRoundMinefield = Config.Bind("Landmines", "MaxPerRoundMinefield", 40, "Maximum number of landmines per round when the weather includes Minefield (0 = no limit).");

            AggressiveMemoryCleanup = Config.Bind("Performance", "AggressiveMemoryCleanup", true, "Automatically garbage-collect and unload unused assets between moons and days to stop memory leaks.");

            // Initialize CombatMode Toggle Config
            Patches.CombatModeEnhancedPatches.InitConfig(Config);

            HarmonyInstance = new Harmony(ModGUID);

            try
            {
                Logger.LogInfo("Applying SonOfCompany Custom Patches v1.5.0...");
                HarmonyInstance.PatchAll(System.Reflection.Assembly.GetExecutingAssembly());

                Patches.LethalLevelLoaderCompatPatches.ApplyPatches(HarmonyInstance);
                Patches.LethalModDataLibFixPatches.ApplyPatches(HarmonyInstance);
                Patches.WeatherRegistryPatches.ApplyPatches(HarmonyInstance);
                Patches.MoonsCatalogueFixPatches.ApplyPatches(HarmonyInstance);
                Patches.PerformanceOptimizationPatches.ApplyPatches(HarmonyInstance);

                Logger.LogInfo("All SonOfCompany Custom Patches applied successfully!");

                // Initialize Roulette audio loading
                Patches.RouletteAudioManager.Initialize(this);
            }
            catch (Exception ex)
            {
                Logger.LogError($"Error applying patches: {ex}");
            }
        }
    }
}
