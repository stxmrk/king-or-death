using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;

namespace KingOrDeath.Editor
{
    // Generates chapter I, The First Frontier, ONCE from the layout of Docs/Art/Frontier/map_overview.jpg: a spring
    // valley split by the Silverrun with one stone bridge; Crownwatch keep inside a palisade on the west bank with
    // old fields; Pineward post in the Pinewood; stone in the south-west hills; on the east bank Eastwatch held by
    // Ashen scouts, their war camp, the Greyfang den and the ruins of the Forgotten Crown. The saved scene
    // (Scenes/Frontier.unity, terrain in Levels/Frontier/) is then the source of truth: edit it with the terrain
    // tools and by moving prefabs. Running this again overwrites those edits.
    public static class FrontierBuilder
    {
        const string Scene = "Assets/_Game/Scenes/Frontier.unity",
            Folder = "Assets/_Game/Levels/Frontier",
            Kit = "Assets/_Game/Prefabs/Kit";
        const float Size = 192,
            Depth = 40,
            Base = -8; // terrain y: world height = Base + local

        // Landmarks, world X (east) and Z (north).
        static readonly Vector3 Keep = new Vector3(-38, 0, 38),
            BridgeAt = new Vector3(14, 0, 0),
            Pineward = new Vector3(-56, 0, 72),
            Eastwatch = new Vector3(52, 0, 16),
            Camp = new Vector3(80, 0, 34),
            Den = new Vector3(66, 0, 76),
            Ruins = new Vector3(60, 0, -46),
            Hills = new Vector3(-56, 0, -56);
        const float Wall = 22; // palisade radius round the keep

        // Polylines as (x, z).
        static readonly Vector2[] River = { new(6, 100), new(12, 80), new(22, 58), new(24, 36), new(18, 16), new(14, 0), new(16, -16), new(24, -36), new(26, -58), new(20, -80), new(14, -100) };
        static readonly Vector2[][] Roads =
        {
            new[] { new Vector2(-100, -2), new(-70, 0), new(-44, 4), new(-20, 2), new(2, 0), new(26, 0), new(42, 6), new(60, 8), new(100, 12) }, // the King's road over the bridge
            new[] { new Vector2(-44, 4), new(-40, 8), new(-38, 16), new(-38, 28) }, // south gate to the keep
            new[] { new Vector2(-47, 58), new(-52, 64), new(-56, 70) }, // north gate to Pineward
            new[] { new Vector2(-16, 38), new(-6, 30), new(0, 12), new(2, 0) }, // east gate to the bridge
            new[] { new Vector2(-60, 38), new(-72, 40) }, // west gate to the fields
            new[] { new Vector2(-44, 4), new(-48, -14), new(-52, -28) }, // to the quarry hills
            new[] { new Vector2(42, 6), new(48, 12) }, // to Eastwatch
            new[] { new Vector2(58, 18), new(70, 28) }, // Eastwatch to the war camp
            new[] { new Vector2(36, 2), new(48, -20), new(56, -34) }, // to the ruins
        };
        static readonly (Vector2 c, Vector2 r)[] Fields = { (new(-74, 42), new(13, 9)), (new(-72, 16), new(11, 7)) };

