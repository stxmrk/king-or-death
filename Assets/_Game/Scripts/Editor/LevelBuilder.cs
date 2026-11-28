using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KingOrDeath.Editor
{
    // Generates the Stone Ford level ONCE from the layout of Docs/Art/StoneFord/map_overview.png: sculpted and
    // painted terrain with trees and water, the town, deposits, the Ashen camp, starting troops, systems, story and
    // HUD. The saved scene (Scenes/StoneFord.unity, terrain in Levels/StoneFord/) is then the source of truth:
    // edit it with the terrain tools and by moving prefabs. Running this again overwrites those edits.
    public static class LevelBuilder
    {
        const string Scene = "Assets/_Game/Scenes/StoneFord.unity",
            Folder = "Assets/_Game/Levels/StoneFord",
            Kit = "Assets/_Game/Prefabs/Kit";
        const float Size = 256,
            Depth = 40,
            Base = -8; // terrain y: world height = Base + local
        static readonly Vector3 Town = new Vector3(-26, 0, 0),
            Ford = new Vector3(22, 0, 2.6f),
            Camp = new Vector3(72, 0, 31),
            Den = new Vector3(84, 0, -48);

        // Polylines in reference-map coordinates (u right, v down, 0..1).
        static readonly Vector2[] River = { new(.70f, -.02f), new(.66f, .08f), new(.58f, .16f), new(.53f, .25f), new(.55f, .33f), new(.585f, .42f), new(.585f, .49f), new(.55f, .57f), new(.50f, .66f), new(.48f, .75f), new(.52f, .83f), new(.50f, .92f), new(.40f, 1.02f) };
        static readonly Vector2[][] Roads =
        {
            new[] { new Vector2(0, .47f), new(.17f, .46f), new(.29f, .44f), new(.40f, .50f), new(.45f, .49f), new(.585f, .49f), new(.62f, .48f), new(.70f, .42f), new(.76f, .43f) },
            new[] { new Vector2(.17f, .46f), new(.10f, .30f), new(.04f, .16f), new(-.01f, .10f) },
            new[] { new Vector2(.17f, .46f), new(.20f, .62f), new(.14f, .80f), new(.10f, 1.01f) },
            new[] { new Vector2(.40f, .50f), new(.40f, .36f), new(.43f, .22f), new(.45f, .12f) },
        };
        static readonly (Vector2 c, Vector2 r)[] Fields =
        {
            (new(.11f, .33f), new(.06f, .05f)), (new(.25f, .30f), new(.05f, .035f)), (new(.12f, .58f), new(.05f, .06f)),
            (new(.25f, .66f), new(.06f, .07f)), (new(.07f, .72f), new(.04f, .05f)),
        };

        static Vector3 W(Vector2 uv) => new Vector3(-Size / 2 + uv.x * Size, 0, Size / 2 - uv.y * Size);

        static float S(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

        static float Noise(float x, float z, float scale, float seed) =>
            Mathf.PerlinNoise(x * scale + seed, z * scale + seed * .7f) * .5f
            + Mathf.PerlinNoise(x * scale * 2.1f + seed * 1.3f, z * scale * 2.1f) * .3f
            + Mathf.PerlinNoise(x * scale * 4.3f, z * scale * 4.3f + seed) * .2f;

        static float Distance(Vector3 p, Vector2[] line)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                var a = W(line[i]);
                var b = W(line[i + 1]);
                var ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, .001f));
                var q = a + ab * t;
                best = Mathf.Min(best, new Vector2(p.x - q.x, p.z - q.z).magnitude);
            }
            return best;
        }

        static float RoadDistance(Vector3 p) => Roads.Min(r => Distance(p, r));

        static float Flat(Vector3 p, Vector3 c) => new Vector2(p.x - c.x, p.z - c.z).magnitude;

        // World height of the designed land at p (before the terrain resolution).
        static float Height(Vector3 p)
        {
            float u = (p.x + Size / 2) / Size,
                v = (Size / 2 - p.z) / Size;
            float h = 2.6f + (Noise(p.x, p.z, .018f, 3) - .5f) * 3.2f;
            // northern quarry hills, rising over ~50 m so most slopes stay walkable
            float hill = S(.33f, .12f, v) * S(.16f, .28f, u) * S(.70f, .58f, u);
            h += hill * (11 + Noise(p.x, p.z, .045f, 11) * 9);
            // the burnt Ashen plateau north-east of the river
            h += S(.60f, .74f, u) * S(.62f, .46f, v) * (1.2f + Noise(p.x, p.z, .06f, 5) * 2.4f);
            // a rim of hills round the map edge
            float edge = Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v));
            h += S(.07f, 0, edge) * (7 + Noise(p.x, p.z, .05f, 17) * 6);
            // level ground for the town and the camp
            h = Mathf.Lerp(3.2f, h, S(30, 42, Flat(p, Town)));
            h = Mathf.Lerp(3.6f, h, S(24, 34, Flat(p, Camp)));
            // roads ease the ground under them
            h = Mathf.Lerp(Mathf.Lerp(h, 3, .25f), h, S(3, 7, RoadDistance(p)));
            // the river: a deep bed, shallow at the ford
            float d = Distance(p, River);
            // the ford is a band across the river (which runs north-south there), not a spot
            float ford = S(24, 11, Mathf.Abs(p.z - Ford.z)) * S(44, 28, Mathf.Abs(p.x - Ford.x));
            float half = Mathf.Lerp(6.5f, 9, ford);
            float bed = Mathf.Lerp(-2.8f, -.3f, ford);
            // banks slope gently enough to walk, and very gently down to the ford
            h = Mathf.Lerp(bed, h, S(half * .55f, half + 9 + ford * 12, d));
            return h;
        }

        [MenuItem("KING OR DEATH/Generate Stone Ford level (overwrites the scene)")]
        static void BuildFromMenu()
        {
            if (EditorUtility.DisplayDialog("Stone Ford", "Regenerate the Stone Ford scene and terrain? Manual edits to them are lost.", "Regenerate", "Cancel"))
                Build();
        }

        public static void Build()
        {
            LevelForge.Forge();
            System.IO.Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Random.InitState(2207);

            var terrain = built = BuildTerrain();
            var (level, session, story) = Systems("STONE FORD", terrain, Size, Town + new Vector3(4, 3.2f, -10));
            session.posts = new Outpost[0];
            session.den = Level0(Den);

            var world = new GameObject("World").transform;
            var keep = Place("Buildings/keep", Town, 0, world);
            var store = keep.GetComponent<ResourceStore>();
            store.title = "Stone Ford";
            store.wood = 220;
            store.stone = 80;
            store.food = 160;
            session.keep = store;
            PlaceRuins(world);
            PlaceNature(world);
            var hall = PlaceCamp(world);
            PlaceTroops(world, keep.GetComponent<Building>());

            WireStory(story, hall);
            AddWater(Size);
            AddCameraAndLight(level.cameraHome);
            SaveScene(Scene);
            Debug.Log("STONE FORD READY: trees " + terrain.terrainData.treeInstanceCount);
        }

        // The level's root: map rules (a town with a shared stock and the full build menu) and every match system.
        internal static (Level, GameSession, Story) Systems(string name, Terrain terrain, float size, Vector3 home)
        {
            var root = new GameObject(name);
            var level = root.AddComponent<Level>();
            level.terrain = terrain;
            level.bounds = new Rect(-size / 2, -size / 2, size, size);
            level.waterLevel = 0;
            level.fordDepth = .6f;
            level.maxSlope = 34;
            level.sharedStock = true;
            level.cameraHome = home;
            level.buildings = new[] { "house", "farm", "storehouse", "lumbermill", "quarry", "barracks", "tower" }
                .Select(id => AssetDatabase.LoadAssetAtPath<BuildingDef>("Assets/_Game/ScriptableObjects/Buildings/" + id + ".asset"))
                .ToArray();
            var session = root.AddComponent<GameSession>();
            session.config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/ScriptableObjects/FrontierConfig.asset");
            root.AddComponent<NavGrid>();
            root.AddComponent<CorpseSystem>();
            root.AddComponent<EcologySystem>();
            root.AddComponent<TerritorySystem>();
            root.AddComponent<BuildingPlacement>();
            root.AddComponent<SelectionController>();
            return (level, session, root.AddComponent<Story>());
        }

        // HUD and pause menu, then the scene is saved and listed in the build.
        internal static void SaveScene(string path)
        {
            PrototypeBuilder.AddPauseMenu();
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), path);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == path))
            {
                scenes.Add(new EditorBuildSettingsScene(path, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
            AssetDatabase.SaveAssets();
        }

        static Terrain built;

        // Ground under p: the generated terrain once it exists, the designed height before.
        static Vector3 Level0(Vector3 p) => new Vector3(p.x, built ? built.SampleHeight(p) + Base : Height(p), p.z);

        static Terrain BuildTerrain()
        {
            var data = new TerrainData { heightmapResolution = 513 };
            data.size = new Vector3(Size, Depth, Size);
            data.alphamapResolution = 512;
            data.baseMapResolution = 1024;
            int n = data.heightmapResolution;
            var heights = new float[n, n];
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector3(-Size / 2 + x * Size / (n - 1), 0, -Size / 2 + z * Size / (n - 1));
                heights[z, x] = Mathf.Clamp01((Height(p) - Base) / Depth);
            }
            data.SetHeights(0, 0, heights);
            string[] names = { "grass", "meadow", "dirt", "road", "rock", "sand", "forest", "field" };
            data.terrainLayers = names.Select(nm => AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/_Game/Art/Terrain/" + nm + ".terrainlayer")).ToArray();
            AssetDatabase.CreateAsset(data, Folder + "/StoneFord_Terrain.asset");
            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.position = new Vector3(-Size / 2, Base, -Size / 2);
            var terrain = go.GetComponent<Terrain>();
            terrain.heightmapPixelError = 3;
            terrain.basemapDistance = 400;
            terrain.treeDistance = 600;
            terrain.treeBillboardDistance = 400;
            terrain.drawInstanced = true;
            Paint(data, go.transform.position);
            PlantTrees(data, go.transform.position);
            go.AddComponent<Forest>().terrain = terrain;
            return terrain;
        }

        // Layers: 0 grass, 1 meadow, 2 dirt, 3 road, 4 rock, 5 sand, 6 forest, 7 field.
        static void Paint(TerrainData data, Vector3 origin)
        {
            int res = data.alphamapResolution;
            var maps = new float[res, res, 8];
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                var p = new Vector3(-Size / 2 + (x + .5f) * Size / res, 0, -Size / 2 + (z + .5f) * Size / res);
                float u = (p.x + Size / 2) / Size,
                    v = (Size / 2 - p.z) / Size;
                float h = data.GetInterpolatedHeight((x + .5f) / res, (z + .5f) / res) + origin.y;
                float steep = data.GetSteepness((x + .5f) / res, (z + .5f) / res);
                var w = new float[8];
                float mead = S(.35f, .7f, Noise(p.x, p.z, .03f, 23));
                w[0] = 1 - mead;
                w[1] = mead;
                float ashen = S(.58f, .66f, u) * S(.62f, .5f, v);
                w[2] += ashen * .75f + S(30, 18, Flat(p, Town)) * .45f + S(26, 14, Flat(p, Camp)) * .8f;
                w[4] += ashen * .35f * Noise(p.x, p.z, .08f, 9);
                w[6] += Forest(u, v) * 1.4f;
                foreach (var f in Fields)
                {
                    var d = new Vector2((u - f.c.x) / f.r.x, (v - f.c.y) / f.r.y);
                    w[7] += S(1.05f, .85f, d.magnitude) * 3;
                }
                w[5] += S(1.6f, .4f, h) * 4;
                w[4] += S(20, 32, steep) * 6;
                w[3] += S(3.2f, 1.6f, RoadDistance(p)) * 6 + S(12, 9, Flat(p, Town)) * 2;
                float sum = w.Sum();
                for (int i = 0; i < 8; i++)
                    maps[z, x, i] = w[i] / sum;
            }
            data.SetAlphamaps(0, 0, maps);
        }

        // Forest cover 0..1 in reference coordinates: the north-west, south-west and south-east woods.
        static float Forest(float u, float v)
        {
            float f = Mathf.Max(S(.32f, .22f, u) * S(.26f, .18f, v), S(.08f, .03f, u) * S(.62f, .5f, v));
            f = Mathf.Max(f, S(.76f, .84f, v) * S(.47f, .40f, u));
            f = Mathf.Max(f, S(.6f, .66f, u) * S(.56f, .62f, v));
            f = Mathf.Max(f, S(.05f, .02f, Mathf.Min(u, v)) * .8f);
            return f;
        }

        static void PlantTrees(TerrainData data, Vector3 origin)
        {
            var pine = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "/Nature/Pine.prefab");
            var oak = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "/Nature/Oak.prefab");
            data.treePrototypes = new[] { new TreePrototype { prefab = pine }, new TreePrototype { prefab = oak } };
            var trees = new List<TreeInstance>();
            for (float x = -Size / 2 + 3; x < Size / 2 - 3; x += 4.2f)
            for (float z = -Size / 2 + 3; z < Size / 2 - 3; z += 4.2f)
            {
                var p = new Vector3(x + Random.Range(-1.6f, 1.6f), 0, z + Random.Range(-1.6f, 1.6f));
                float u = (p.x + Size / 2) / Size,
                    v = (Size / 2 - p.z) / Size;
                float chance = Forest(u, v) * .85f + .015f; // lone trees in the open
                if (Random.value > chance)
                    continue;
                float h = data.GetInterpolatedHeight(u, 1 - v) + origin.y;
                if (h < 1.4f || data.GetSteepness(u, 1 - v) > 28 || RoadDistance(p) < 5 || Flat(p, Town) < 40 || Flat(p, Camp) < 32 || Flat(p, Den) < 9)
                    continue;
                if (Fields.Any(f => new Vector2((u - f.c.x) / f.r.x, (v - f.c.y) / f.r.y).magnitude < 1.15f))
                    continue;
                float s = Random.Range(.85f, 1.25f);
                trees.Add(new TreeInstance
                {
                    position = new Vector3(u, 0, 1 - v),
                    prototypeIndex = Random.value < (v < .5f ? .75f : .6f) ? 0 : 1,
                    widthScale = s,
                    heightScale = s * Random.Range(.9f, 1.1f),
                    rotation = Random.Range(0, Mathf.PI * 2),
                    color = Color.white,
                    lightmapColor = Color.white,
                });
            }
            data.SetTreeInstances(trees.ToArray(), true);
        }

        static GameObject Place(string kit, Vector3 at, float yaw, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "/" + kit + ".prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetPositionAndRotation(Level0(at), Quaternion.Euler(0, yaw, 0));
            return go;
        }

        // Broken town walls round the keep, open toward the ford, the west road and the quarry road.
        static void PlaceRuins(Transform world)
        {
            var parent = new GameObject("Ruined walls").transform;
            parent.SetParent(world);
            for (int a = 0; a < 360; a += 24)
            {
                if (a < 20 || a > 340 || (a > 75 && a < 110) || (a > 150 && a < 200))
                    continue; // gates: east to the ford, north to the quarry, west to the road
                var dir = Quaternion.Euler(0, -a, 0) * Vector3.right;
                Place("Nature/RuinWall", Town + dir * 31, -a + 90 + Random.Range(-8f, 8f), parent);
            }
        }

        static void PlaceNature(Transform world)
        {
            var parent = new GameObject("Deposits and props").transform;
            parent.SetParent(world);
            foreach (var p in new[] { new Vector3(-20, 0, 92), new Vector3(-6, 0, 101), new Vector3(-36, 0, 104), new Vector3(4, 0, 84), new Vector3(-46, 0, 86), new Vector3(-62, 0, -64), new Vector3(42, 0, 62) })
                Place("Nature/StoneDeposit", p, Random.Range(0, 360f), parent);
            foreach (var c in new[] { new Vector3(-52, 0, -22), new Vector3(-4, 0, -32), new Vector3(62, 0, -78), new Vector3(-80, 0, 40) })
                for (int i = 0; i < 4; i++)
                    Place("Nature/BerryBush", c + new Vector3(Random.Range(-5f, 5f), 0, Random.Range(-5f, 5f)), Random.Range(0, 360f), parent);
            int placed = 0;
            for (int tries = 0; tries < 400 && placed < 26; tries++)
            {
                var p = new Vector3(Random.Range(-115f, 115f), 0, Random.Range(-115f, 115f));
                float h = Height(p);
                if (h < 1.5f || RoadDistance(p) < 6 || Flat(p, Town) < 42 || Flat(p, Camp) < 34)
                    continue;
                Place("Nature/Boulder", p, Random.Range(0, 360f), parent);
                placed++;
            }
            Place("Nature/WolfDen", Den + new Vector3(4, 0, 4), -135, parent);
        }

        static Building PlaceCamp(Transform world)
        {
            var parent = new GameObject("Ashen war camp").transform;
            parent.SetParent(world);
            var hall = Place("Buildings/ashen_hall", Camp, 200, parent);
            foreach (var p in new[] { new Vector3(60, 0, 42), new Vector3(86, 0, 22), new Vector3(62, 0, 17) })
                Place("Buildings/ashen_tower", p, Random.Range(0, 360f), parent);
            var camp = hall.AddComponent<WarCamp>();
            var gate = new GameObject("Gate").transform;
            gate.SetParent(hall.transform);
            gate.position = Level0(Camp + new Vector3(-15, 0, -7));
            camp.gate = gate;
            camp.autoStart = 600;
            camp.firstDelay = 90;
            camp.interval = 150;
            camp.firstSize = 4;
            camp.growth = 2;
            camp.guards = 6;
            return hall.GetComponent<Building>();
        }

        static void PlaceTroops(Transform world, Building keep)
        {
            var parent = new GameObject("Crown troops").transform;
            parent.SetParent(world);
            var front = keep.transform.position + Vector3.back * 13;
            for (int i = 0; i < 5; i++)
                Place("Units/Crown_Worker", front + new Vector3(-6 + i * 2, 0, -1), 180, parent);
            for (int i = 0; i < 4; i++)
                Place("Units/Crown_Swordsman", front + new Vector3(6 + (i % 2) * 2, 0, 1 - (i / 2) * 2), 90, parent);
            for (int i = 0; i < 2; i++)
                Place("Units/Crown_Archer", front + new Vector3(10, 0, 1 - i * 2), 90, parent);
            var wild = new GameObject("Wildlife").transform;
            wild.SetParent(world);
            for (int i = 0; i < 4; i++)
                Place("Units/Wolf", Den + new Vector3(-4 + i * 2.5f, 0, -6), Random.Range(0, 360f), wild);
        }

        static void WireStory(Story story, Building hall)
        {
            var camp = hall.GetComponent<WarCamp>();
            Story.Beat Beat(string key, Story.Goal goal, string target, int count) => new Story.Beat { key = key, goal = goal, target = target, count = count };
            var barracks = Beat("sf_barracks", Story.Goal.Build, "barracks", 1);
            barracks.announce = "ann.sf.barracks";
            UnityEventTools.AddVoidPersistentListener(barracks.onComplete, camp.StartWaves);
            var burn = Beat("sf_camp", Story.Goal.Destroy, "", 1);
            burn.building = hall;
            story.beats = new[]
            {
                Beat("sf_houses", Story.Goal.Build, "house", 2),
                Beat("sf_farm", Story.Goal.Build, "farm", 1),
                Beat("sf_stone", Story.Goal.Stock, "stone", 150),
                barracks,
                Beat("sf_army", Story.Goal.Army, "", 8),
                Beat("sf_hold", Story.Goal.Waves, "", 2),
                burn,
            };
        }

        internal static void AddWater(float size)
        {
            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Water";
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.transform.position = new Vector3(0, -.05f, 0);
            water.transform.localScale = new Vector3(size / 10, 1, size / 10);
            water.GetComponent<Renderer>().sharedMaterial = LevelForge.WaterMaterial();
            water.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            water.AddComponent<WaterFlow>();
        }

        internal static void AddCameraAndLight(Vector3 home)
        {
            var cam = new GameObject("RTS Camera");
            cam.tag = "MainCamera";
            var camera = cam.AddComponent<UnityEngine.Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 38;
            camera.farClipPlane = 400;
            camera.nearClipPlane = .1f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.18f, .22f, .2f);
            cam.AddComponent<AudioListener>();
            var rts = cam.AddComponent<RtsCamera>();
            rts.focus = home;
            rts.zoom = 38;
            cam.transform.rotation = Quaternion.Euler(55, 0, 0);
            cam.transform.position = home - cam.transform.forward * 85;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(48, -38, 0);
            sun.color = new Color(1, .9f, .76f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .75f;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.56f, .62f, .66f);
            RenderSettings.ambientEquatorColor = new Color(.4f, .43f, .38f);
            RenderSettings.ambientGroundColor = new Color(.24f, .24f, .2f);
            RenderSettings.fog = false;
        }
    }
}
