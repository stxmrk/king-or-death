using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace StrategyMapEnv.EditorTools
{
    [System.Serializable]
    class MeshData { public string name; public string texture; public float[] vertices, normals, uv, colors; public int[] triangles; }

    /// Меню Strategy Map -> Environment: Build Vegetation Prefabs / Build Ground Terrain Layers
    public static class EnvBuilder
    {
        const string Root = "Assets/StrategyMapEnv";
        static readonly string[] GroundLayers = { "Cobblestone/cobblestone", "Ground/dirt_loam", "Ground/dirt_clay_cracked", "Ground/dirt_trampled", "Ground/forest_floor", "Ground/grass_golden", "Ground/grass_green_painted" };
        static readonly float[] GroundTile = { 3f, 8f, 9f, 8f, 6f, 10f, 10f };

        static bool IsURP() { var p = GraphicsSettings.currentRenderPipeline; return p != null && p.GetType().Name.Contains("Universal"); }
        static bool IsHDRP() { var p = GraphicsSettings.currentRenderPipeline; return p != null && p.GetType().Name.Contains("HD"); }

        [MenuItem("Strategy Map/Environment/Build Vegetation Prefabs")]
        public static void BuildVegetation()
        {
            FixImportSettings();
            if (IsHDRP()) Debug.LogWarning("[StrategyMapEnv] HDRP: шейдеры растительности не поддерживают HDRP, используйте HDRP/Lit (Alpha Clipping, Double-Sided).");
            string meshDir = Root + "/Vegetation/MeshAssets", prefDir = Root + "/Vegetation/Prefabs", matDir = Root + "/Vegetation/Materials";
            foreach (var d in new[] { meshDir, prefDir, matDir }) Directory.CreateDirectory(Path.Combine(Application.dataPath, "..", d));
            AssetDatabase.Refresh();

            var all = new Dictionary<string, MeshData>();
            string src = Path.Combine(Application.dataPath, "StrategyMapEnv/Vegetation/Meshes");
            foreach (var file in Directory.GetFiles(src, "*.json")) { var md = JsonUtility.FromJson<MeshData>(File.ReadAllText(file)); all[md.name] = md; }

            var mats = new Dictionary<string, Material>(); int count = 0;
            foreach (var kv in all)
            {
                var md = kv.Value;
                if (md.name.EndsWith("_LOD1")) continue; // собирается вместе с LOD0
                if (!mats.TryGetValue(md.texture, out var mat)) { mat = GetMaterial(md.texture, matDir); mats[md.texture] = mat; }
                bool lod = md.name.EndsWith("_LOD0");
                var root = new GameObject(lod ? md.name.Substring(0, md.name.Length - 5) : md.name);
                bool noShadow = root.name.StartsWith("grass") || root.name.StartsWith("star");
                if (lod && all.TryGetValue(root.name + "_LOD1", out var md1))
                {
                    var r0 = AddRenderer(root, "LOD0", MakeMesh(md, meshDir), mat, noShadow);
                    var r1 = AddRenderer(root, "LOD1", MakeMesh(md1, meshDir), mat, noShadow);
                    var lg = root.AddComponent<LODGroup>();
                    lg.SetLODs(new[] { new LOD(0.22f, new[] { r0 }), new LOD(0.05f, new[] { r1 }) });
                    lg.RecalculateBounds();
                }
                else
                {
                    var mesh = MakeMesh(md, meshDir);
                    root.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = root.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                    mr.shadowCastingMode = noShadow ? ShadowCastingMode.Off : ShadowCastingMode.TwoSided; mr.receiveShadows = true;
                }
                PrefabUtility.SaveAsPrefabAsset(root, prefDir + "/" + root.name + ".prefab");
                Object.DestroyImmediate(root);
                count++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[StrategyMapEnv] Префабов создано: " + count + " (" + prefDir + ")");
        }

        static Mesh MakeMesh(MeshData md, string dir)
        {
            var mesh = new Mesh { name = md.name };
            int n = md.vertices.Length / 3;
            var v = new Vector3[n]; var nr = new Vector3[n]; var uv = new Vector2[n]; var col = new Color[n];
            for (int i = 0; i < n; i++)
            {
                v[i] = new Vector3(md.vertices[i * 3], md.vertices[i * 3 + 1], md.vertices[i * 3 + 2]);
                nr[i] = new Vector3(md.normals[i * 3], md.normals[i * 3 + 1], md.normals[i * 3 + 2]);
                uv[i] = new Vector2(md.uv[i * 2], md.uv[i * 2 + 1]);
                col[i] = new Color(md.colors[i * 4], md.colors[i * 4 + 1], md.colors[i * 4 + 2], md.colors[i * 4 + 3]);
            }
            mesh.vertices = v; mesh.normals = nr; mesh.uv = uv; mesh.colors = col; mesh.triangles = md.triangles; mesh.RecalculateBounds();
            string mp = dir + "/" + md.name + ".asset";
            AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(mesh, mp);
            return mesh;
        }

        static Renderer AddRenderer(GameObject root, string name, Mesh mesh, Material mat, bool noShadow)
        {
            var go = new GameObject(name); go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = noShadow ? ShadowCastingMode.Off : ShadowCastingMode.TwoSided; mr.receiveShadows = true;
            return mr;
        }

        static Material GetMaterial(string texName, string matDir)
        {
            string mp = matDir + "/M_" + texName + ".mat";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Vegetation/Textures/" + texName + ".png");
            Shader sh = null; bool urp = IsURP();
            sh = urp ? Shader.Find("StrategyMap/VegetationURP") : Shader.Find("StrategyMap/Vegetation");
            Material m;
            if (sh != null)
            {
                m = new Material(sh);
                m.SetTexture(urp ? "_BaseMap" : "_MainTex", tex);
            }
            else // запасной вариант: стандартные шейдеры (без вертексного AO и ветра)
            {
                if (urp)
                {
                    m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    m.SetTexture("_BaseMap", tex); m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.SetFloat("_Cull", 0f);
                    m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450; m.SetFloat("_Smoothness", 0f);
                }
                else
                {
                    m = new Material(Shader.Find("Standard"));
                    m.SetTexture("_MainTex", tex); m.SetFloat("_Mode", 1f); m.SetFloat("_Cutoff", 0.5f); m.SetFloat("_Glossiness", 0f);
                    m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450;
                }
            }
            m.name = "M_" + texName;
            AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(m, mp);
            return m;
        }

        [MenuItem("Strategy Map/Environment/Build Ground Terrain Layers")]
        public static void BuildGroundLayers()
        {
            FixImportSettings();
            string dir = Root + "/TerrainLayers";
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "..", dir)); AssetDatabase.Refresh();
            for (int i = 0; i < GroundLayers.Length; i++)
            {
                string rel = GroundLayers[i]; string name = Path.GetFileName(rel);
                string b = Root + "/Textures/" + rel;
                string path = dir + "/TL_" + name + ".terrainlayer";
                var tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                bool isNew = tl == null; if (isNew) tl = new TerrainLayer();
                tl.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_albedo.jpg");
                tl.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_normal.png");
                tl.maskMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(b + "_mask.png");
                tl.tileSize = new Vector2(GroundTile[i], GroundTile[i]);
                tl.normalScale = 1f; tl.metallic = 0f; tl.smoothness = 0f;
                if (isNew) AssetDatabase.CreateAsset(tl, path); else EditorUtility.SetDirty(tl);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[StrategyMapEnv] TerrainLayer'ы созданы в " + dir);
        }

        [MenuItem("Strategy Map/Environment/Fix Texture Import Settings")]
        public static void FixImportSettings()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Textures", Root + "/Vegetation/Textures" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti != null) { EnvTextureImporter.Apply(ti, p); ti.SaveAndReimport(); }
            }
        }
    }

    public class EnvTextureImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/StrategyMapEnv")) return;
            Apply((TextureImporter)assetImporter, assetPath);
        }

        public static void Apply(TextureImporter ti, string path)
        {
            if (path.Contains("/Vegetation/Textures/"))
            {
                ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = true;
                ti.mipmapEnabled = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.5f;
                ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4; ti.maxTextureSize = 512;
                return;
            }
            bool normal = path.EndsWith("_normal.png"), mask = path.EndsWith("_mask.png");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !(normal || mask);
            ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Repeat; ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 8; ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.Compressed;
        }
    }
}
