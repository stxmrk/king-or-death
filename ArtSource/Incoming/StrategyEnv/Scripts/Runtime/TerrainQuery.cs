using System;
using UnityEngine;

namespace StrategyEnv
{
    /// <summary>Единая точка запросов к ландшафту: высота, уклон, слои земли, вода.</summary>
    public class TerrainQuery : MonoBehaviour
    {
        public Terrain terrain;
        [Tooltip("Map01_water.bytes — уровень воды (см) на сетке 1 м")]
        public TextAsset waterMap;

        ushort[] water;
        int waterRes;
        string[] layerNames;

        void Awake() { Init(); }

        public void Init()
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            if (waterMap != null)
            {
                byte[] b = waterMap.bytes;
                waterRes = BitConverter.ToInt32(b, 0);
                water = new ushort[waterRes * waterRes];
                Buffer.BlockCopy(b, 4, water, 0, waterRes * waterRes * 2);
            }
            var layers = terrain.terrainData.terrainLayers;
            layerNames = new string[layers.Length];
            for (int i = 0; i < layers.Length; i++) layerNames[i] = layers[i] != null ? layers[i].name : "";
        }

        public Vector3 Size { get { return terrain.terrainData.size; } }
        public Vector3 Origin { get { return terrain.transform.position; } }

        public float Height(float x, float z)
        {
            return terrain.SampleHeight(new Vector3(x, 0f, z)) + Origin.y;
        }

        /// <summary>Уклон в градусах.</summary>
        public float Slope(float x, float z)
        {
            Vector3 s = Size, o = Origin;
            return terrain.terrainData.GetSteepness(Mathf.Clamp01((x - o.x) / s.x), Mathf.Clamp01((z - o.z) / s.z));
        }

        /// <summary>Уровень воды в точке или -1, если это не водоём.</summary>
        public float WaterLevel(float x, float z)
        {
            if (water == null) return -1f;
            Vector3 s = Size, o = Origin;
            int ix = Mathf.Clamp(Mathf.FloorToInt((x - o.x) / s.x * waterRes), 0, waterRes - 1);
            int iz = Mathf.Clamp(Mathf.FloorToInt((z - o.z) / s.z * waterRes), 0, waterRes - 1);
            ushort v = water[iz * waterRes + ix];
            return v > 0 ? v / 100f : -1f;
        }

        /// <summary>Глубина воды над землёй в точке (0 — суша).</summary>
        public float WaterDepth(float x, float z)
        {
            float wl = WaterLevel(x, z);
            if (wl < 0f) return 0f;
            return Mathf.Max(0f, wl - Height(x, z));
        }

        public bool IsWater(float x, float z, float clearance = 0.05f)
        {
            float wl = WaterLevel(x, z);
            return wl >= 0f && Height(x, z) < wl + clearance;
        }

        /// <summary>Вес слоя земли (по имени TerrainLayer) в точке, 0..1.</summary>
        public float LayerWeight(float x, float z, string layerName)
        {
            int idx = Array.IndexOf(layerNames, layerName);
            if (idx < 0) return 0f;
            var td = terrain.terrainData;
            Vector3 s = Size, o = Origin;
            int ax = Mathf.Clamp(Mathf.FloorToInt((x - o.x) / s.x * td.alphamapWidth), 0, td.alphamapWidth - 1);
            int az = Mathf.Clamp(Mathf.FloorToInt((z - o.z) / s.z * td.alphamapHeight), 0, td.alphamapHeight - 1);
            float[,,] a = td.GetAlphamaps(ax, az, 1, 1);
            return a[0, 0, idx];
        }

        public int LayerIndex(string layerName) { return Array.IndexOf(layerNames, layerName); }

        /// <summary>Все веса слоёв в точке одним вызовом (buf длиной не меньше числа слоёв).</summary>
        public void GetWeights(float x, float z, float[] buf)
        {
            var td = terrain.terrainData;
            Vector3 s = Size, o = Origin;
            int ax = Mathf.Clamp(Mathf.FloorToInt((x - o.x) / s.x * td.alphamapWidth), 0, td.alphamapWidth - 1);
            int az = Mathf.Clamp(Mathf.FloorToInt((z - o.z) / s.z * td.alphamapHeight), 0, td.alphamapHeight - 1);
            float[,,] a = td.GetAlphamaps(ax, az, 1, 1);
            int n = Mathf.Min(buf.Length, a.GetLength(2));
            for (int i = 0; i < n; i++) buf[i] = a[0, 0, i];
        }

        public int LayerCount { get { return layerNames.Length; } }

        public string DominantLayer(float x, float z)
        {
            var td = terrain.terrainData;
            Vector3 s = Size, o = Origin;
            int ax = Mathf.Clamp(Mathf.FloorToInt((x - o.x) / s.x * td.alphamapWidth), 0, td.alphamapWidth - 1);
            int az = Mathf.Clamp(Mathf.FloorToInt((z - o.z) / s.z * td.alphamapHeight), 0, td.alphamapHeight - 1);
            float[,,] a = td.GetAlphamaps(ax, az, 1, 1);
            int best = 0;
            for (int i = 1; i < a.GetLength(2); i++) if (a[0, 0, i] > a[0, 0, best]) best = i;
            return layerNames[best];
        }
    }
}
