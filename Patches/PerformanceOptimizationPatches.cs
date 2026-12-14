using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SonOfCompany_CustomPatches.Patches
{
    /// <summary>
    /// Safe CPU, RAM, and GPU optimizations that preserve 100% of gameplay mechanics.
    /// Also suppresses per-frame MissingFieldException spam in CameraOverhaul v1.4.1 on Lethal Company v81.
    /// </summary>
    [HarmonyPatch]
    public static class PerformanceOptimizationPatches
    {
        private static bool _applied = false;
        private static bool _dynamicPatched = false;

        public static void ApplyPatches(Harmony harmony)
        {
            if (_dynamicPatched || harmony == null) return;
            _dynamicPatched = true;

            try
            {
                // CameraOverhaul.ShipMotionTracker.GetLocalShipShakePhases accesses removed v81 field
                // StartOfRound.timeWhenShipStartedLeaving every LateUpdate, throwing MissingFieldException every frame!
                Type trackerType = AccessTools.TypeByName("CameraOverhaul.ShipMotionTracker");
                MethodInfo shakeMethod = trackerType != null ? AccessTools.Method(trackerType, "GetLocalShipShakePhases") : null;
                if (shakeMethod != null)
                {
                    harmony.Patch(
                        shakeMethod,
                        prefix: new HarmonyMethod(typeof(PerformanceOptimizationPatches), nameof(GetLocalShipShakePhases_Prefix)),
                        finalizer: new HarmonyMethod(typeof(PerformanceOptimizationPatches), nameof(SuppressMissingField_Finalizer))
                    );
                    CustomPatchesPlugin.Log.LogInfo("[PerfOpt] Patched CameraOverhaul.ShipMotionTracker.GetLocalShipShakePhases to stop per-frame MissingFieldException.");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[PerfOpt] Optional CameraOverhaul compat patch skipped: {ex.Message}");
            }
        }

        private static bool GetLocalShipShakePhases_Prefix(ref float takeoff, ref float landing)
        {
            takeoff = 0f;
            landing = 0f;
            var sor = StartOfRound.Instance;
            if (sor == null) return false;

            // Safely approximate landing/leaving shake without accessing removed field timeWhenShipStartedLeaving
            if (sor.shipIsLeaving)
            {
                takeoff = 0.5f;
            }
            else if (!sor.inShipPhase && !sor.shipHasLanded)
            {
                landing = 0.5f;
            }
            return false;
        }

        private static Exception SuppressMissingField_Finalizer(Exception __exception)
        {
            if (__exception is MissingFieldException)
                return null;
            return __exception;
        }

        [HarmonyPatch(typeof(StartOfRound), "Awake")]
        [HarmonyPostfix]
        private static void StartOfRound_Awake_Optimize()
        {
            if (_applied) return;
            _applied = true;

            try
            {
                QualitySettings.streamingMipmapsActive = true;
                QualitySettings.asyncUploadTimeSlice = 2;
                QualitySettings.asyncUploadBufferSize = 16;

                Application.backgroundLoadingPriority = ThreadPriority.BelowNormal;

                Physics.reuseCollisionCallbacks = true;

                CustomPatchesPlugin.Log.LogInfo("[PerfOpt] Applied safe CPU/RAM/GPU optimizations (mipmap streaming, async upload, collision reuse).");
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[PerfOpt] Error applying optimizations: {ex.Message}");
            }
        }
    }
}