        static float S(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

        static float Noise(float x, float z, float scale, float seed) =>
            Mathf.PerlinNoise(x * scale + seed, z * scale + seed * .7f) * .5f
            + Mathf.PerlinNoise(x * scale * 2.1f + seed * 1.3f, z * scale * 2.1f) * .3f
            + Mathf.PerlinNoise(x * scale * 4.3f, z * scale * 4.3f + seed) * .2f;

        static float Distance(Vector3 p, Vector2[] line)
        {
            float best = float.MaxValue;
            var q = new Vector2(p.x, p.z);
            for (int i = 0; i + 1 < line.Length; i++)
            {
                var ab = line[i + 1] - line[i];
                float t = Mathf.Clamp01(Vector2.Dot(q - line[i], ab) / Mathf.Max(ab.sqrMagnitude, .001f));
                best = Mathf.Min(best, (q - (line[i] + ab * t)).magnitude);
            }
            return best;
        }

        static float RoadDistance(Vector3 p) => Roads.Min(r => Distance(p, r));

        static float Flat(Vector3 p, Vector3 c) => new Vector2(p.x - c.x, p.z - c.z).magnitude;

        static float InField(Vector3 p) => Fields.Max(f => S(1.05f, .85f, new Vector2((p.x - f.c.x) / f.r.x, (p.z - f.c.y) / f.r.y).magnitude));

        // World height of the designed land at p (before the terrain resolution).
        static float Height(Vector3 p)
        {
            float h = 3 + (Noise(p.x, p.z, .02f, 3) - .5f) * 2.4f;
            // the south-west quarry hills and the rise behind the den
            h += S(48, 16, Flat(p, Hills)) * (7 + Noise(p.x, p.z, .05f, 11) * 11);
            h += S(34, 12, Flat(p, Den + new Vector3(10, 0, 14))) * (6 + Noise(p.x, p.z, .06f, 7) * 6);
            // a rim of low wooded hills round the map edge, gentle enough not to read as a rock frame
            float edge = Mathf.Min(Size / 2 - Mathf.Abs(p.x), Size / 2 - Mathf.Abs(p.z));
            h += S(24, 0, edge) * (4 + Noise(p.x, p.z, .05f, 17) * 5);
            // level ground for the town, the posts, the camp and the ruins
            h = Mathf.Lerp(4.2f, h, S(Wall + 4, Wall + 16, Flat(p, Keep)));
            h = Mathf.Lerp(3.4f, h, S(12, 20, Flat(p, Pineward)));
            h = Mathf.Lerp(3.4f, h, S(12, 20, Flat(p, Eastwatch)));
            h = Mathf.Lerp(3.6f, h, S(20, 30, Flat(p, Camp)));
            h = Mathf.Lerp(3.2f, h, S(16, 26, Flat(p, Ruins)));
            h = Mathf.Lerp(3.2f, h, S(8, 14, Flat(p, Den)));
            // roads ease the ground under them
            h = Mathf.Lerp(Mathf.Lerp(h, 3, .3f), h, S(3, 8, RoadDistance(p)));
            // the river: a deep bed with steep banks; the bridge is the only way over. At the bridge the channel
            // narrows and the approaches are level, so the deck's ends land on flat ground.
            float atBridge = S(18, 8, Mathf.Abs(p.z - BridgeAt.z)) * S(30, 16, Mathf.Abs(p.x - BridgeAt.x));
            float d = Distance(p, River);
            h = Mathf.Lerp(h, 3.4f, atBridge * S(5, 8, d));
            return Mathf.Lerp(-2.6f, h, S(3, Mathf.Lerp(10, 7, atBridge), d));
        }

        // Forest cover 0..1: the Pinewood (north-west), the Greyfang wood (north-east), groves elsewhere.
        static float Forest(Vector3 p)
        {
            float pinewood = Mathf.Max(S(0, -12, p.x) * S(38, 50, p.z), S(12, 2, p.x) * S(60, 72, p.z));
            float greyfang = S(28, 38, p.x) * S(42, 52, p.z);
            float hillside = S(48, 30, Flat(p, Hills)) * .4f; // scattered pines among the rocks
            float crown = S(36, 46, p.x) * S(-56, -66, p.z) * .9f; // the wood behind the ruins
            float groves = S(.52f, .66f, Noise(p.x, p.z, .035f, 41)) * .85f;
            float rim = S(16, 4, Mathf.Min(Size / 2 - Mathf.Abs(p.x), Size / 2 - Mathf.Abs(p.z))) * .8f;
            return Mathf.Max(Mathf.Max(Mathf.Max(pinewood, greyfang), Mathf.Max(groves, rim)), Mathf.Max(hillside, crown));
        }

        [MenuItem("KING OR DEATH/Generate The First Frontier level (overwrites the scene)")]
        static void BuildFromMenu()
        {
            if (EditorUtility.DisplayDialog("The First Frontier", "Regenerate the First Frontier scene and terrain? Manual edits to them are lost.", "Regenerate", "Cancel"))
                Build();
        }

        static Terrain built;

        // Ground under p: the generated terrain once it exists, the designed height before.
        static Vector3 Ground(Vector3 p) => new Vector3(p.x, built ? built.SampleHeight(p) + Base : Height(p), p.z);

        public static void Build()
        {
            LevelForge.Forge();
            System.IO.Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            Random.InitState(1739);
            built = null;
            var terrain = built = BuildTerrain();
            var (level, session, story) = LevelBuilder.Systems("THE FIRST FRONTIER", terrain, Size, Ground(Keep + new Vector3(8, 0, -16)));
            session.den = Ground(Den);
            level.gameObject.AddComponent<RuntimeVerification>(); // the -verify player run checks this level

            var world = new GameObject("World").transform;
            var keep = Place("Buildings/keep", Keep, 0, world);
            var store = keep.GetComponent<ResourceStore>();
            store.title = "Crownwatch";
            store.wood = 200;
            store.stone = 100;
            store.food = 150;
            session.keep = store;
            PlaceBridge(world);
            PlaceTown(world);
            var pineward = PlacePost("Pineward", Pineward, Faction.Neutral, world);
            var eastwatch = PlacePost("Eastwatch", Eastwatch, Faction.Enemy, world);
            eastwatch.store.stone = 80;
            eastwatch.store.food = 60;
            session.posts = new[] { pineward, eastwatch };
            PlaceNature(world);
            var camp = PlaceAshen(world);
            PlaceTroops(world, keep.GetComponent<Building>());
            WireStory(story, pineward, eastwatch, camp);

            LevelBuilder.AddWater(Size);
            LevelBuilder.AddCameraAndLight(level.cameraHome);
            LevelBuilder.SaveScene(Scene);
            Debug.Log("FIRST FRONTIER READY: trees " + terrain.terrainData.treeInstanceCount);
        }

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
            // an asset before the layers go on, or its alpha maps are not saved
            AssetDatabase.DeleteAsset(Folder + "/Frontier_Terrain.asset");
            AssetDatabase.CreateAsset(data, Folder + "/Frontier_Terrain.asset");
            string[] names = { "grass", "flowers", "dirt", "road", "rock", "sand", "forest", "field" };
            data.terrainLayers = names.Select(nm => AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/_Game/Art/Terrain/" + nm + ".terrainlayer")).ToArray();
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

        // Layers: 0 grass, 1 flowers, 2 dirt, 3 road, 4 rock, 5 sand, 6 forest, 7 field.
        static void Paint(TerrainData data, Vector3 origin)
        {
            int res = data.alphamapResolution;
            var maps = new float[res, res, 8];
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                var p = new Vector3(-Size / 2 + (x + .5f) * Size / res, 0, -Size / 2 + (z + .5f) * Size / res);
                float h = data.GetInterpolatedHeight((x + .5f) / res, (z + .5f) / res) + origin.y;
                float steep = data.GetSteepness((x + .5f) / res, (z + .5f) / res);
                var w = new float[8];
                float bloom = S(.42f, .68f, Noise(p.x, p.z, .028f, 23));
                w[0] = 1 - bloom;
                w[1] = bloom * 1.2f;
                // trodden ground in the town, at the posts, round the camp and the den
                w[2] += S(Wall + 2, Wall - 8, Flat(p, Keep)) * .7f + S(14, 6, Flat(p, Pineward)) * .6f + S(14, 6, Flat(p, Eastwatch)) * .8f
                    + S(28, 12, Flat(p, Camp)) * 1.4f + S(12, 4, Flat(p, Den)) * 1.2f + S(20, 8, Flat(p, Ruins)) * .5f;
                // the Ashen have burnt the ground round their camp
                w[4] += S(26, 10, Flat(p, Camp)) * .5f * Noise(p.x, p.z, .09f, 9);
                w[6] += Forest(p) * 1.5f;
                w[7] += InField(p) * 3;
                // stony river banks and the hills' bare rock
                float bank = Distance(p, River);
                w[5] += S(1.6f, .3f, h) * 4 + S(11, 7, bank) * S(.4f, .6f, Noise(p.x, p.z, .12f, 31)) * 2;
                w[4] += S(20, 30, steep) * 6 + S(11, 7, bank) * S(.55f, .75f, Noise(p.x, p.z, .1f, 37)) * 2.5f;
                w[4] += S(40, 20, Flat(p, Hills)) * S(.45f, .7f, Noise(p.x, p.z, .07f, 13)) * 2;
                // roads, the keep's yard, the ruins' paving and a cobbled ring marking each post's capture circle
                w[3] += S(3, 1.6f, RoadDistance(p)) * 6 + S(11, 8, Flat(p, Keep)) * 3 + S(9, 5, Flat(p, Ruins)) * 3;
                foreach (var post in new[] { Pineward, Eastwatch })
                    w[3] += S(1.4f, .5f, Mathf.Abs(Flat(p, post) - 7)) * 5;
                float sum = w.Sum();
                for (int i = 0; i < 8; i++)
                    maps[z, x, i] = w[i] / sum;
            }
            data.SetAlphamaps(0, 0, maps);
        }

        static void PlantTrees(TerrainData data, Vector3 origin)
        {
            GameObject Prefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "/Nature/" + name + ".prefab");
            data.treePrototypes = new[] { new TreePrototype { prefab = Prefab("Pine") }, new TreePrototype { prefab = Prefab("Oak") }, new TreePrototype { prefab = Prefab("DeadTree") } };
            var trees = new List<TreeInstance>();
            for (float x = -Size / 2 + 3; x < Size / 2 - 3; x += 4)
            for (float z = -Size / 2 + 3; z < Size / 2 - 3; z += 4)
            {
                var p = new Vector3(x + Random.Range(-1.5f, 1.5f), 0, z + Random.Range(-1.5f, 1.5f));
                float u = (p.x + Size / 2) / Size,
                    v = (p.z + Size / 2) / Size;
                if (Random.value > Forest(p) * .85f + .012f) // lone trees in the open
                    continue;
                float h = data.GetInterpolatedHeight(u, v) + origin.y;
                if (h < 1.6f || data.GetSteepness(u, v) > 38 || RoadDistance(p) < 5 || InField(p) > .05f)
                    continue;
                if (Flat(p, Keep) < Wall + 8 || Flat(p, Pineward) < 17 || Flat(p, Eastwatch) < 18 || Flat(p, Camp) < 28 || Flat(p, Den) < 10 || Flat(p, Ruins) < 20 || Flat(p, BridgeAt) < 20)
                    continue;
                bool greyfang = p.x > 30 && p.z > 46;
                float s = Random.Range(.85f, 1.25f);
                trees.Add(new TreeInstance
                {
                    position = new Vector3(u, 0, v),
                    prototypeIndex = greyfang && Random.value < .25f ? 2 : Random.value < (p.z > 0 ? .75f : .55f) ? 0 : 1,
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
            go.transform.SetPositionAndRotation(Ground(at), Quaternion.Euler(0, yaw, 0));
            return go;
        }

        static Transform Group(string name, Transform world)
        {
            var t = new GameObject(name).transform;
            t.SetParent(world);
            return t;
        }

        // The bridge spans the river east-west; its deck ends are set flush with the banks.
        static void PlaceBridge(Transform world)
        {
            var go = Place("Nature/StoneBridge", BridgeAt, 90, Group("Silverrun bridge", world));
            var bridge = go.GetComponent<Bridge>();
            float bank = (Ground(BridgeAt + Vector3.left * bridge.half.y).y + Ground(BridgeAt + Vector3.right * bridge.half.y).y) / 2;
            var p = go.transform.position;
            p.y = bank - Mathf.Min(bridge.deck[0], bridge.deck[bridge.deck.Length - 1]);
            go.transform.position = p;
        }

        // Crownwatch: a palisade ring with four gates, the vanguard's tents and campfire, a well, stores of
        // supplies, and the old fields west of the wall with fences, wheat and hay.
        static void PlaceTown(Transform world)
        {
            var wall = Group("Crownwatch palisade", world);
            float[] gates = { -90, 0, 114, 180 }; // south road, east road, north road, west fields
            for (float a = 0; a < 360; a += 15.6f)
            {
                if (gates.Any(g => Mathf.Abs(Mathf.DeltaAngle(a, g)) < 13))
                    continue;
                var dir = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0, Mathf.Sin(a * Mathf.Deg2Rad));
                Place("Nature/Palisade", Keep + dir * Wall, -a - 90, wall);
            }
            var town = Group("Crownwatch yard", world);
            Place("Nature/Well", Keep + new Vector3(10, 0, -12), 20, town);
            Place("Nature/Tent", Keep + new Vector3(-14, 0, -12), 30, town);
            Place("Nature/Tent", Keep + new Vector3(-8, 0, -18), 10, town);
            Place("Nature/Tent", Keep + new Vector3(-16, 0, -3), 70, town);
            Place("Nature/Campfire", Keep + new Vector3(-9, 0, -10), 0, town);
            Place("Nature/Crates", Keep + new Vector3(11, 0, 2), 15, town);
            Place("Nature/Crates", Keep + new Vector3(12, 0, -4), -30, town);
            Place("Nature/Signpost", new Vector3(-41, 0, 7), 20, town);
            Place("Nature/Signpost", new Vector3(4, 0, 6), -60, town);
            var fields = Group("Old fields", world);
            foreach (var (c, r) in Fields)
            {
                // fences along the long north and south edges, gaps at the ends
                for (float x = -r.x + 3; x <= r.x - 3; x += 5.2f)
                    for (int side = -1; side <= 1; side += 2)
                        Place("Nature/Fence", new Vector3(c.x + x, 0, c.y + side * (r.y + 1.5f)), Random.Range(-4f, 4f), fields);
                Place("Nature/Haystack", new Vector3(c.x + r.x + 3, 0, c.y + 2), Random.Range(0, 360f), fields);
                for (int i = 0; i < 3; i++)
                    Place("Nature/Wheat", new Vector3(c.x - r.x * .6f + i * 4.2f, 0, c.y + r.y * .55f), 0, fields);
            }
        }

        static Outpost PlacePost(string title, Vector3 at, Faction owner, Transform world)
        {
            var group = Group(title, world);
            var post = Place("Buildings/Outpost", at, 0, group).GetComponent<Outpost>();
            post.name = title + " post";
            post.store.title = title;
            post.store.owner = owner;
            post.store.radius = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/ScriptableObjects/FrontierConfig.asset").outpostRadius;
            // the store's own ground: the prefab places it 10 m east of the flag
            post.store.transform.position = Ground(post.store.transform.position);
            Place("Nature/Crates", at + new Vector3(-7, 0, 8), 25, group);
            if (owner == Faction.Neutral)
            {
                Place("Nature/LogPile", at + new Vector3(4, 0, 10), -15, group);
                Place("Nature/LogPile", at + new Vector3(-9, 0, -2), 70, group);
            }
            else
                Place("Nature/Campfire", at + new Vector3(-6, 0, -8), 0, group);
            return post;
        }

        static void PlaceNature(Transform world)
        {
            var parent = Group("Deposits and props", world);
            foreach (var p in new[] { new Vector3(-28, 0, -34), new Vector3(-58, 0, -20), new Vector3(-86, 0, -40), new Vector3(-24, 0, -64) })
                Place("Nature/StoneDeposit", p, Random.Range(0, 360f), parent);
            foreach (var c in new[] { new Vector3(-12, 0, 46), new Vector3(-82, 0, 4), new Vector3(36, 0, -22) })
                for (int i = 0; i < 4; i++)
                    Place("Nature/BerryBush", c + new Vector3(Random.Range(-5f, 5f), 0, Random.Range(-5f, 5f)), Random.Range(0, 360f), parent);
            int placed = 0;
            for (int tries = 0; tries < 400 && placed < 22; tries++)
            {
                var p = new Vector3(Random.Range(-88f, 88f), 0, Random.Range(-88f, 88f));
                if (Height(p) < 1.8f || RoadDistance(p) < 6 || Flat(p, Keep) < Wall + 10 || Flat(p, Camp) < 30 || InField(p) > 0
                    || Flat(p, Pineward) < 18 || Flat(p, Eastwatch) < 18 || Flat(p, Ruins) < 20 || Flat(p, BridgeAt) < 22)
                    continue;
                Place("Nature/Boulder", p, Random.Range(0, 360f), parent);
                placed++;
            }
            Place("Nature/WolfDen", Den + new Vector3(5, 0, 6), -140, parent);
            // the Forgotten Crown: a broken ring of walls round an old king's statue, with good stone in the ruins
            var ruins = Group("The Forgotten Crown", world);
            Place("Nature/KingStatue", Ruins, 200, ruins);
            for (int a = 20; a < 360; a += 52)
            {
                var dir = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0, Mathf.Sin(a * Mathf.Deg2Rad));
                Place("Nature/RuinWall", Ruins + dir * 14, -a - 90 + Random.Range(-10f, 10f), ruins);
            }
            Place("Nature/StoneDeposit", Ruins + new Vector3(18, 0, 6), 40, ruins);
            Place("Nature/StoneDeposit", Ruins + new Vector3(-12, 0, -18), 160, ruins);
        }

        // Eastwatch's palisade and the Ashen war camp behind it: hall, tents, fire and a tower toward the river.
        static WarCamp PlaceAshen(Transform world)
        {
            var parent = Group("Ashen war camp", world);
            foreach (float a in new[] { 60f, 90f, 120f, 240f, 270f, 300f })
            {
                var dir = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0, Mathf.Sin(a * Mathf.Deg2Rad));
                Place("Nature/Palisade", Eastwatch + dir * 12, -a - 90, parent);
            }
            Place("Buildings/ashen_tower", Eastwatch + new Vector3(-4, 0, 13), 0, parent);
            var hall = Place("Buildings/ashen_hall", Camp, 90, parent);
            foreach (var p in new[] { new Vector3(-8, 0, 13), new Vector3(9, 0, 11), new Vector3(11, 0, -9), new Vector3(-6, 0, -13) })
                Place("Nature/AshenTent", Camp + p, Random.Range(0, 360f), parent);
            Place("Nature/Campfire", Camp + new Vector3(-12, 0, 2), 0, parent);
            Place("Buildings/ashen_tower", Camp + new Vector3(-16, 0, 12), 0, parent);
            var camp = hall.AddComponent<WarCamp>();
            var gate = new GameObject("Gate").transform;
            gate.SetParent(hall.transform);
            gate.position = Ground(Camp + new Vector3(-16, 0, -4));
            camp.gate = gate;
            camp.autoStart = 0; // the story starts the waves once Eastwatch falls
            camp.firstDelay = 45;
            camp.interval = 120;
            camp.firstSize = 4;
            camp.growth = 2;
            camp.maxSize = 10;
            camp.guards = 4;
            return camp;
        }

