#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace StrategyEnv.EditorTools
{
    /// <summary>
    /// Strategy > Build Map 01: собирает в текущей сцене готовую карту:
    /// ландшафт (heightmap + splatmap + 19 слоёв), траву, воду, затемнение краёв, камни, дом и систему строительства.
    /// </summary>
    public static class StrategyEnvBuilder
    {
        const string Root = "Assets/StrategyEnv";
        const string Gen = Root + "/Generated";
        const string MapDir = Root + "/Maps/Map01";
        const string RootName = "StrategyMap_Map01";

        // ------------------------------------------------------------------ меню
        [MenuItem("Strategy/Build Map 01 (full)", false, 1)]
        public static void BuildMap01()
        {
            try
            {
                AssetDatabase.Refresh();
                Progress("Подготовка", 0.02f);
                EnsureFolders();

                var old = GameObject.Find(RootName);
                if (old != null) UnityEngine.Object.DestroyImmediate(old);

                MapInfo info = JsonUtility.FromJson<MapInfo>(File.ReadAllText(MapDir + "/Map01_info.json"));
                var root = new GameObject(RootName);

                Progress("Слои ландшафта", 0.08f);
                TerrainLayer[] layers = MakeTerrainLayers(info);

                Progress("Рельеф и покрытие (splatmap)", 0.2f);
                float[,,] alpha;
                TerrainData td = MakeTerrainData(info, layers, out alpha);

                Progress("Трава и мелкий декор", 0.45f);
                MakeDetails(td, info, alpha);

                Progress("Terrain", 0.55f);
                Terrain terrain = MakeTerrain(td, root.transform);

                Progress("Вода", 0.62f);
                MakeWater(info, root.transform);

                Progress("Затемнение краёв", 0.7f);
                MakeEdgeFade(info, terrain, root.transform);

                Progress("Камни", 0.78f);
                MakeRocks(info, terrain, root.transform);

                Progress("Здание и система строительства", 0.9f);
                BuildingDefinition houseDef = MakeHouse();
                SetupGameplay(info, terrain, root, houseDef);

                Progress("Свет, туман, камера", 0.96f);
                SetupScene(info, terrain);

                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                AssetDatabase.SaveAssets();
                Selection.activeGameObject = root;
                Debug.Log("[StrategyEnv] Карта 01 собрана. Строительство подключено через KING OR DEATH, без сетки и выравнивания рельефа.");
            }
            catch (Exception e)
            {
                Debug.LogError("[StrategyEnv] Ошибка сборки: " + e);throw;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        [MenuItem("Strategy/Rebuild Building Prefabs Only", false, 20)]
        public static void RebuildBuildings()
        {
            AssetDatabase.Refresh();
            EnsureFolders();
            MakeHouse();
            AssetDatabase.SaveAssets();
            Debug.Log("[StrategyEnv] Префабы зданий обновлены.");
        }

        static void Progress(string s, float p) { EditorUtility.DisplayProgressBar("StrategyEnv — Карта 01", s, p); }

        // ------------------------------------------------------------------ папки
        static void EnsureFolders()
        {
            foreach (var f in new[] { Gen, Gen + "/TerrainLayers", Gen + "/Materials", Gen + "/Meshes", Gen + "/Prefabs", Gen + "/Prefabs/Rocks", Gen + "/Prefabs/Buildings", Gen + "/Definitions" })
                EnsureFolder(f);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static T Load<T>(string path) where T : UnityEngine.Object
        {
            T a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null) Debug.LogWarning("[StrategyEnv] Не найден ассет: " + path);
            return a;
        }

        // ------------------------------------------------------------------ слои
        static TerrainLayer[] MakeTerrainLayers(MapInfo info)
        {
            var result = new TerrainLayer[info.layers.Length];
            for (int i = 0; i < info.layers.Length; i++)
            {
                string n = info.layers[i].name;
                string dir = Root + "/Textures/Terrain/" + n + "/" + n;
                string path = Gen + "/TerrainLayers/" + n + ".terrainlayer";
                TerrainLayer tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                bool isNew = tl == null;
                if (isNew) tl = new TerrainLayer();
                tl.diffuseTexture = Load<Texture2D>(dir + "_albedo.png");
                tl.normalMapTexture = Load<Texture2D>(dir + "_normal.png");
                tl.maskMapTexture = Load<Texture2D>(dir + "_mask.png");
                tl.tileSize = new Vector2(info.layers[i].tile, info.layers[i].tile);
                tl.normalScale = 1f;
                tl.smoothness = 0.2f;
                tl.metallic = 0f;
                if (isNew) AssetDatabase.CreateAsset(tl, path); else EditorUtility.SetDirty(tl);
                result[i] = tl;
            }
            return result;
        }

        // ------------------------------------------------------------------ TerrainData
        static TerrainData MakeTerrainData(MapInfo info, TerrainLayer[] layers, out float[,,] alpha)
        {
            string tdPath = Gen + "/Map01_TerrainData.asset";
            TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(tdPath);
            if (td == null)
            {
                td = new TerrainData();
                AssetDatabase.CreateAsset(td, tdPath);
            }

            int n = info.heightRes;
            td.heightmapResolution = n;
            td.size = new Vector3(info.worldSize, info.heightMax, info.worldSize);

            byte[] raw = File.ReadAllBytes(MapDir + "/Map01_height_1025.raw");
            float[,] hts = new float[n, n];
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int i = (z * n + x) * 2;
                    ushort v = (ushort)(raw[i] | (raw[i + 1] << 8));
                    hts[z, x] = v / 65535f;
                }
            td.SetHeights(0, 0, hts);

            td.terrainLayers = layers;
            td.alphamapResolution = info.alphaRes;
            td.baseMapResolution = 1024;

            // --- splatmap: 5 PNG по 4 слоя (RGBA); строка 0 картинки = север, Texture2D y=0 = юг (z=0) — совпадает с индексами Terrain
            int res = info.alphaRes;
            int L = layers.Length;
            int npng = (L + 3) / 4;
            var pix = new Color32[npng][];
            for (int t = 0; t < npng; t++)
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                ImageConversion.LoadImage(tex, File.ReadAllBytes(MapDir + "/Map01_splat_" + t + ".png"), false);
                if (tex.width != res || tex.height != res) throw new Exception("Размер splat-карты не совпал: " + tex.width + "x" + tex.height);
                pix[t] = tex.GetPixels32();
                UnityEngine.Object.DestroyImmediate(tex);
            }

            alpha = new float[res, res, L];
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                {
                    int idx = y * res + x;
                    float sum = 0f;
                    for (int l = 0; l < L; l++)
                    {
                        Color32 c = pix[l / 4][idx];
                        int ch = l % 4;
                        float v = (ch == 0 ? c.r : ch == 1 ? c.g : ch == 2 ? c.b : c.a) / 255f;
                        alpha[y, x, l] = v;
                        sum += v;
                    }
                    if (sum < 0.0001f) { alpha[y, x, 0] = 1f; sum = 1f; }
                    for (int l = 0; l < L; l++) alpha[y, x, l] /= sum;
                }
            td.SetAlphamaps(0, 0, alpha);
            EditorUtility.SetDirty(td);
            return td;
        }

        // ------------------------------------------------------------------ трава
        static int LayerIdx(MapInfo info, string n)
        {
            for (int i = 0; i < info.layers.Length; i++) if (info.layers[i].name == n) return i;
            return -1;
        }

        static DetailPrototype Proto(string tex, float minW, float maxW, float minH, float maxH, Color healthy, Color dry)
        {
            var dp = new DetailPrototype();
            dp.prototypeTexture = Load<Texture2D>(Root + "/Textures/Detail/" + tex + ".png");
            dp.usePrototypeMesh = false;
            dp.renderMode = DetailRenderMode.GrassBillboard;
            dp.minWidth = minW; dp.maxWidth = maxW; dp.minHeight = minH; dp.maxHeight = maxH;
            dp.noiseSpread = 0.35f;
            dp.healthyColor = healthy; dp.dryColor = dry;
            return dp;
        }

        static void MakeDetails(TerrainData td, MapInfo info, float[,,] alpha)
        {
            const int dres = 512;
            td.SetDetailResolution(dres, 32);
            td.detailPrototypes = new[]
            {
                Proto("grass_tuft_lush", 0.9f, 1.7f, 0.6f, 1.2f, Color.white, new Color(0.85f, 0.8f, 0.6f)),
                Proto("grass_tuft_dry", 0.9f, 1.6f, 0.5f, 1.0f, Color.white, new Color(0.9f, 0.85f, 0.7f)),
                Proto("grass_tuft_flowers", 0.8f, 1.3f, 0.5f, 0.9f, Color.white, Color.white),
            };
            int gl = LayerIdx(info, "grass_lush"), gm = LayerIdx(info, "grass_meadow"), gd = LayerIdx(info, "grass_dry");
            int ff = LayerIdx(info, "forest_floor"), dd = LayerIdx(info, "dirt_dry");
            int ares = info.alphaRes, step = ares / dres;
            var lush = new int[dres, dres];
            var dry = new int[dres, dres];
            var flw = new int[dres, dres];
            var rnd = new System.Random(1234);
            for (int y = 0; y < dres; y++)
                for (int x = 0; x < dres; x++)
                {
                    int ax = Mathf.Min(ares - 1, x * step), ay = Mathf.Min(ares - 1, y * step);
                    float nz = 0.55f + 0.9f * Mathf.PerlinNoise(x * 0.045f + 13.1f, y * 0.045f + 7.7f);
                    float wl = alpha[ay, ax, gl] * 0.9f + alpha[ay, ax, gm] * 0.7f + alpha[ay, ax, ff] * 0.25f;
                    float wd = alpha[ay, ax, gd] * 0.9f + alpha[ay, ax, dd] * 0.12f;
                    float wf = alpha[ay, ax, gm];
                    lush[y, x] = Mathf.Clamp(Mathf.RoundToInt(wl * 7f * nz), 0, 16);
                    dry[y, x] = Mathf.Clamp(Mathf.RoundToInt(wd * 6f * nz), 0, 16);
                    flw[y, x] = (wf > 0.4f && rnd.NextDouble() > 0.55) ? Mathf.RoundToInt(wf * 3f) : 0;
                }
            td.SetDetailLayer(0, 0, 0, lush);
            td.SetDetailLayer(0, 0, 1, dry);
            td.SetDetailLayer(0, 0, 2, flw);
        }

        // ------------------------------------------------------------------ Terrain
        static Terrain MakeTerrain(TerrainData td, Transform parent)
        {
            GameObject tgo = Terrain.CreateTerrainGameObject(td);
            tgo.name = "Terrain";
            tgo.transform.SetParent(parent, false);
            tgo.transform.position = Vector3.zero;
            Terrain t = tgo.GetComponent<Terrain>();
            t.drawInstanced = true;
            t.heightmapPixelError = 3f;
            t.basemapDistance = 450f;
            t.detailObjectDistance = 90f;
            t.detailObjectDensity = 1f;
            t.shadowCastingMode = ShadowCastingMode.On;

            Shader sh = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (sh != null)
            {
                string mp = Gen + "/Materials/Terrain_Map01.mat";
                Material m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, mp); }
                if (m.HasProperty("_EnableHeightBlend")) m.SetFloat("_EnableHeightBlend", 0f);
                if (m.HasProperty("_HeightTransition")) m.SetFloat("_HeightTransition", 0.3f);
                m.DisableKeyword("_TERRAIN_BLEND_HEIGHT");
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_MASKMAP");
                EditorUtility.SetDirty(m);
                t.materialTemplate = m;
            }
            else
            {
                Debug.LogWarning("[StrategyEnv] Шейдер URP Terrain/Lit не найден: проект не на URP? Используется материал по умолчанию, height-blend выключен.");
            }
            return t;
        }

        // ------------------------------------------------------------------ материалы
        static void SetTex(Material m, string urp, string std, Texture tex, Vector2 tiling)
        {
            string prop = m.HasProperty(urp) ? urp : (m.HasProperty(std) ? std : null);
            if (prop == null) return;
            m.SetTexture(prop, tex);
            m.SetTextureScale(prop, tiling);
        }

        static Material LitMat(string name, string texDir, string texName, Vector2 tiling, Color tint)
        {
            string path = Gen + "/Materials/" + name + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            string b = Root + "/Textures/" + texDir + "/" + texName + "/" + texName;
            Texture2D alb = Load<Texture2D>(b + "_albedo.png");
            Texture2D nrm = Load<Texture2D>(b + "_normal.png");
            Texture2D msk = Load<Texture2D>(b + "_mask.png");
            SetTex(m, "_BaseMap", "_MainTex", alb, tiling);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            if (nrm != null)
            {
                SetTex(m, "_BumpMap", "_BumpMap", nrm, tiling);
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            if (msk != null)
            {
                // раскладка маски совпадает с URP Lit: R — metallic, A — smoothness, G — occlusion
                SetTex(m, "_MetallicGlossMap", "_MetallicGlossMap", msk, tiling);
                SetTex(m, "_OcclusionMap", "_OcclusionMap", msk, tiling);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 1f);
                if (m.HasProperty("_GlossMapScale")) m.SetFloat("_GlossMapScale", 1f);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ вода
        static Material MakeWaterMaterial()
        {
            string path = Gen + "/Materials/Water_Map01.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            Texture2D nrm = Load<Texture2D>(Root + "/Textures/Water/water_normal.png");
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.06f, 0.25f, 0.28f, 0.8f));
            if (m.HasProperty("_Color")) m.SetColor("_Color", new Color(0.06f, 0.25f, 0.28f, 0.8f));
            SetTex(m, "_BumpMap", "_BumpMap", nrm, Vector2.one);
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 0.7f);
            m.EnableKeyword("_NORMALMAP");
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.95f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);

            // прозрачный режим URP/Lit
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.DisableKeyword("_ALPHATEST_ON");
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Вода строится по карте уровней воды (1 м): форма точно совпадает с руслом реки и озером.</summary>
        static void MakeWater(MapInfo info, Transform parent)
        {
            byte[] b = File.ReadAllBytes(MapDir + "/Map01_water.bytes");
            int n = BitConverter.ToInt32(b, 0);
            var w = new ushort[n * n];
            Buffer.BlockCopy(b, 4, w, 0, n * n * 2);
            float cell = info.worldSize / n;

            int vn = n + 1;
            var sum = new float[vn * vn];
            var cnt = new int[vn * vn];
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    ushort v = w[z * n + x];
                    if (v == 0) continue;
                    float lv = v / 100f;
                    for (int dz = 0; dz <= 1; dz++)
                        for (int dx = 0; dx <= 1; dx++)
                        {
                            int vi = (z + dz) * vn + (x + dx);
                            sum[vi] += lv; cnt[vi]++;
                        }
                }

            var vid = new int[vn * vn];
            for (int i = 0; i < vid.Length; i++) vid[i] = -1;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            Func<int, int, int> getV = (x, z) =>
            {
                int vi = z * vn + x;
                if (vid[vi] < 0)
                {
                    vid[vi] = verts.Count;
                    verts.Add(new Vector3(x * cell, sum[vi] / cnt[vi], z * cell));
                    uvs.Add(new Vector2(x * cell / 8f, z * cell / 8f));
                }
                return vid[vi];
            };
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    if (w[z * n + x] == 0) continue;
                    int a = getV(x, z), bb = getV(x, z + 1), c = getV(x + 1, z + 1), d = getV(x + 1, z);
                    tris.Add(a); tris.Add(bb); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(d);
                }

            var mesh = new Mesh { name = "Water_Map01", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            var normals = new Vector3[verts.Count];
            var tangents = new Vector4[verts.Count];
            for (int i = 0; i < normals.Length; i++) { normals[i] = Vector3.up; tangents[i] = new Vector4(1f, 0f, 0f, -1f); }
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.RecalculateBounds();

            string mp = Gen + "/Meshes/Water_Map01.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(mp) != null) AssetDatabase.DeleteAsset(mp);
            AssetDatabase.CreateAsset(mesh, mp);

            var go = new GameObject("Water");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MakeWaterMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var sc = go.AddComponent<WaterScroller>();
            sc.speed = new Vector2(0.012f, 0.045f);
        }

        // ------------------------------------------------------------------ затемнение краёв
        static void MakeEdgeFade(MapInfo info, Terrain terrain, Transform parent)
        {
            float size = info.worldSize, half = size * 0.5f;
            float start = info.edgeFade != null && info.edgeFade.startFraction > 0.1f ? info.edgeFade.startFraction : 0.8f;
            const int g = 257;                     // шаг 2 м
            var verts = new List<Vector3>(g * g);
            var cols = new List<Color32>(g * g);
            for (int z = 0; z < g; z++)
                for (int x = 0; x < g; x++)
                {
                    float wx = x / (float)(g - 1) * size, wz = z / (float)(g - 1) * size;
                    float cheb = Mathf.Max(Mathf.Abs(wx - half), Mathf.Abs(wz - half)) / half;
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, 1f, cheb));
                    float a = Mathf.Pow(t, 0.75f);
                    verts.Add(new Vector3(wx, terrain.SampleHeight(new Vector3(wx, 0, wz)) + 0.45f, wz));
                    cols.Add(new Color32(0, 0, 0, (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255)));
                }
            var tris = new List<int>();
            for (int z = 0; z < g - 1; z++)
                for (int x = 0; x < g - 1; x++)
                {
                    int a = z * g + x, b = (z + 1) * g + x, c = (z + 1) * g + x + 1, d = z * g + x + 1;
                    // пропускаем полностью прозрачные клетки
                    if (cols[a].a == 0 && cols[b].a == 0 && cols[c].a == 0 && cols[d].a == 0) continue;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(d);
                }
            var mesh = new Mesh { name = "EdgeFade_Map01", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            string mp = Gen + "/Meshes/EdgeFade_Map01.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(mp) != null) AssetDatabase.DeleteAsset(mp);
            AssetDatabase.CreateAsset(mesh, mp);

            string matPath = Gen + "/Materials/EdgeFade.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (m == null)
            {
                m = new Material(Shader.Find("Sprites/Default"));
                AssetDatabase.CreateAsset(m, matPath);
            }
            m.renderQueue = 3100;

            var go = new GameObject("EdgeFade");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // ------------------------------------------------------------------ камни
        static void MakeRocks(MapInfo info, Terrain terrain, Transform parent)
        {
            Material stone = LitMat("Rock_Stone", "Terrain", "cliff_rock", Vector2.one, new Color(0.92f, 0.9f, 0.88f));
            Material moss = LitMat("Rock_Moss", "Terrain", "grass_lush", Vector2.one, new Color(0.75f, 0.9f, 0.6f));

            var prefabs = new Dictionary<string, GameObject>();
            var heights = new Dictionary<string, float>();
            var holder = new GameObject("Rocks");
            holder.transform.SetParent(parent, false);

            foreach (var r in info.rocks)
            {
                if (!prefabs.ContainsKey(r.p))
                {
                    string mp = Root + "/Models/Rocks/" + r.p + ".obj";
                    string pp = Gen + "/Prefabs/Rocks/" + r.p + ".prefab";
                    GameObject model = Load<GameObject>(mp);
                    if (model == null) { prefabs[r.p] = null; continue; }
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                    foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>())
                    {
                        var mf = mr.GetComponent<MeshFilter>();
                        int sub = mf != null && mf.sharedMesh != null ? mf.sharedMesh.subMeshCount : 1;
                        var mats = new Material[sub];
                        for (int i = 0; i < sub; i++) mats[i] = i == 0 ? stone : moss;
                        mr.sharedMaterials = mats;
                    }
                    GameObject prefab = PrefabUtility.SaveAsPrefabAsset(inst, pp);
                    var b = new Bounds(inst.transform.position, Vector3.zero);
                    foreach (var rr in inst.GetComponentsInChildren<Renderer>()) b.Encapsulate(rr.bounds);
                    heights[r.p] = b.size.y;
                    UnityEngine.Object.DestroyImmediate(inst);
                    prefabs[r.p] = prefab;
                }
                if (prefabs[r.p] == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[r.p], holder.transform);
                float h = heights.ContainsKey(r.p) ? heights[r.p] : 1f;
                go.transform.position = new Vector3(r.x, r.y - r.sink * h * r.s, r.z);
                go.transform.rotation = Quaternion.Euler(0f, r.r, 0f);
                go.transform.localScale = Vector3.one * r.s;
            }
        }

        // ------------------------------------------------------------------ здание
        static BuildingDefinition MakeHouse()
        {
            Material stone = LitMat("House_Stone", "Terrain", "road_cobble", new Vector2(1f, 1f), new Color(0.85f, 0.83f, 0.8f));
            Material plaster = LitMat("House_Plaster", "Building", "plaster", Vector2.one, Color.white);
            Material timber = LitMat("House_Timber", "Building", "wood_planks", Vector2.one, new Color(0.55f, 0.5f, 0.45f));
            Material thatch = LitMat("House_Thatch", "Building", "thatch", Vector2.one, Color.white);
            Material dark = LitMat("House_DarkWood", "Building", "wood_planks", Vector2.one, new Color(0.3f, 0.28f, 0.26f));

            string mp = Root + "/Models/Buildings/House_Peasant.obj";
            string pp = Gen + "/Prefabs/Buildings/House_Peasant.prefab";
            GameObject model = Load<GameObject>(mp);
            if (model == null) return null;

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            inst.name = "House_Peasant";
            // порядок подмешей в OBJ: stone, plaster, timber, thatch, dark_wood
            Material[] order = { stone, plaster, timber, thatch, dark };
            foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>())
            {
                var mf = mr.GetComponent<MeshFilter>();
                int sub = mf != null && mf.sharedMesh != null ? mf.sharedMesh.subMeshCount : 1;
                var mats = new Material[sub];
                for (int i = 0; i < sub; i++) {string group=mr.sharedMaterials.Length>i&&mr.sharedMaterials[i]?mr.sharedMaterials[i].name.ToLowerInvariant():mr.name.ToLowerInvariant();int index=group.Contains("thatch")?3:group.Contains("plaster")?1:group.Contains("timber")?2:group.Contains("dark")?4:group.Contains("stone")?0:Mathf.Min(i,order.Length-1);mats[i]=order[index];}
                mr.sharedMaterials = mats;
            }
            var col = inst.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 2.6f, 0f);
            col.size = new Vector3(7.4f, 5.4f, 9f);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(inst, pp);
            UnityEngine.Object.DestroyImmediate(inst);

            string dp = Gen + "/Definitions/House_Peasant.asset";
            var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(dp);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<BuildingDefinition>();
                AssetDatabase.CreateAsset(def, dp);
            }
            def.displayName = "Дом поселенца";
            def.prefab = prefab;
            def.footprint = new Vector2(7f, 9f);
            def.entrance = new Vector3(0f, 0f, 5f);
            EditorUtility.SetDirty(def);
            return def;
        }

        // ------------------------------------------------------------------ геймплей-часть
        static void SetupGameplay(MapInfo info, Terrain terrain, GameObject root, BuildingDefinition houseDef)
        {
            var tq = root.AddComponent<TerrainQuery>();
            tq.terrain = terrain;
            tq.waterMap = Load<TextAsset>(MapDir + "/Map01_water.bytes");

            // Building placement is integrated with KING OR DEATH; no grid snap or terrain flattening.
            tq.Init();
        }

        // ------------------------------------------------------------------ свет, туман, камера
        static void SetupScene(MapInfo info, Terrain terrain)
        {
            Light sun = null;
            foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>()) if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                var go = new GameObject("Sun");
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(46f, -38f, 0f);
            sun.color = new Color(1f, 0.94f, 0.84f);
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.58f, 0.65f, 0.72f);
            RenderSettings.fogDensity = 0.0011f;

            Camera cam = Camera.main;
            if (cam != null)
            {
                SpotEntry hub = null;
                foreach (var s in info.spawns) { hub = s; break; }
                if (hub != null)
                {
                    float y = terrain.SampleHeight(new Vector3(hub.x, 0, hub.z));
                    cam.transform.position = new Vector3(hub.x, y + 42f, hub.z - 34f);
                    cam.transform.rotation = Quaternion.Euler(52f, 0f, 0f);
                }
                cam.farClipPlane = 1800f;
            }
        }
    }
}
#endif
