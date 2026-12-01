using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace KingOrDeath.Mapping {
    public enum ObjectiveKind { Conquer, Build, Stock, Army, Population, Survive, Reach }
    public enum TriggerEvent { Start, Time, PlayerEnters, EnemyEnters, ObjectiveDone, TownsRazed }
    public enum ActionKind { Message, Spawn, Give, BotsAttack, Victory, Defeat }

    [Serializable] public sealed class MapRegion {
        public string id = Guid.NewGuid().ToString("N"), name = "";
        public float x, z, radius = 12;
        public Vector3 Centre => new Vector3(x, 0, z);
    }

    // A goal in the HUD list; all done in order is victory. target: building id (Build) or resource (Stock).
    [Serializable] public sealed class MapObjective {
        public ObjectiveKind kind;
        public string text = "", target = "house", region = "";
        public int count = 1;
    }

    [Serializable] public sealed class MapAction {
        public ActionKind kind;
        public string text = "", region = "";
        public UnitKind unit = UnitKind.Swordsman;
        public Faction faction = Faction.Enemy;
        public ResourceKind resource = ResourceKind.Wood;
        public int count = 1;
    }

    // When `when` happens (once per match), the actions run in order. number: objective (1-based) or towns razed.
    [Serializable] public sealed class MapTrigger {
        public string name = "";
        public TriggerEvent when;
        public float minutes = 1;
        public int number = 1;
        public string region = "";
        public MapAction[] actions = new MapAction[0];
    }

    // The map's script, World Editor style: named regions, the player's objectives and event triggers.
    [Serializable] public sealed class MapScript {
        public MapRegion[] regions = new MapRegion[0];
        public MapObjective[] objectives = new MapObjective[0];
        public MapTrigger[] triggers = new MapTrigger[0];

        public MapRegion Region(string id) => string.IsNullOrEmpty(id) ? null : Array.Find(regions, r => r.id == id);

        static string Cut(string s, int max) => (s ?? "").Length > max ? s.Substring(0, max) : s ?? "";
        static T Known<T>(T value, T fallback) where T : struct, Enum => Enum.IsDefined(typeof(T), value) ? value : fallback;
        static float Fin(float v, float fallback) => float.IsNaN(v) || float.IsInfinity(v) ? fallback : v;

        // Files are user data: cap the lists, keep values in range and drop references to missing regions.
        public void Clamp(Vector3 size) {
            regions = (regions ?? new MapRegion[0]).Where(r => r != null).Take(64).ToArray();
            var ids = new HashSet<string>();
            foreach (var r in regions) {
                if (string.IsNullOrEmpty(r.id) || !ids.Add(r.id)) {
                    r.id = Guid.NewGuid().ToString("N");
                    ids.Add(r.id);
                }
                r.name = Cut(r.name, 40);
                r.x = Mathf.Clamp(Fin(r.x, size.x / 2), 0, size.x);
                r.z = Mathf.Clamp(Fin(r.z, size.z / 2), 0, size.z);
                r.radius = Mathf.Clamp(Fin(r.radius, 12), 2, 200);
            }
            string Ref(string id) => id != null && ids.Contains(id) ? id : "";
            objectives = (objectives ?? new MapObjective[0]).Where(o => o != null).Take(16).ToArray();
            foreach (var o in objectives) {
                o.kind = Known(o.kind, ObjectiveKind.Conquer);
                o.text = Cut(o.text, 200);
                o.target = Cut(o.target, 40);
                o.region = Ref(o.region);
                o.count = Mathf.Clamp(o.count, 1, 100000);
            }
            triggers = (triggers ?? new MapTrigger[0]).Where(t => t != null).Take(64).ToArray();
            foreach (var t in triggers) {
                t.name = Cut(t.name, 60);
                t.when = Known(t.when, TriggerEvent.Start);
                t.minutes = Mathf.Clamp(Fin(t.minutes, 1), 0, 600);
                t.number = Mathf.Clamp(t.number, 1, 64);
                t.region = Ref(t.region);
                t.actions = (t.actions ?? new MapAction[0]).Where(a => a != null).Take(12).ToArray();
                foreach (var a in t.actions) {
                    a.kind = Known(a.kind, ActionKind.Message);
                    a.text = Cut(a.text, 300);
                    a.region = Ref(a.region);
                    a.unit = Known(a.unit, UnitKind.Swordsman);
                    a.faction = a.faction == Faction.Player || a.faction == Faction.Wildlife ? a.faction : Faction.Enemy;
                    a.resource = Known(a.resource, ResourceKind.Wood);
                    a.count = Mathf.Clamp(a.count, 1, a.kind == ActionKind.Spawn ? 30 : 10000);
                }
            }
        }
    }

    // Runs a map's script in a match: turns its objectives into Story beats (with their HUD text), marks the
    // milestones Story cannot see itself (survive, reach, towns razed) and fires each trigger once. Fired triggers
    // and met milestones are match milestones, so a save keeps them.
    public sealed class MapScriptRunner : MonoBehaviour {
        public const string Conquer = "cm_conquer";
        MapScript script;
        MapDocument map;
        List<Building> halls;
        float next;
        bool started;

        public static string ObjectiveKey(int i) => "cm_obj_" + i;
        static string TriggerKey(int i) => "cm_trg_" + i;
        static string MilestoneKey(int i) => "cm_ms_" + i;

        public void Init(MapDocument doc, List<Building> towns) {
            map = doc;
            script = doc.script;
            halls = towns;
        }

        // The HUD lines of the map's objectives (in the current language), registered before the HUD reads them.
        public Story.Beat[] Beats() {
            var beats = new List<Story.Beat>();
            for (int i = 0; i < script.objectives.Length; i++) {
                var o = script.objectives[i];
                string key = ObjectiveKey(i);
                var beat = new Story.Beat { key = key, count = o.count, target = o.target };
                switch (o.kind) {
                    case ObjectiveKind.Build: beat.goal = Story.Goal.Build; break;
                    case ObjectiveKind.Stock: beat.goal = Story.Goal.Stock; break;
                    case ObjectiveKind.Army: beat.goal = Story.Goal.Army; break;
                    case ObjectiveKind.Population: beat.goal = Story.Goal.Population; break;
                    case ObjectiveKind.Conquer:
                        beat.goal = Story.Goal.Milestone;
                        beat.target = Conquer;
                        break;
                    default: // survive, reach: this runner marks them
                        beat.goal = Story.Goal.Milestone;
                        beat.target = MilestoneKey(i);
                        break;
                }
                string text = string.IsNullOrWhiteSpace(o.text) ? Describe(o) : o.text;
                Loc.Add("obj." + key, text, text);
                string hint = Loc.T("cm.hint." + o.kind);
                Loc.Add("obj." + key + ".hint", hint, hint);
                beats.Add(beat);
            }
            return beats.ToArray();
        }

        string Describe(MapObjective o) {
            var region = script.Region(o.region);
            switch (o.kind) {
                case ObjectiveKind.Build: return Loc.F("cm.obj.Build", o.count, Loc.T("bld." + o.target, o.target));
                case ObjectiveKind.Stock: return Loc.F("cm.obj.Stock", o.count, Loc.T("res." + o.target, o.target));
                case ObjectiveKind.Survive: return Loc.F("cm.obj.Survive", o.count);
                case ObjectiveKind.Reach: return Loc.F("cm.obj.Reach", region != null ? region.name : "?");
                default: return Loc.F("cm.obj." + o.kind, o.count);
            }
        }

        static bool AnyIn(Faction f, MapRegion r) {
            if (r == null) return false;
            foreach (var u in Unit.All) {
                if (!u || u.faction != f || u.health <= 0) continue;
                float dx = u.transform.position.x - r.x, dz = u.transform.position.z - r.z;
                if (dx * dx + dz * dz <= r.radius * r.radius) return true;
            }
            return false;
        }

        int Razed() => halls.Count(h => !h || !h.Alive);

        void Update() {
            var g = GameSession.I;
            if (script == null || !g || g.outcome != Outcome.Playing || Time.time < next) return;
            next = Time.time + .5f;
            // every town razed (none placed counts as done) wins a Conquer objective
            if (!g.milestones.Contains(Conquer) && halls.TrueForAll(h => !h || !h.Alive)) g.Mark(Conquer);
            for (int i = 0; i < script.objectives.Length; i++) {
                var o = script.objectives[i];
                if (g.milestones.Contains(MilestoneKey(i))) continue;
                if (o.kind == ObjectiveKind.Survive && g.playTime >= o.count * 60 || o.kind == ObjectiveKind.Reach && AnyIn(Faction.Player, script.Region(o.region)))
                    g.Mark(MilestoneKey(i));
            }
            for (int i = 0; i < script.triggers.Length; i++) {
                var t = script.triggers[i];
                if (g.milestones.Contains(TriggerKey(i)) || !Happened(t, g)) continue;
                g.Mark(TriggerKey(i));
                foreach (var a in t.actions) Run(a, g);
                if (g.outcome != Outcome.Playing) return;
            }
            started = true;
        }

        bool Happened(MapTrigger t, GameSession g) {
            switch (t.when) {
                case TriggerEvent.Start: return !started;
                case TriggerEvent.Time: return g.playTime >= t.minutes * 60;
                case TriggerEvent.PlayerEnters: return AnyIn(Faction.Player, script.Region(t.region));
                case TriggerEvent.EnemyEnters: return AnyIn(Faction.Enemy, script.Region(t.region));
                case TriggerEvent.ObjectiveDone: return g.milestones.Contains(ObjectiveKey(t.number - 1));
                default: return halls.Count > 0 && Razed() >= Mathf.Min(t.number, halls.Count);
            }
        }

        void Run(MapAction a, GameSession g) {
            var region = script.Region(a.region);
            switch (a.kind) {
                case ActionKind.Message:
                    g.Notify(a.text, true, region != null ? Level.Ground(region.Centre) : (Vector3?)null);
                    g.Announce("ann.cm", a.text, "unit_store");
                    break;
                case ActionKind.Spawn: Spawn(a, region, g); break;
                case ActionKind.Give: {
                    var store = ResourceStore.Main(Faction.Player);
                    if (store) store.Add(a.resource, a.count);
                    g.Notify(Loc.F("cm.n.give", a.count, Loc.T("res." + a.resource)), false);
                    break;
                }
                case ActionKind.BotsAttack:
                    foreach (var b in BotBrain.All) b.AttackNow();
                    break;
                case ActionKind.Victory: g.End(Outcome.Victory); break;
                case ActionKind.Defeat: g.End(Outcome.Defeat); break;
            }
        }

        // Units in a ring at the region (or the map's centre). Ashen soldiers raid the player's keep at once.
        void Spawn(MapAction a, MapRegion region, GameSession g) {
            var entry = UnitCatalog.I ? UnitCatalog.I.Find(a.unit, a.faction) : null;
            if (entry == null || !entry.prefab) return;
            var centre = region != null ? region.Centre : new Vector3(map.size.x / 2, 0, map.size.z / 2);
            float ring = region != null ? Mathf.Min(region.radius * .6f, 2 + a.count * .5f) : 4;
            for (int i = 0; i < a.count; i++) {
                var p = centre + Quaternion.Euler(0, i * 360f / a.count, 0) * Vector3.forward * (a.count > 1 ? ring : 0);
                p.x = Mathf.Clamp(p.x, 2, map.size.x - 2);
                p.z = Mathf.Clamp(p.z, 2, map.size.z - 2);
                var u = WorldBuilder.SpawnUnit(a.unit, a.faction, p, entry.title);
                if (a.faction == Faction.Enemy && u.Soldier && g.keep)
                    u.Move(g.keep.transform.position + new Vector3((i % 4 - 1.5f) * 2, 0, i / 4 * 2), true);
            }
            if (a.faction == Faction.Enemy) g.Notify(Loc.F("n.wave", a.count), true, Level.Ground(centre));
        }
    }
}