        static void PlaceTroops(Transform world, Building keep)
        {
            var parent = Group("Crown vanguard", world);
            // workers by the well and the stores, the soldiers by their tents
            for (int i = 0; i < 5; i++)
                Place("Units/Crown_Worker", Keep + new Vector3(4 + i * 2, 0, -9), 180, parent);
            for (int i = 0; i < 6; i++)
                Place("Units/Crown_Swordsman", Keep + new Vector3(-8 + (i % 3) * 2.2f, 0, -16 + (i / 3) * 2.2f), 180, parent);
            for (int i = 0; i < 2; i++)
                Place("Units/Crown_Archer", Keep + new Vector3(-1 + i * 2.2f, 0, -16), 180, parent);
            Place("Units/Crown_Wagon", Keep + new Vector3(14, 0, -8), 90, parent);
            var scouts = Group("Ashen scouts at Eastwatch", world);
            for (int i = 0; i < 4; i++)
            {
                var p = Eastwatch + new Vector3(-3 + i * 2, 0, -3 + (i % 2) * 2);
                var u = Place(i == 3 ? "Units/Ashen_Archer" : "Units/Ashen_Raider", p, 270, scouts);
                u.GetComponent<CombatAgent>().rally = Ground(p);
            }
            var wild = Group("Wildlife", world);
            for (int i = 0; i < 4; i++)
                Place("Units/Wolf", Den + new Vector3(-4 + i * 2.5f, 0, -6), Random.Range(0, 360f), wild);
        }

