using System.Collections.Generic;
using UnityEngine;

namespace StrategyEnv
{
    public struct PlacementResult
    {
        public bool valid;
        public string reason;
        public float height;       // высота основания (средняя по пятну)
        public float maxSlope;
        public float heightDelta;
    }

    /// <summary>Правила «где можно строить»: уклон, перепад высот, вода, слои земли, занятость клеток, край карты.</summary>
    public static class PlacementValidator
    {
        static readonly List<Vector2Int> tmpCells = new List<Vector2Int>(256);
        static float[] weights;

        public static PlacementResult Validate(BuildingDefinition def, Vector2 center, float yawDeg,
                                               TerrainQuery tq, BuildGrid grid, MapBounds bounds)
        {
            var r = new PlacementResult { valid = false, reason = "" };

            if (bounds != null && !bounds.InsideBuildable(center.x, center.y)) { r.reason = "Слишком близко к краю карты"; return r; }

            grid.CellsOfRect(center, def.footprint, yawDeg, tmpCells);
            if (!grid.AreFree(tmpCells)) { r.reason = "Место занято"; return r; }

            float rad = yawDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            float hx = def.footprint.x * 0.5f, hz = def.footprint.y * 0.5f;

            if (weights == null || weights.Length < tq.LayerCount) weights = new float[tq.LayerCount];
            int[] forbidden = new int[def.forbiddenLayers.Length];
            for (int i = 0; i < forbidden.Length; i++) forbidden[i] = tq.LayerIndex(def.forbiddenLayers[i]);

            int nx = Mathf.Max(1, Mathf.CeilToInt(def.footprint.x)), nz = Mathf.Max(1, Mathf.CeilToInt(def.footprint.y));
            float minH = float.MaxValue, maxH = float.MinValue, sumH = 0f, maxSlope = 0f;
            int count = 0;
            float waterClear = def.waterRule == WaterRule.ShoreWheel ? 0.05f : def.waterClearance;

            for (int ix = 0; ix <= nx; ix++)
            {
                for (int iz = 0; iz <= nz; iz++)
                {
                    float lx = Mathf.Lerp(-hx, hx, nx == 0 ? 0.5f : (float)ix / nx);
                    float lz = Mathf.Lerp(-hz, hz, nz == 0 ? 0.5f : (float)iz / nz);
                    float wx = center.x + lx * c + lz * s;
                    float wz = center.y - lx * s + lz * c;

                    if (tq.IsWater(wx, wz, waterClear)) { r.reason = "Здесь вода"; return r; }

                    float h = tq.Height(wx, wz);
                    minH = Mathf.Min(minH, h); maxH = Mathf.Max(maxH, h); sumH += h; count++;
                    maxSlope = Mathf.Max(maxSlope, tq.Slope(wx, wz));

                    // слои земли — на сетке в 2 раза реже, GetAlphamaps дорогой
                    if (forbidden.Length > 0 && ix % 2 == 0 && iz % 2 == 0)
                    {
                        tq.GetWeights(wx, wz, weights);
                        for (int k = 0; k < forbidden.Length; k++)
                        {
                            if (forbidden[k] >= 0 && weights[forbidden[k]] > def.forbiddenWeight)
                            {
                                r.reason = "Неподходящая земля: " + def.forbiddenLayers[k];
                                return r;
                            }
                        }
                    }
                }
            }

            r.height = sumH / Mathf.Max(1, count);
            r.maxSlope = maxSlope;
            r.heightDelta = maxH - minH;

            if (maxSlope > def.maxSlopeDegrees) { r.reason = string.Format("Слишком крутой склон ({0:0}° из {1:0}°)", maxSlope, def.maxSlopeDegrees); return r; }
            if (r.heightDelta > def.maxHeightDelta) { r.reason = string.Format("Перепад высот {0:0.0} м", r.heightDelta); return r; }

            if (def.waterRule == WaterRule.ShoreWheel)
            {
                int ok = 0, total = 5;
                for (int i = 0; i < total; i++)
                {
                    float lx = hx + def.wheelProbeDistance;
                    float lz = Mathf.Lerp(-hz * 0.6f, hz * 0.6f, i / (float)(total - 1));
                    float wx = center.x + lx * c + lz * s;
                    float wz = center.y - lx * s + lz * c;
                    float d = tq.WaterDepth(wx, wz);
                    if (d > 0.05f && d <= def.wheelMaxDepth) ok++;
                }
                if (ok / (float)total < def.wheelWaterFraction) { r.reason = "Колесо должно стоять в воде (повернуть: R)"; return r; }
            }

            r.valid = true;
            r.reason = "Можно строить";
            return r;
        }

        /// <summary>Клетки здания (для занятия после установки).</summary>
        public static void CollectCells(BuildGrid grid, BuildingDefinition def, Vector2 center, float yawDeg, List<Vector2Int> result)
        {
            grid.CellsOfRect(center, def.footprint, yawDeg, result);
        }
    }
}
