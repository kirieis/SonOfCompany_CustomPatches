using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace SonOfCompany_CustomPatches.Patches
{
    /// <summary>
    /// Validates and caps Landmine spawns on the server:
    /// 1. Despawns landmines floating in mid-air, perched on narrow wall beams/railings (4-corner footprint support check),
    ///    tilted on steep geometry, or placed off walkable NavMesh.
    /// 2. Removes stacked/overlapping landmines that spawned too close together on non-Minefield days.
    /// 3. Caps total landmines per round (configurable: lower cap normally, higher cap during Minefield weather).
    /// </summary>
    [HarmonyPatch]
    public static class LandminePlacementFixPatches
    {
        private const float MaxHeightAboveGround = 0.65f;
        private const float FootprintRadius = 0.42f;
        private const float MaxFootprintElevationDelta = 0.25f;
        private const float MinSurfaceNormalY = 0.85f;
        private const float MaxNavMeshDistance = 1.15f;
        private const float MaxNavMeshVerticalDelta = 0.70f;
        private const float MinSpacingNormalWeather = 1.85f;

        private static readonly Vector3[] FootprintOffsets = new Vector3[]
        {
            new Vector3(FootprintRadius, 0f, 0f),
            new Vector3(-FootprintRadius, 0f, 0f),
            new Vector3(0f, 0f, FootprintRadius),
            new Vector3(0f, 0f, -FootprintRadius)
        };

        private static bool IsMinefieldWeather(SelectableLevel level)
        {
            try
            {
                var weather = WeatherRegistry.WeatherManager.GetCurrentWeather(level);
                string name = weather != null ? weather.Name : null;
                return !string.IsNullOrEmpty(name) && name.IndexOf("Minefield", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryRaycastFloorIgnoringMine(Transform mineRoot, Vector3 origin, float maxDist, int mask, out RaycastHit floorHit)
        {
            floorHit = default;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, maxDist, mask, QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return false;

            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col == null) continue;
                if (mineRoot != null && (col.transform == mineRoot || col.transform.IsChildOf(mineRoot)))
                    continue;
                if (col.GetComponentInParent<Landmine>() != null)
                    continue;

                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    floorHit = hits[i];
                    found = true;
                }
            }
            return found;
        }

        private static bool IsValidMinePlacement(Landmine mine)
        {
            if (mine == null) return false;

            int mask = StartOfRound.Instance != null ? StartOfRound.Instance.collidersAndRoomMaskAndDefault : ~0;
            Transform root = mine.transform.root != null && mine.transform.GetComponentInParent<NetworkObject>() != null
                ? mine.transform.GetComponentInParent<NetworkObject>().transform
                : mine.transform;

            Vector3 pos = mine.transform.position;
            float lift = 0.40f;
            float maxRay = lift + MaxHeightAboveGround;

            // 1. Center downward raycast must hit a flat horizontal surface directly underneath
            if (!TryRaycastFloorIgnoringMine(root, pos + Vector3.up * lift, maxRay, mask, out RaycastHit centerHit))
                return false;

            if (centerHit.normal.y < MinSurfaceNormalY)
                return false;

            // 2. All 4 perimeter points of the mine disc must ALSO rest on floor at the same elevation!
            // This eliminates mines spawned on narrow horizontal wall I-beams, pipes, railings, or ledges in mid-air.
            for (int i = 0; i < FootprintOffsets.Length; i++)
            {
                Vector3 cornerOrigin = pos + FootprintOffsets[i] + Vector3.up * lift;
                if (!TryRaycastFloorIgnoringMine(root, cornerOrigin, maxRay + 0.15f, mask, out RaycastHit cornerHit))
                    return false;

                if (cornerHit.normal.y < MinSurfaceNormalY)
                    return false;

                if (Mathf.Abs(cornerHit.point.y - centerHit.point.y) > MaxFootprintElevationDelta)
                    return false;
            }

            // 3. Must be on or immediately adjacent to walkable NavMesh (eliminates inaccessible ceiling/shaft beams)
            if (!NavMesh.SamplePosition(centerHit.point, out NavMeshHit navHit, MaxNavMeshDistance, NavMesh.AllAreas))
                return false;

            if (Mathf.Abs(navHit.position.y - centerHit.point.y) > MaxNavMeshVerticalDelta)
                return false;

            return true;
        }

        private static void DespawnMine(Landmine mine)
        {
            if (mine == null) return;
            var netObj = mine.GetComponentInParent<NetworkObject>() ?? mine.GetComponent<NetworkObject>();
            if (netObj != null && netObj.IsSpawned)
            {
                netObj.Despawn(true);
            }
            else
            {
                UnityEngine.Object.Destroy(netObj != null ? netObj.gameObject : mine.gameObject);
            }
        }

        private static void ValidateAndCapLandmines(RoundManager rm, string stage)
        {
            if (rm == null || !rm.IsServer) return;

            try
            {
                var found = UnityEngine.Object.FindObjectsOfType<Landmine>();
                if (found == null || found.Length == 0) return;

                var mines = new List<Landmine>(found);
                bool minefield = IsMinefieldWeather(rm.currentLevel);

                int invalidSpotRemoved = 0;
                if (CustomPatchesPlugin.LandmineGroundCheck.Value)
                {
                    for (int i = mines.Count - 1; i >= 0; i--)
                    {
                        var m = mines[i];
                        if (m == null) { mines.RemoveAt(i); continue; }
                        if (!IsValidMinePlacement(m))
                        {
                            DespawnMine(m);
                            mines.RemoveAt(i);
                            invalidSpotRemoved++;
                        }
                    }

                    // Remove overlapping / clustered duplicates on normal non-Minefield days
                    if (!minefield && mines.Count > 1)
                    {
                        float minSqr = MinSpacingNormalWeather * MinSpacingNormalWeather;
                        var accepted = new List<Landmine>(mines.Count);
                        for (int i = 0; i < mines.Count; i++)
                        {
                            var candidate = mines[i];
                            if (candidate == null) continue;
                            bool tooClose = false;
                            Vector3 cPos = candidate.transform.position;
                            for (int j = 0; j < accepted.Count; j++)
                            {
                                if ((accepted[j].transform.position - cPos).sqrMagnitude < minSqr)
                                {
                                    tooClose = true;
                                    break;
                                }
                            }
                            if (tooClose)
                            {
                                DespawnMine(candidate);
                                invalidSpotRemoved++;
                            }
                            else
                            {
                                accepted.Add(candidate);
                            }
                        }
                        mines = accepted;
                    }
                }

                int cap = minefield ? CustomPatchesPlugin.LandmineMaxPerRoundMinefield.Value : CustomPatchesPlugin.LandmineMaxPerRound.Value;
                int removedExtra = 0;
                if (cap > 0 && mines.Count > cap)
                {
                    int seed = StartOfRound.Instance != null ? StartOfRound.Instance.randomMapSeed : 0;
                    var rng = new System.Random(seed + 4242);
                    for (int i = mines.Count - 1; i > 0; i--)
                    {
                        int j = rng.Next(i + 1);
                        var tmp = mines[i]; mines[i] = mines[j]; mines[j] = tmp;
                    }
                    for (int i = mines.Count - 1; i >= cap; i--)
                    {
                        DespawnMine(mines[i]);
                        mines.RemoveAt(i);
                        removedExtra++;
                    }
                }

                if (invalidSpotRemoved > 0 || removedExtra > 0 || stage == "SpawnMapObjects")
                {
                    CustomPatchesPlugin.Log.LogInfo($"[LandmineFix:{stage}] invalid/floating removed={invalidSpotRemoved}, over-cap removed={removedExtra}, remaining={mines.Count} (cap={cap}, minefieldWeather={minefield}).");
                }
            }
            catch (Exception ex)
            {
                CustomPatchesPlugin.Log.LogWarning($"[LandmineFix:{stage}] Error validating landmines: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(RoundManager), "SpawnMapObjects")]
        [HarmonyPostfix]
        private static void SpawnMapObjects_Postfix(RoundManager __instance)
        {
            ValidateAndCapLandmines(__instance, "SpawnMapObjects");
        }

        [HarmonyPatch(typeof(RoundManager), "FinishGeneratingNewLevelClientRpc")]
        [HarmonyPostfix]
        private static void FinishGeneratingNewLevel_Postfix(RoundManager __instance)
        {
            ValidateAndCapLandmines(__instance, "FinishGeneratingLevel");
        }
    }
}
