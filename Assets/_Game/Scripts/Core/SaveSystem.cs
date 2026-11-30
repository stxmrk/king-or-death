using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingOrDeath
{
    [Serializable]
    public class MatchStats
    {
        public int enemiesSlain,
            unitsLost,
            recruited,
            harvested,
            delivered,
            built,
            remainsCleared;
    }

    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public string scenario = "The First Frontier";
        public string scene; // empty in saves made before level scenes: the tutorial
        public string map; // id of the player's .kodmap a custom-map match was built from
        public string label;
        public long savedAtTicks;
        public float playTime;
        public Vector3 cameraFocus;
        public float cameraZoom,
            cameraYaw;
        public bool raidCalled,
            victory;
        public List<string> milestones = new List<string>();
        public MatchStats stats = new MatchStats();
        public List<StoreState> stores = new List<StoreState>();
        public List<PostState> posts = new List<PostState>();
        public List<UnitState> units = new List<UnitState>();
        public List<NodeState> nodes = new List<NodeState>();
        public List<Vector3> houses = new List<Vector3>();
        public List<CorpseState> corpses = new List<CorpseState>();
        public List<GroupState> groups = new List<GroupState>();
        public List<BuildingState> buildings = new List<BuildingState>();
        public List<Vector3> felled = new List<Vector3>();
        public List<CampState> camps = new List<CampState>();

        public DateTime SavedAt => new DateTime(savedAtTicks);
    }

    [Serializable]
    public class StoreState
    {
        public string title;
        public Faction owner;
        public int wood,
            stone,
            food;
    }

    [Serializable]
    public class PostState
    {
        public float progress;
        public Faction challenger;
    }

    // A building with a def: scene-placed ones are matched by position, others are rebuilt from their def.
    [Serializable]
    public class BuildingState
    {
        public string def;
        public Vector3 position;
        public float yaw,
            health,
            progress,
            trainTimer,
            produceTimer;
        public Faction owner;
        public List<UnitKind> queue = new List<UnitKind>();
    }

    [Serializable]
    public class CampState
    {
        public bool started;
        public int wavesSent,
            wavesBeaten;
        public float nextWave;
        public List<int> wave = new List<int>();
    }

    // Control group Ctrl+<slot>, as unit ids.
    [Serializable]
    public class GroupState
    {
        public int slot;
        public List<int> units = new List<int>();
    }

    [Serializable]
    public class UnitState
    {
        public int id; // 0 in saves made before ids existed
        public UnitKind kind;
        public Faction faction;
        public string title;
        public Vector3 position;
        public float yaw,
            health;
        public Vector3 rally;
        public bool escorting;
        // current orders: the walk, the fight (target is a unit id), the attack move and the Shift queue
        public bool moving;
        public Vector3 moveTo;
        public int target;
        public bool commanded,
            aggressive;
        public Vector3 goal;
        public List<Waypoint> waypoints = new List<Waypoint>();
        // worker
        public bool gathering;
        public Vector3 node;
        public int carried;
        public ResourceKind carriedKind;
        public int corpse; // remains id of a cleanup job
        public CorpseAction cleanup;
        // wagon
        public string source,
            destination;
        public ResourceKind resource;
        public int cargo;
        public bool paused,
            outbound;
    }

    [Serializable]
    public class NodeState
    {
        public Vector3 position;
        public ResourceKind resource;
        public int remaining;
        public bool salvage,
            tree; // a Forest stand-in for a painted tree
    }

    [Serializable]
    public class CorpseState
    {
        public int id;
        public UnitKind kind;
        public Faction faction;
        public Vector3 position;
        public float yaw,
            age;
        public RemainsState state;
    }

    // Match snapshots as JSON files in persistentDataPath/saves. Loading reloads the game scene and applies the
    // snapshot from GameSession.Start. Units and remains keep their ids, so targets, cleanup jobs, carried bodies,
    // the Shift queue and control groups come back as they were.
    public static class SaveSystem
    {
        public const string Auto = "autosave",
            Quick = "quicksave";
        public static SaveData Pending;

        // The player's map (.kodmap id) the custom-map scene builds its world from; set before loading that scene.
        public static string CustomMap;
        public const string CustomMapScene = "CustomMap";

        public static string Folder => Path.Combine(Application.persistentDataPath, "saves");

        public class Slot
        {
            public string id;
            public SaveData data;
        }

        public static List<Slot> List()
        {
            var slots = new List<Slot>();
            if (!Directory.Exists(Folder))
                return slots;
            foreach (var file in Directory.GetFiles(Folder, "*.json"))
            {
                try
                {
                    var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(file));
                    // a save of a map no longer in the game (the old flat tutorial) cannot be loaded
                    if (data != null && data.version == 1 && !string.IsNullOrEmpty(data.scene) && Application.CanStreamedLevelBeLoaded(data.scene))
                        slots.Add(new Slot { id = Path.GetFileNameWithoutExtension(file), data = data });
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Skipping unreadable save " + file + ": " + e.Message);
                }
            }
            return slots.OrderByDescending(s => s.data.savedAtTicks).ToList();
        }

        public static Slot Latest() => List().FirstOrDefault();

        public static string NewId() => "save_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");

        public static void Write(string id, SaveData data)
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, id + ".json"),
                temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(data));
            // write-then-swap so a crash mid-write never destroys the previous save
            if (File.Exists(path))
                File.Delete(path);
            File.Move(temp, path);
        }

        public static void Delete(string id)
        {
            foreach (var ext in new[] { ".json", ".png" })
            {
                string path = Path.Combine(Folder, id + ext);
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        public static void Save(string id, string label)
        {
            var data = Capture();
            data.label = label;
            Write(id, data);
            try
            {
                WriteThumbnail(id);
            }
            catch (Exception e)
            {
                // a save without a picture is still a good save
                Debug.LogWarning("Save thumbnail failed: " + e.Message);
            }
        }

        // 384 x 216 view from the game camera, rendered off-screen so no UI ends up in it.
        static void WriteThumbnail(string id)
        {
            var cam = UnityEngine.Camera.main;
            if (!cam)
                return;
            var rt = RenderTexture.GetTemporary(384, 216, 24);
            var previous = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = previous;
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(Folder, id + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }

        // Caller owns (and destroys) the texture; null when the save has no picture.
        public static Texture2D LoadThumbnail(string id)
        {
            string path = Path.Combine(Folder, id + ".png");
            if (!File.Exists(path))
                return null;
            var tex = new Texture2D(2, 2);
            return tex.LoadImage(File.ReadAllBytes(path)) ? tex : null;
        }

        public static void Load(SaveData data)
        {
            Pending = data;
            Time.timeScale = 1;
            if (!string.IsNullOrEmpty(data.map))
                CustomMap = data.map;
            SceneManager.LoadScene(string.IsNullOrEmpty(data.scene) ? MainMenu.GameScene : data.scene);
        }

        static Vector3 Flat(Vector3 p) => new Vector3(p.x, 0, p.z);

        public static SaveData Capture()
        {
            var g = GameSession.I;
            var data = new SaveData
            {
                savedAtTicks = DateTime.Now.Ticks,
                playTime = g.playTime,
                raidCalled = g.raidCalled,
                victory = g.outcome == Outcome.Victory,
                scene = SceneManager.GetActiveScene().name,
                map = SceneManager.GetActiveScene().name == CustomMapScene ? CustomMap : null,
                scenario = g.story ? g.story.titleKey : "The First Frontier",
                milestones = g.milestones.ToList(),
                stats = JsonUtility.FromJson<MatchStats>(JsonUtility.ToJson(g.stats)),
            };
            var cam = UnityEngine.Camera.main ? UnityEngine.Camera.main.GetComponent<RtsCamera>() : null;
            if (cam)
            {
                data.cameraFocus = cam.focus;
                data.cameraZoom = cam.zoom;
                data.cameraYaw = cam.yaw;
            }
            foreach (var s in Stores())
                data.stores.Add(new StoreState { title = s.title, owner = s.owner, wood = s.wood, stone = s.stone, food = s.food });
            foreach (var p in g.posts)
                data.posts.Add(new PostState { progress = p.progress, challenger = p.challenger });
            foreach (var u in Unit.All)
            {
                if (!u || u.health <= 0)
                    continue;
                var st = new UnitState
                {
                    kind = u.kind,
                    faction = u.faction,
                    title = u.title,
                    position = Flat(u.transform.position),
                    yaw = u.transform.eulerAngles.y,
                    health = u.health,
                    id = u.id,
                    moving = !u.Motor.Arrived || u.Motor.blocked,
                    moveTo = u.Motor.destination,
                    waypoints = new List<Waypoint>(u.waypoints),
                };
                var combat = u.GetComponent<CombatAgent>();
                if (combat)
                {
                    st.rally = combat.rally;
                    st.target = combat.target ? combat.target.id : 0;
                    st.commanded = combat.commanded;
                    st.aggressive = combat.aggressive;
                    st.goal = combat.goal;
                }
                var escort = u.GetComponent<EscortOrder>();
                st.escorting = escort && escort.wagon;
                var worker = u.GetComponent<WorkerAgent>();
                if (worker)
                {
                    st.gathering = worker.node;
                    st.node = worker.node ? worker.node.transform.position : Vector3.zero;
                    st.carried = worker.carried;
                    st.carriedKind = worker.cargo;
                    st.corpse = worker.corpse ? worker.corpse.id : 0;
                    st.cleanup = worker.cleanup;
                }
                var trade = u.GetComponent<TradeRoute>();
                if (trade)
                {
                    st.source = trade.source ? trade.source.title : null;
                    st.destination = trade.destination ? trade.destination.title : null;
                    st.resource = trade.resource;
                    st.carriedKind = trade.carriedResource;
                    st.cargo = trade.cargo;
                    st.paused = trade.paused;
                    st.outbound = trade.outbound;
                }
                data.units.Add(st);
            }
            foreach (var n in UnityEngine.Object.FindObjectsByType<ResourceNode>())
                data.nodes.Add(
                    new NodeState
                    {
                        position = n.transform.position,
                        resource = n.resource,
                        remaining = n.remaining,
                        salvage = n.name == "Salvage",
                        tree = n.tree,
                    }
                );
            foreach (var b in UnityEngine.Object.FindObjectsByType<Building>())
                if (b.name == BuildingPlacement.HouseName)
                    data.houses.Add(b.transform.position);
                else if (b.def)
                    data.buildings.Add(
                        new BuildingState
                        {
                            def = b.def.id,
                            position = b.transform.position,
                            yaw = b.transform.eulerAngles.y,
                            owner = b.owner,
                            health = b.health,
                            progress = b.progress,
                            trainTimer = b.trainTimer,
                            produceTimer = b.produceTimer,
                            queue = new List<UnitKind>(b.queue),
                        }
                    );
            if (Forest.I)
                data.felled.AddRange(Forest.I.felled);
            foreach (var camp in UnityEngine.Object.FindObjectsByType<WarCamp>())
                data.camps.Add(
                    new CampState
                    {
                        started = camp.started,
                        wavesSent = camp.wavesSent,
                        wavesBeaten = camp.wavesBeaten,
                        nextWave = camp.nextWave,
                        wave = camp.wave.Where(u => u).Select(u => u.id).ToList(),
                    }
                );
            foreach (var c in CorpseSystem.I.remains)
            {
                if (!c)
                    continue;
                // a carried body lies where its bearer stands; the bearer picks it up again on load
                data.corpses.Add(
                    new CorpseState
                    {
                        id = c.id,
                        kind = c.kind,
                        faction = c.faction,
                        position = Flat(c.transform.position),
                        yaw = c.transform.eulerAngles.y,
                        age = Time.time - c.diedAt,
                        state = c.state,
                    }
                );
            }
            var select = SelectionController.I;
            for (int slot = 0; select && slot < select.groups.Length; slot++)
                if (select.groups[slot] != null)
                {
                    var ids = select.groups[slot].Where(u => u).Select(u => u.id).ToList();
                    if (ids.Count > 0)
                        data.groups.Add(new GroupState { slot = slot, units = ids });
                }
            return data;
        }

        static ResourceStore[] Stores() => UnityEngine.Object.FindObjectsByType<ResourceStore>();

        // Replaces the freshly built scenario state with the snapshot. Called once from GameSession.Start.
        public static void Apply(SaveData data)
        {
            var g = GameSession.I;
            g.playTime = data.playTime;
            g.raidCalled = data.raidCalled;
            g.outcome = data.victory ? Outcome.Victory : Outcome.Playing; // a won match does not end again on load
            g.milestones = new HashSet<string>(data.milestones);
            g.stats = data.stats ?? new MatchStats();
            var cam = UnityEngine.Camera.main ? UnityEngine.Camera.main.GetComponent<RtsCamera>() : null;
            if (cam && data.cameraZoom > 0)
            {
                cam.focus = data.cameraFocus;
                cam.zoom = data.cameraZoom;
                cam.yaw = data.cameraYaw;
            }

            var stores = Stores();
            foreach (var st in data.stores)
            {
                var s = stores.FirstOrDefault(x => x.title == st.title);
                if (!s)
                    continue;
                s.owner = st.owner;
                s.wood = st.wood;
                s.stone = st.stone;
                s.food = st.food;
            }
            for (int i = 0; i < g.posts.Length && i < data.posts.Count; i++)
            {
                g.posts[i].progress = data.posts[i].progress;
                g.posts[i].challenger = data.posts[i].challenger;
                g.posts[i].ShowOwner();
            }

            if (Forest.I)
                foreach (var p in data.felled ?? new List<Vector3>())
                    Forest.I.Fell(Forest.I.Nearest(p, .5f, out var trunk) ? trunk : p);
            var nodes = UnityEngine.Object.FindObjectsByType<ResourceNode>().ToList();
            foreach (var n in data.nodes)
            {
                if (n.tree)
                {
                    var stand = Forest.I ? Forest.I.Stand(n.position, .5f) : null;
                    if (stand)
                        stand.remaining = n.remaining;
                    continue;
                }
                var match = nodes.FirstOrDefault(x => (x.transform.position - n.position).sqrMagnitude < .01f);
                if (!match && n.salvage)
                {
                    match = ModelFactory.Crate("Salvage", n.position).AddComponent<ResourceNode>();
                    match.resource = n.resource;
                }
                if (match)
                    match.remaining = n.remaining;
            }
            nodes = UnityEngine.Object.FindObjectsByType<ResourceNode>().ToList();

            foreach (var p in data.houses)
                BuildingPlacement.CreateHouse(p);
            ApplyBuildings(data.buildings ?? new List<BuildingState>());
            NavGrid.I.Rebuild();

            foreach (var c in CorpseSystem.I.remains)
                if (c)
                    UnityEngine.Object.Destroy(c.gameObject);
            CorpseSystem.I.remains.Clear();
            var remains = new Dictionary<int, Corpse>();
            foreach (var st in data.corpses)
            {
                var c = CorpseSystem.I.Create(st.kind, st.faction, st.position, st.yaw);
                c.Restore(st.id);
                c.diedAt = Time.time - st.age;
                remains[c.id] = c;
                // a carried body starts on the ground; its bearer lifts it below
                if (st.state != RemainsState.Exposed && st.state != RemainsState.Carried)
                    c.Apply(
                        st.state == RemainsState.Buried ? CorpseAction.Bury
                            : st.state == RemainsState.Burned ? CorpseAction.Burn
                            : CorpseAction.Hide,
                        false
                    );
            }

            foreach (var u in Unit.All.ToArray())
            {
                u.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(u.gameObject);
            }
            var select = SelectionController.I;
            select.Clear();
            Unit wagon = null;
            var escorts = new List<EscortOrder>();
            var spawned = new List<(Unit unit, UnitState state)>();
            foreach (var st in data.units)
            {
                var u = WorldBuilder.SpawnUnit(st.kind, st.faction, st.position, st.title);
                u.Restore(st.id);
                u.transform.rotation = Quaternion.Euler(0, st.yaw, 0);
                u.health = Mathf.Min(st.health, u.maxHealth);
                spawned.Add((u, st));
                var combat = u.GetComponent<CombatAgent>();
                if (combat)
                    combat.rally = st.rally;
                if (st.escorting)
                    escorts.Add(u.GetComponent<EscortOrder>());
                if (u.GetComponent<TradeRoute>())
                    wagon = u;
            }
            // second pass: an order may point at a unit spawned after its owner
            foreach (var (u, st) in spawned)
            {
                bool job = false;
                var worker = u.GetComponent<WorkerAgent>();
                if (worker)
                {
                    worker.carried = st.carried;
                    worker.cargo = st.carriedKind;
                    remains.TryGetValue(st.corpse, out var body);
                    var node = st.gathering
                        ? nodes.FirstOrDefault(x => (x.transform.position - st.node).sqrMagnitude < .01f)
                        : null;
                    if (body && !body.claimed)
                    {
                        job = true;
                        worker.Clean(body, st.cleanup);
                        if (st.cleanup == CorpseAction.Carry && data.corpses.Exists(c => c.id == st.corpse && c.state == RemainsState.Carried))
                        {
                            body.Apply(CorpseAction.Carry);
                            job = false; // the bearer walks on to wherever it was taking the body
                        }
                    }
                    else if (node)
                    {
                        job = true;
                        worker.Gather(node);
                    }
                }
                var trade = u.GetComponent<TradeRoute>();
                if (trade)
                {
                    job = true;
                    trade.source = stores.FirstOrDefault(x => x.title == st.source);
                    trade.destination = stores.FirstOrDefault(x => x.title == st.destination);
                    trade.resource = st.resource;
                    trade.carriedResource = st.carriedKind;
                    trade.cargo = st.cargo;
                    trade.outbound = st.outbound;
                    trade.paused = st.paused || !trade.source || !trade.destination;
                    if (!trade.paused)
                        u.Motor.Go(trade.outbound ? trade.destination.Dock : trade.source.Dock);
                }
                var combat = u.GetComponent<CombatAgent>();
                if (combat)
                {
                    combat.target = Unit.Find(st.target);
                    combat.commanded = combat.target && st.commanded;
                    combat.aggressive = st.aggressive;
                    combat.goal = st.goal;
                }
                if (!job && st.moving)
                    u.Motor.Go(st.moveTo);
                if (st.waypoints != null)
                    u.waypoints.AddRange(st.waypoints);
            }
            foreach (var e in escorts)
                if (e)
                    e.wagon = wagon;

            for (int slot = 0; slot < select.groups.Length; slot++)
                select.groups[slot] = null;
            foreach (var group in data.groups ?? new List<GroupState>())
            {
                var members = group.units.Select(Unit.Find).Where(u => u).ToList();
                if (group.slot > 0 && group.slot < select.groups.Length && members.Count > 0)
                    select.groups[group.slot] = members;
            }
            select.groupsVersion++;

            var camps = UnityEngine.Object.FindObjectsByType<WarCamp>();
            for (int i = 0; i < camps.Length && data.camps != null && i < data.camps.Count; i++)
            {
                var st = data.camps[i];
                camps[i].started = st.started;
                camps[i].wavesSent = st.wavesSent;
                camps[i].wavesBeaten = st.wavesBeaten;
                camps[i].nextWave = st.nextWave;
                camps[i].wave.Clear();
                camps[i].wave.AddRange(st.wave.Select(Unit.Find).Where(u => u));
            }
        }

        // Scene buildings take their saved state by position; the rest are founded again from their def; a scene
        // building missing from the save was razed.
        static void ApplyBuildings(List<BuildingState> saved)
        {
            if (saved.Count == 0 && !UnityEngine.Object.FindObjectsByType<Building>().Any(b => b.def))
                return;
            var defs = new Dictionary<string, BuildingDef>();
            foreach (var d in Level.I ? Level.I.buildings : new BuildingDef[0])
                if (d)
                    defs[d.id] = d;
            var scene = UnityEngine.Object.FindObjectsByType<Building>().Where(b => b.def).ToList();
            foreach (var b in scene)
                defs[b.def.id] = b.def;
            foreach (var st in saved)
            {
                var b = scene.FirstOrDefault(x => x.def.id == st.def && (x.transform.position - st.position).sqrMagnitude < .25f);
                if (b)
                    scene.Remove(b);
                else if (defs.TryGetValue(st.def, out var def))
                {
                    b = BuildingPlacement.Found(def, st.position, st.owner);
                    b.transform.rotation = Quaternion.Euler(0, st.yaw, 0);
                }
                else
                    continue;
                b.owner = st.owner;
                b.progress = st.progress;
                b.health = st.health;
                b.trainTimer = st.trainTimer;
                b.produceTimer = st.produceTimer;
                b.queue.Clear();
                b.queue.AddRange(st.queue);
                b.Refresh();
            }
            foreach (var b in scene)
                b.Raze(false);
        }
    }
}