        // Chapter I: settle, supply, arm, take Eastwatch, tend the fallen, hold the bridge. Loc: obj.fr_* (+ .hint).
        static void WireStory(Story story, Outpost pineward, Outpost eastwatch, WarCamp camp)
        {
            story.titleKey = "scn.frontier";
            story.hudTitleKey = "hud.scenario";
            story.chapterKey = "brief.chapter";
            story.briefingKey = "brief.text";
            story.art = "briefing-art";
            story.goalKeys = new[] { "brief.goal.1", "brief.goal.2", "brief.goal.3" };
            story.voice = "vo_briefing";
            Story.Beat Beat(string key, Story.Goal goal, string target = "", int count = 1) => new Story.Beat { key = key, goal = goal, target = target, count = count };
            var takePineward = Beat("fr_pineward", Story.Goal.Capture);
            takePineward.post = pineward;
            var takeEastwatch = Beat("fr_eastwatch", Story.Goal.Capture);
            takeEastwatch.post = eastwatch;
            UnityEventTools.AddVoidPersistentListener(takeEastwatch.onComplete, camp.StartWaves);
            story.beats = new[]
            {
                takePineward,
                Beat("fr_timber", Story.Goal.Milestone, "harvest"),
                Beat("fr_caravan", Story.Goal.Milestone, "delivery"),
                Beat("fr_houses", Story.Goal.Build, "house", 2),
                Beat("fr_farm", Story.Goal.Build, "farm"),
                Beat("fr_army", Story.Goal.Army, "", 12),
                takeEastwatch,
                Beat("fr_fallen", Story.Goal.Milestone, "cleanup"),
                Beat("fr_hold", Story.Goal.Waves, "", 2),
            };
        }
    }
}
