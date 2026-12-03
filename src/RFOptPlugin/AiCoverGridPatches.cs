using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch(typeof(CoverManager), "SetupCoverGrid")]
internal static class AiCoverGridRebuildPatch
{
    private static void Postfix(CoverManager __instance)
    {
        if (!RFOptPerf.ProfileEnabled) return;
        try
        {
            AiCoverGrid.Refresh(__instance);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RFOpt] cover grid rebuild failed: " + e.GetType().Name);
        }
    }
}

[HarmonyPatch(typeof(CoverManager), nameof(CoverManager.IsInCqcCell))]
internal static class AiCqcCellBoundaryPatch
{
    private static bool Prefix(CoverManager __instance, Vector3 position, ref bool __result)
    {
        if (!RFOptPerf.ProfileEnabled) return true;
        try
        {
            if (AiCoverGrid.TryGetCell(__instance, position, out int x, out int y))
            {
                bool[,] cells = AiCoverGrid.CqcCells(__instance);
                if (cells != null && x < cells.GetLength(0) && y < cells.GetLength(1))
                {
                    __result = cells[x, y];
                    return false;
                }
            }
        }
        catch
        {
        }
        return true;
    }
}

[HarmonyPatch(typeof(CoverManager), nameof(CoverManager.GetCoverPositionAgainstTarget))]
internal static class AiCoverTargetNeighborPatch
{
    private static void Postfix(CoverManager __instance, Vector3 point, Vector3 target, ref CoverPoint __result)
    {
        if (__result != null || !RFOptPerf.ProfileEnabled) return;
        try
        {
            __result = AiCoverGrid.Find(__instance, point, target, false);
        }
        catch
        {
        }
    }
}

[HarmonyPatch(typeof(CoverManager), nameof(CoverManager.GetCoverPositionAgainstDirection))]
internal static class AiCoverDirectionNeighborPatch
{
    private static void Postfix(CoverManager __instance, Vector3 point, Vector3 direction, ref CoverPoint __result)
    {
        if (__result != null || !RFOptPerf.ProfileEnabled) return;
        try
        {
            __result = AiCoverGrid.Find(__instance, point, direction, true);
        }
        catch
        {
        }
    }
}

internal static class AiCoverGrid
{
    private static AccessTools.FieldRef<CoverManager, List<CoverPoint>[,]> gridRef;
    private static AccessTools.FieldRef<CoverManager, Vector2> originRef;
    private static AccessTools.FieldRef<CoverManager, Vector2> cellSizeRef;
    private static AccessTools.FieldRef<CoverManager, int> dimensionsRef;
    private static AccessTools.FieldRef<CoverManager, bool[,]> cqcRef;
    private static bool refsReady;

    private static void InitRefs()
    {
        if (refsReady) return;
        refsReady = true;
        try
        {
            Type type = typeof(CoverManager);
            gridRef = AccessTools.FieldRefAccess<CoverManager, List<CoverPoint>[,]>(AccessTools.Field(type, "coverGrid"));
            originRef = AccessTools.FieldRefAccess<CoverManager, Vector2>(AccessTools.Field(type, "coverGridOrigin"));
            cellSizeRef = AccessTools.FieldRefAccess<CoverManager, Vector2>(AccessTools.Field(type, "coverGridCellSize"));
            dimensionsRef = AccessTools.FieldRefAccess<CoverManager, int>(AccessTools.Field(type, "coverGridDimensions"));
            cqcRef = AccessTools.FieldRefAccess<CoverManager, bool[,]>(AccessTools.Field(type, "isCqcCell"));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RFOpt] cover grid refs unavailable: " + e.GetType().Name);
        }
    }

    public static bool[,] CqcCells(CoverManager manager)
    {
        InitRefs();
        return cqcRef != null ? cqcRef(manager) : null;
    }

    public static bool TryGetCell(CoverManager manager, Vector3 position, out int x, out int y)
    {
        InitRefs();
        x = 0;
        y = 0;
        if (gridRef == null) return false;
        int dimensions = dimensionsRef(manager);
        Vector2 origin = originRef(manager);
        Vector2 cellSize = cellSizeRef(manager);
        if (dimensions <= 0 || cellSize.x <= 0f || cellSize.y <= 0f) return false;
        x = Mathf.FloorToInt((position.x - origin.x) / cellSize.x);
        y = Mathf.FloorToInt((position.z - origin.y) / cellSize.y);
        return x >= 0 && x < dimensions && y >= 0 && y < dimensions;
    }

    public static void Refresh(CoverManager manager)
    {
        InitRefs();
        if (manager == null || gridRef == null || manager.coverPoints == null) return;
        List<CoverPoint>[,] grid = gridRef(manager);
        bool[,] cells = cqcRef != null ? cqcRef(manager) : null;
        int dimensions = dimensionsRef(manager);
        Vector2 origin = originRef(manager);
        Vector2 cellSize = cellSizeRef(manager);
        if (grid == null || dimensions <= 0 || cellSize.x <= 0f || cellSize.y <= 0f) return;
        if (grid.GetLength(0) != dimensions || grid.GetLength(1) != dimensions) return;

        for (int x = 0; x < dimensions; x++)
        {
            for (int y = 0; y < dimensions; y++)
            {
                grid[x, y]?.Clear();
            }
        }

        int points = 0;
        CoverPoint[] coverPoints = manager.coverPoints;
        for (int i = 0; i < coverPoints.Length; i++)
        {
            CoverPoint point = coverPoints[i];
            if (point == null) continue;
            int x = Mathf.FloorToInt((point.position.x - origin.x) / cellSize.x);
            int y = Mathf.FloorToInt((point.position.z - origin.y) / cellSize.y);
            x = Mathf.Clamp(x, 0, dimensions - 1);
            y = Mathf.Clamp(y, 0, dimensions - 1);
            grid[x, y].Add(point);
            points++;
        }

        if (cells != null && cells.GetLength(0) == dimensions && cells.GetLength(1) == dimensions)
        {
            int threshold = Mathf.CeilToInt(0.015f * cellSize.x * cellSize.y);
            for (int x = 0; x < dimensions; x++)
            {
                for (int y = 0; y < dimensions; y++)
                {
                    cells[x, y] = grid[x, y].Count > threshold;
                }
            }
        }

        Debug.Log("[RFOpt] cover grid rebuilt points=" + points + " dims=" + dimensions
            + " cell=" + cellSize.x.ToString("0.0") + "x" + cellSize.y.ToString("0.0"));
    }

    public static CoverPoint Find(CoverManager manager, Vector3 position, Vector3 targetOrDirection, bool directionOnly)
    {
        InitRefs();
        if (manager == null || gridRef == null) return null;
        if (!TryGetCell(manager, position, out int cx, out int cy)) return null;
        List<CoverPoint>[,] grid = gridRef(manager);
        int dimensions = dimensionsRef(manager);
        Vector3 direction = directionOnly ? targetOrDirection : targetOrDirection - position;
        CoverPoint best = null;
        float bestDistance = 20f;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                int x = cx + dx;
                int y = cy + dy;
                if (x < 0 || y < 0 || x >= dimensions || y >= dimensions) continue;
                List<CoverPoint> list = grid[x, y];
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    CoverPoint cover = list[i];
                    if (cover == null || !cover.CanBeUsed() || !cover.CoversDirection(direction)) continue;
                    if (!directionOnly && !cover.CoversPoint(targetOrDirection)) continue;
                    if (!directionOnly && !cover.CanSee(targetOrDirection)) continue;
                    float distance = Vector3.Distance(cover.position, position);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = cover;
                    }
                }
            }
        }
        return best;
    }
}