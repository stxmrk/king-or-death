using UnityEngine;

namespace StrategyEnv
{
    /// <summary>Земляные работы под зданием: ровная площадка, плавный склон по краям, утоптанная земля, убираем траву.</summary>
    public static class TerrainFlattener
    {
        public static void Apply(Terrain terrain, Vector2 center, Vector2 size, float yawDeg, float targetHeight,
                                 float padding, string groundLayer, bool clearDetails)
        {
            TerrainData td = terrain.terrainData;
            Vector3 s = td.size, o = terrain.transform.position;
            float rad = yawDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), sn = Mathf.Sin(rad);
            float hx = size.x * 0.5f, hz = size.y * 0.5f;
            float ext = Mathf.Sqrt(hx * hx + hz * hz) + padding + 1f;

            // ---------- высоты
            int res = td.heightmapResolution;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((center.x - ext - o.x) / s.x * (res - 1)));
            int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((center.x + ext - o.x) / s.x * (res - 1)));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((center.y - ext - o.z) / s.z * (res - 1)));
            int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((center.y + ext - o.z) / s.z * (res - 1)));
            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            if (w <= 1 || h <= 1) return;
            float[,] hts = td.GetHeights(x0, z0, w, h);
            float target = (targetHeight - o.y) / s.y;
            for (int iz = 0; iz < h; iz++)
            {
                for (int ix = 0; ix < w; ix++)
                {
                    float wx = o.x + (x0 + ix) / (float)(res - 1) * s.x;
                    float wz = o.z + (z0 + iz) / (float)(res - 1) * s.z;
                    float k = Weight(wx - center.x, wz - center.y, c, sn, hx, hz, padding);
                    if (k > 0f) hts[iz, ix] = Mathf.Lerp(hts[iz, ix], target, k);
                }
            }
            td.SetHeights(x0, z0, hts);
            td.SyncHeightmap();

            // ---------- покрытие: утоптанная земля вокруг здания
            int layerIdx = -1;
            TerrainLayer[] layers = td.terrainLayers;
            for (int i = 0; i < layers.Length; i++) if (layers[i] != null && layers[i].name == groundLayer) layerIdx = i;
            if (layerIdx >= 0)
            {
                int ares = td.alphamapWidth;
                int ax0 = Mathf.Max(0, Mathf.FloorToInt((center.x - ext - o.x) / s.x * ares));
                int ax1 = Mathf.Min(ares - 1, Mathf.CeilToInt((center.x + ext - o.x) / s.x * ares));
                int az0 = Mathf.Max(0, Mathf.FloorToInt((center.y - ext - o.z) / s.z * ares));
                int az1 = Mathf.Min(ares - 1, Mathf.CeilToInt((center.y + ext - o.z) / s.z * ares));
                int aw = ax1 - ax0 + 1, ah = az1 - az0 + 1;
                if (aw > 0 && ah > 0)
                {
                    float[,,] a = td.GetAlphamaps(ax0, az0, aw, ah);
                    int nl = a.GetLength(2);
                    for (int iz = 0; iz < ah; iz++)
                    {
                        for (int ix = 0; ix < aw; ix++)
                        {
                            float wx = o.x + (ax0 + ix + 0.5f) / ares * s.x;
                            float wz = o.z + (az0 + iz + 0.5f) / ares * s.z;
                            float k = Weight(wx - center.x, wz - center.y, c, sn, hx + 0.5f, hz + 0.5f, padding * 0.6f) * 0.85f;
                            if (k <= 0f) continue;
                            for (int l = 0; l < nl; l++) a[iz, ix, l] *= (1f - k);
                            a[iz, ix, layerIdx] += k;
                        }
                    }
                    td.SetAlphamaps(ax0, az0, a);
                }
            }

            // ---------- убрать траву (Terrain Details)
            if (clearDetails && td.detailPrototypes != null && td.detailPrototypes.Length > 0)
            {
                int dres = td.detailResolution;
                int dx0 = Mathf.Max(0, Mathf.FloorToInt((center.x - ext - o.x) / s.x * dres));
                int dx1 = Mathf.Min(dres - 1, Mathf.CeilToInt((center.x + ext - o.x) / s.x * dres));
                int dz0 = Mathf.Max(0, Mathf.FloorToInt((center.y - ext - o.z) / s.z * dres));
                int dz1 = Mathf.Min(dres - 1, Mathf.CeilToInt((center.y + ext - o.z) / s.z * dres));
                int dw = dx1 - dx0 + 1, dh = dz1 - dz0 + 1;
                if (dw > 0 && dh > 0)
                {
                    for (int p = 0; p < td.detailPrototypes.Length; p++)
                    {
                        int[,] d = td.GetDetailLayer(dx0, dz0, dw, dh, p);
                        for (int iz = 0; iz < dh; iz++)
                            for (int ix = 0; ix < dw; ix++)
                            {
                                float wx = o.x + (dx0 + ix + 0.5f) / dres * s.x;
                                float wz = o.z + (dz0 + iz + 0.5f) / dres * s.z;
                                float k = Weight(wx - center.x, wz - center.y, c, sn, hx, hz, padding * 0.5f);
                                if (k > 0.15f) d[iz, ix] = 0;
                            }
                        td.SetDetailLayer(dx0, dz0, p, d);
                    }
                }
            }
        }

        /// <summary>1 внутри прямоугольника, плавно до 0 на расстоянии padding от его края.</summary>
        static float Weight(float dx, float dz, float c, float s, float hx, float hz, float padding)
        {
            float lx = dx * c - dz * s;
            float lz = dx * s + dz * c;
            float ox = Mathf.Max(0f, Mathf.Abs(lx) - hx);
            float oz = Mathf.Max(0f, Mathf.Abs(lz) - hz);
            float d = Mathf.Sqrt(ox * ox + oz * oz);
            if (padding <= 0.001f) return d <= 0f ? 1f : 0f;
            return 1f - Mathf.SmoothStep(0f, 1f, d / padding);
        }
    }
}
