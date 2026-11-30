using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace StrategyMapEnv.EditorTools
{
    /// Strategy Map -> Environment -> Scatter Bushes...: случайная расстановка кустов по Terrain.
    public class BushScatterWindow : EditorWindow
    {
        Terrain terrain; int count = 1500, seed = 1; float waterY = 35.2f, waterMargin = 1.5f, maxSlope = 28f, minDist = 3.5f, edgeMargin = 60f;
        float clusterScale = 0.006f, clusterThreshold = 0.42f, singles = 0.10f; Vector2 scaleRange = new Vector2(0.8f, 1.4f);
        string prefix = "v2_";

        [MenuItem("Strategy Map/Environment/Scatter Bushes...")]
        static void Open() { GetWindow<BushScatterWindow>("Scatter Bushes"); }

        void OnGUI()
        {
            terrain = (Terrain)EditorGUILayout.ObjectField("Terrain", terrain, typeof(Terrain), true);
            prefix = EditorGUILayout.TextField("Prefab prefix", prefix);
            count = EditorGUILayout.IntField("Count", count); seed = EditorGUILayout.IntField("Seed", seed);
            waterY = EditorGUILayout.FloatField("Water level (m)", waterY); waterMargin = EditorGUILayout.FloatField("Min above water (m)", waterMargin);
            maxSlope = EditorGUILayout.FloatField("Max slope (deg)", maxSlope); minDist = EditorGUILayout.FloatField("Min distance (m)", minDist);
            edgeMargin = EditorGUILayout.FloatField("Edge margin (m)", edgeMargin);
            clusterScale = EditorGUILayout.FloatField("Cluster scale", clusterScale); clusterThreshold = EditorGUILayout.Slider("Cluster threshold", clusterThreshold, 0f, 1f);
            singles = EditorGUILayout.Slider("Lone bushes share", singles, 0f, 1f);
            scaleRange = EditorGUILayout.Vector2Field("Scale min/max", scaleRange);
            if (GUILayout.Button("Scatter")) Scatter();
            if (GUILayout.Button("Clear")) Clear();
        }

        void Clear() { var old = GameObject.Find("ScatteredBushes"); if (old != null) Undo.DestroyObjectImmediate(old); }

        void Scatter()
        {
            if (terrain == null) terrain = FindObjectOfType<Terrain>();
            if (terrain == null) { Debug.LogError("[Scatter] Нет Terrain в сцене."); return; }
            var prefabs = new List<GameObject>();
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/StrategyMapEnv/Vegetation/Prefabs" }))
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                if (p != null && p.name.StartsWith(prefix) && !p.name.Contains("_LOD")) prefabs.Add(p);
            }
            if (prefabs.Count == 0) { Debug.LogError("[Scatter] Не найдены префабы. Сначала Build Vegetation Prefabs."); return; }
            Clear();
            var parent = new GameObject("ScatteredBushes"); Undo.RegisterCreatedObjectUndo(parent, "Scatter bushes");
            var rng = new System.Random(seed); var size = terrain.terrainData.size; var origin = terrain.GetPosition();
            var grid = new Dictionary<Vector2Int, List<Vector2>>(); int placed = 0;
            for (int attempt = 0; attempt < count * 40 && placed < count; attempt++)
            {
                float x = Mathf.Lerp(edgeMargin, size.x - edgeMargin, (float)rng.NextDouble());
                float z = Mathf.Lerp(edgeMargin, size.z - edgeMargin, (float)rng.NextDouble());
                float n = Mathf.PerlinNoise(x * clusterScale + seed * 17.3f, z * clusterScale + seed * 5.1f);
                if (n < clusterThreshold && rng.NextDouble() > singles) continue;
                float y = terrain.SampleHeight(new Vector3(origin.x + x, 0, origin.z + z)) + origin.y;
                if (y < waterY + waterMargin) continue;
                if (terrain.terrainData.GetSteepness(x / size.x, z / size.z) > maxSlope) continue;
                var cell = new Vector2Int(Mathf.FloorToInt(x / minDist), Mathf.FloorToInt(z / minDist)); bool ok = true;
                for (int dx = -1; dx <= 1 && ok; dx++) for (int dz = -1; dz <= 1 && ok; dz++)
                    if (grid.TryGetValue(new Vector2Int(cell.x + dx, cell.y + dz), out var l)) foreach (var q in l) if ((q - new Vector2(x, z)).sqrMagnitude < minDist * minDist) { ok = false; break; }
                if (!ok) continue;
                if (!grid.TryGetValue(cell, out var lst)) grid[cell] = lst = new List<Vector2>(); lst.Add(new Vector2(x, z));
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[rng.Next(prefabs.Count)], parent.transform);
                float s = Mathf.Lerp(scaleRange.x, scaleRange.y, (float)rng.NextDouble());
                inst.transform.position = new Vector3(origin.x + x, y - 0.03f, origin.z + z);
                inst.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
                inst.transform.localScale = new Vector3(s * (0.92f + 0.16f * (float)rng.NextDouble()), s * (0.9f + 0.2f * (float)rng.NextDouble()), s);
                placed++;
            }
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            Debug.Log("[Scatter] Расставлено кустов: " + placed);
        }
    }
}
