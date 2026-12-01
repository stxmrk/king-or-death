using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingOrDeath.Mapping {
    // Builds a match from the player's .kodmap (SaveSystem.CustomMap) inside the CustomMap scene, which holds every
    // match system but no world. Runs after Level wakes and before Forest, NavGrid and GameSession, so they meet a
    // finished map. Trees go onto the terrain as wood (Forest); each start becomes the player's keep with workers and
    // troops, or a bot's Ashen hall with a war camp that sends raids. Razing every hall wins.
    [DefaultExecutionOrder(-95)]
    public sealed class CustomMapLoader : MonoBehaviour {
        public const string Conquer = MapScriptRunner.Conquer, Sandbox = "cm_sandbox";
        readonly List<Building> halls = new List<Building>();

        void Awake() {
            MapEditorText.Register();
            var catalog = Resources.Load<RuntimeMapCatalog>("RuntimeMapCatalog");
            MapDocument map;
            try {
                map = MapStorage.Load(MapStorage.PathFor(MapStorage.Folder, SaveSystem.CustomMap), catalog);
            } catch (Exception e) {
                // a deleted or broken map: back to the menu before any match system starts
                Debug.LogError(Loc.F("n.cm.fail", e.Message));
                gameObject.SetActive(false);
                SceneManager.LoadScene(MainMenu.MenuScene);
                return;
            }
            Build(map, catalog);
        }

        void Build(MapDocument map, RuntimeMapCatalog catalog) {
            var size = map.size;
            var terrain = BuildTerrain(map, catalog);
            var level = GetComponent<Level>();
            level.terrain = terrain;
            level.bounds = new Rect(0, 0, size.x, size.z);
            level.waterLevel = map.waterLevel;
            var water = FindAnyObjectByType<WaterFlow>();
            if (water) {
                water.transform.position = new Vector3(size.x / 2, map.waterLevel - .05f, size.z / 2);
                water.transform.localScale = new Vector3(size.x / 10, 1, size.z / 10);
            }

            bool fresh = SaveSystem.Pending == null; // a save brings its own units
            var world = new GameObject("World").transform;
            var starts = map.objects.Where(o => o.castleSlot >= 0).ToArray();
            var player = starts.FirstOrDefault(o => o.occupant == CastleOccupant.Player);
            var home = player != null ? player.position : new Vector3(size.x / 2, 0, size.z / 2);
            var session = GetComponent<GameSession>();
            var posts = new List<Outpost>();
            var dens = new List<Vector3>();

            var st = map.settings;
            foreach (var o in map.objects) {
                var item = catalog.Find(o.assetId);
                if (item.tree || item.castle) continue;
                if (item.unit) {
                    // placed units: the catalog's prefab for that side, facing as placed
                    if (fresh) WorldBuilder.SpawnUnit(item.unitKind, item.faction, o.position, UnitCatalog.I.Find(item.unitKind, item.faction).title).transform.rotation = Quaternion.Euler(0, o.yaw, 0);
                    continue;
                }
                var go = Instantiate(item.source ? item.source : item.prefab, o.position, Quaternion.Euler(0, o.yaw, 0), world);
                go.transform.localScale *= o.scale;
                var building = go.GetComponent<Building>();
                if (building && building.def && building.def.fortification && building.def.footprint.x < NavGrid.Cell * 1.5f) {
                    go.transform.rotation = Quaternion.identity; // one nav cell, whichever way it runs
                    building.Face(o.yaw);
                }
                // a town building belongs to the nearest start; Ashen ones stay Ashen
                if (building && building.def && building.owner == Faction.Player) {
                    var near = starts.OrderBy(s => (s.position - o.position).sqrMagnitude).FirstOrDefault();
                    building.owner = near != null && near.occupant == CastleOccupant.Bot ? Faction.Enemy : Faction.Player;
                    var store = go.GetComponent<ResourceStore>();
                    if (store) store.owner = building.owner;
                    building.Refresh();
                }
                var post = go.GetComponent<Outpost>();
                if (post) posts.Add(post);
                if (item.title == "WolfDen") dens.Add(o.position);
            }

            foreach (var s in starts) {
                var item = catalog.Find(s.assetId);
                if (s.occupant == CastleOccupant.Player) {
                    var keep = Instantiate(item.source, s.position, Quaternion.Euler(0, s.yaw, 0), world);
                    var store = keep.GetComponent<ResourceStore>();
                    store.title = map.title;
                    store.wood = st.wood;
                    store.stone = st.stone;
                    store.food = st.food;
                    session.keep = store;
                    if (fresh && st.troops) Troops(keep.transform, map);
                } else {
                    // a bot: an Ashen town round its hall, run by a BotBrain on the same scenario numbers
                    var hall = Instantiate(catalog.enemyCastle, s.position, Quaternion.Euler(0, s.yaw, 0), world);
                    var hallBuilding = hall.GetComponent<Building>();
                    var store = hall.AddComponent<ResourceStore>();
                    store.title = "Ashen town " + (s.castleSlot + 1); // saves find stores by title
                    store.owner = Faction.Enemy;
                    store.radius = 36;
                    store.dockingDistance = hallBuilding.footprint.y / 2 + 1.5f;
                    store.wood = st.wood;
                    store.stone = st.stone;
                    store.food = st.food;
                    var brain = hall.AddComponent<BotBrain>();
                    brain.firstAttack = st.raidStart;
                    brain.interval = st.raidInterval;
                    brain.attackSize = st.raidSize;
                    brain.growth = st.raidGrowth;
                    brain.maxWorkers = st.difficulty == 0 ? 6 : st.difficulty == 2 ? 12 : 9;
                    if (fresh) Garrison(hall.transform, st.guards, map);
                    halls.Add(hallBuilding);
                }
            }

            session.posts = posts.ToArray();
            session.den = dens.Count > 0 ? dens[0] : new Vector3(size.x - 4, 0, size.z - 4);
            if (fresh)
                foreach (var den in dens)
                    for (int i = 0; i < 4; i++)
                        WorldBuilder.SpawnUnit(UnitKind.Wolf, Faction.Wildlife, den + new Vector3(-4 + i * 2.5f, 0, -6), UnitCatalog.I.Find(UnitKind.Wolf, Faction.Wildlife).title);

            level.cameraHome = home;
            var rts = FindAnyObjectByType<RtsCamera>();
            if (rts) {
                rts.focus = home;
                rts.transform.position = home - rts.transform.forward * 85;
            }

            var story = GetComponent<Story>();
            bool war = halls.Count > 0;
            story.titleKey = map.title;
            story.hudTitleKey = map.title;
            story.chapterKey = "brief.custom.chapter";
            // the author's description is shown as is (Loc falls back to the text itself)
            story.briefingKey = !string.IsNullOrWhiteSpace(st.description) ? st.description : war ? "brief.custom" : "brief.custom.sandbox";
            story.goalKeys = war ? new[] { "brief.custom.goal.1", "brief.custom.goal.2", "brief.custom.goal.3" } : new[] { "brief.custom.goal.1" };
            story.voice = null;
            story.hostKey = "hud.host.camps";
            story.startKey = "n.cm.start";
            // the map's own objectives, or by default: raze every town (or build freely without bots)
            var runner = gameObject.AddComponent<MapScriptRunner>();
            runner.Init(map, halls);
            if (map.script.objectives.Length > 0) {
                story.beats = runner.Beats();
                story.goalKeys = story.beats.Take(4).Select(b => "obj." + b.key).ToArray();
            } else {
                string key = war ? Conquer : Sandbox;
                story.beats = new[] { new Story.Beat { key = key, goal = Story.Goal.Milestone, target = key } };
            }
        }

        // A bot's start: four workers at the hall and its guard (every third an archer) in a ring before it.
        static void Garrison(Transform hall, int guards, MapDocument map) {
            Vector3 Clamp(Vector3 p) => new Vector3(Mathf.Clamp(p.x, 2, map.size.x - 2), 0, Mathf.Clamp(p.z, 2, map.size.z - 2));
            var front = hall.position + hall.rotation * Vector3.back * 12;
            for (int i = 0; i < 4; i++)
                WorldBuilder.SpawnUnit(UnitKind.Worker, Faction.Enemy, Clamp(front + hall.rotation * Vector3.right * (-3 + i * 2)), UnitCatalog.I.Find(UnitKind.Worker, Faction.Enemy).title);
            for (int i = 0; i < guards; i++) {
                var kind = i % 3 == 2 ? UnitKind.Archer : UnitKind.Swordsman;
                var p = Clamp(hall.position + Quaternion.Euler(0, i * 360f / Mathf.Max(1, guards), 0) * Vector3.forward * 14);
                var u = WorldBuilder.SpawnUnit(kind, Faction.Enemy, p, UnitCatalog.I.Find(kind, Faction.Enemy).title);
                u.GetComponent<CombatAgent>().rally = Level.Ground(p);
            }
        }

        // The player's start: five workers before the keep, four swordsmen and two archers beside them.
        static void Troops(Transform keep, MapDocument map) {
            var front = keep.position + keep.rotation * Vector3.back * 13;
            var side = keep.rotation * Vector3.right;
            var back = keep.rotation * Vector3.back;
            void Spawn(UnitKind kind, Vector3 at) {
                var entry = UnitCatalog.I.Find(kind, Faction.Player);
                var p = at;
                p.x = Mathf.Clamp(p.x, 2, map.size.x - 2);
                p.z = Mathf.Clamp(p.z, 2, map.size.z - 2);
                WorldBuilder.SpawnUnit(kind, Faction.Player, p, entry.title);
            }
            for (int i = 0; i < 5; i++) Spawn(UnitKind.Worker, front + side * (-6 + i * 2) + back);
            for (int i = 0; i < 4; i++) Spawn(UnitKind.Swordsman, front + side * (6 + i % 2 * 2) + back * (-1 + i / 2 * 2));
            for (int i = 0; i < 2; i++) Spawn(UnitKind.Archer, front + side * 10 + back * (-1 + i * 2));
        }

        static Terrain BuildTerrain(MapDocument map, RuntimeMapCatalog catalog) {
            var size = map.size;
            var data = new TerrainData { heightmapResolution = map.heightResolution, alphamapResolution = map.alphaResolution, baseMapResolution = 1024 };
            data.size = size;
            data.terrainLayers = map.layerIds.Select(id => catalog.layers.First(l => l.name == id)).ToArray();
            var h = new float[map.heightResolution, map.heightResolution];
            Buffer.BlockCopy(map.heights, 0, h, 0, map.heights.Length * sizeof(float));
            data.SetHeights(0, 0, h);
            var a = new float[map.alphaResolution, map.alphaResolution, map.layerIds.Length];
            Buffer.BlockCopy(map.splats, 0, a, 0, map.splats.Length * sizeof(float));
            data.SetAlphamaps(0, 0, a);
            // trees are terrain trees: Forest makes each one fellable wood and NavGrid blocks their trunks
            var trees = map.objects.Select(o => (o, item: catalog.Find(o.assetId))).Where(x => x.item.tree && x.item.source).ToArray();
            var kinds = trees.Select(x => x.item.source).Distinct().ToList();
            data.treePrototypes = kinds.Select(p => new TreePrototype { prefab = p }).ToArray();
            data.SetTreeInstances(trees.Select(x => new TreeInstance {
                position = new Vector3(x.o.position.x / size.x, 0, x.o.position.z / size.z),
                prototypeIndex = kinds.IndexOf(x.item.source),
                widthScale = x.o.scale,
                heightScale = x.o.scale,
                rotation = x.o.yaw * Mathf.Deg2Rad,
                color = Color.white,
                lightmapColor = Color.white,
            }).ToArray(), true);
            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            var terrain = go.GetComponent<Terrain>();
            terrain.materialTemplate = catalog.terrainMaterial;
            terrain.heightmapPixelError = 3;
            terrain.basemapDistance = 400;
            terrain.treeDistance = 600;
            terrain.treeBillboardDistance = 400;
            terrain.drawInstanced = true;
            go.SetActive(false); // Forest must see its terrain when it wakes
            go.AddComponent<Forest>().terrain = terrain;
            go.SetActive(true);
            return terrain;
        }

    }
}
