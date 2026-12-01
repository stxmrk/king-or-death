using System;
using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath
{
    // Anything with a footprint that blocks paths and placement. With a def it is a real building: it is built by
    // workers, has health, gives housing, income, training or arrows, and can be destroyed.
    // The model is the child named "Model"; it rises out of the ground while under construction.
    public class Building : MonoBehaviour
    {
        public static readonly List<Building> All = new List<Building>();

        public Vector2 footprint = new Vector2(5, 5);
        public string title = "Storehouse";
        public BuildingDef def;
        public Faction owner = Faction.Player;
        public float health;

        [Range(0, 1)]
        [Tooltip("Construction; buildings placed in the scene start finished.")]
        public float progress = 1;

        [NonSerialized]
        public readonly List<UnitKind> queue = new List<UnitKind>();

        [NonSerialized]
        public float trainTimer,
            produceTimer;
        float nextShot;
        bool tinted;
        Transform model;
        Vector3 modelScale;

        public static event Action<Building, float> Damaged;

        public bool Finished => progress >= 1;
        public float MaxHealth => def ? def.health : 1;
        public bool Alive => health > 0;

        // Height of the finished model above the ground, for bars and arrows.
        [NonSerialized]
        public float top;

        // Half the longer side: how far from the centre an attacker or builder stands.
        public float Reach => Mathf.Max(footprint.x, footprint.y) / 2;

        void Awake()
        {
            model = transform.Find("Model");
            top = Mathf.Max(footprint.x, footprint.y) * .8f;
            if (model)
            {
                modelScale = model.localScale;
                var renderers = model.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0)
                {
                    var bounds = renderers[0].bounds;
                    foreach (var r in renderers)
                        bounds.Encapsulate(r.bounds);
                    top = bounds.max.y - transform.position.y;
                }
            }
            if (def && health <= 0)
                health = def.health * (Finished ? 1 : .1f);
            Show();
        }

        void OnEnable() => All.Add(this);

        void OnDisable() => All.Remove(this);

        // Point on the building's edge facing p: where builders and attackers stand.
        public Vector3 Edge(Vector3 p)
        {
            var d = p - transform.position;
            d.y = 0;
            return Level.Ground(transform.position + (d.sqrMagnitude > .01f ? d.normalized : Vector3.back) * (Reach + 1));
        }

        // Where trained units step out: in front of the door (the -Z side faces the camera).
        public Vector3 Exit => Level.Ground(transform.position + transform.rotation * Vector3.back * (footprint.y / 2 + 2));

        // Turns the model, not the footprint: walls and gates stay square on the grid whichever way they run.
        public void Face(float yaw)
        {
            var m = transform.Find("Model");
            if (m)
                m.localRotation = Quaternion.Euler(0, yaw, 0);
        }

        // Re-applies progress and store state after a load changed them.
        public void Refresh() => Show();

        void Show()
        {
            if (model)
                model.localScale = new Vector3(modelScale.x, modelScale.y * Mathf.Lerp(.08f, 1, progress), modelScale.z);
            var store = GetComponent<ResourceStore>();
            if (store)
                store.enabled = Finished;
            // a bot's town is built from the Crown kit: an ash-red cast tells it apart
            if (!tinted && model && owner == Faction.Enemy && def && !def.id.StartsWith("ashen"))
            {
                tinted = true;
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", new Color(1, .5f, .42f));
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                    r.SetPropertyBlock(block);
            }
        }

        // A fresh foundation: barely out of the ground, a tenth of its health.
        public void StartConstruction()
        {
            progress = .02f;
            health = def ? def.health * .1f : 1;
            Show();
        }

        // A worker's hammer: dt seconds of work. Several builders add up.
        public void Build(float dt)
        {
            if (Finished || !def || !Alive)
                return;
            float before = progress;
            progress = Mathf.Min(1, progress + dt / Mathf.Max(.1f, def.buildSeconds));
            // the site starts at 2% and a tenth of its health: the other nine tenths come over the remaining 98%
            health = Mathf.Min(def.health, health + def.health * .9f * (progress - before) / .98f);
            if (Finished && health > def.health - 1)
                health = def.health; // float dust would keep a bar over a sound building
            Show();
            if (!Finished)
                return;
            if (def.territory > 0 || def.housing > 0 || def.gate)
                NavGrid.I.Rebuild();
            if (owner != Faction.Player)
                return; // a bot's town grows quietly
            var g = GameSession.I;
            UiAudio.Play("sting_build");
            g.stats.built++;
            g.Mark("build");
            g.Notify(Loc.F("n.bld.done", Loc.T("bld." + def.id)), false, transform.position);
        }

        public void Damage(float value)
        {
            if (!Alive)
                return;
            Damaged?.Invoke(this, value);
            health -= value;
            if (health <= 0)
                Raze(true);
        }

        // Leaves rubble that no longer blocks or serves.
        public void Raze(bool notify)
        {
            health = 0;
            var g = GameSession.I;
            if (notify && owner == Faction.Player)
                g.Notify(Loc.F("n.bld.lost", Loc.T("bld." + (def ? def.id : "house"))), true, transform.position);
            else if (notify)
                g.Notify(Loc.F("n.bld.razed", Loc.T("bld." + (def ? def.id : "house"))), false, transform.position);
            // rubble: a low dark heap that no longer blocks or serves
            if (model)
            {
                model.localScale = new Vector3(modelScale.x * 1.05f, modelScale.y * .18f, modelScale.z * 1.05f);
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                {
                    r.SetPropertyBlock(null); // the ash tint would hide the rubble colour
                    r.material.color = new Color(.25f, .23f, .22f);
                }
            }
            var store = GetComponent<ResourceStore>();
            if (store)
                Destroy(store);
            queue.Clear();
            enabled = false;
            Destroy(this);
            NavGrid.I.Rebuild();
        }

        // Population room of a faction; no limit on maps without housing (the tutorial).
        public static int Housing(Faction f)
        {
            if (!Level.I)
                return int.MaxValue;
            int room = 0;
            foreach (var b in All)
                if (b.owner == f && b.Finished && b.def)
                    room += b.def.housing;
            return room;
        }

        // Units of a faction that take room (not wagons or wildlife) plus those still in training.
        public static int Population(Faction f)
        {
            int n = 0;
            foreach (var u in Unit.All)
                if (u && u.faction == f && u.kind != UnitKind.Wagon && u.kind != UnitKind.Wolf)
                    n++;
            foreach (var b in All)
                if (b.owner == f)
                    n += b.queue.Count;
            return n;
        }

        // Starts training if the town can pay and has room; the reason key otherwise.
        public string Train(UnitKind kind)
        {
            var entry = UnitCatalog.I ? UnitCatalog.I.Find(kind, owner) : null;
            var store = ResourceStore.Main(owner);
            if (!Finished || entry == null || !store)
                return "hud.n.train.no";
            if (queue.Count >= 5)
                return "hud.n.train.full";
            if (Population(owner) >= Housing(owner))
                return "hud.n.train.room";
            if (!store.Spend(entry.wood, entry.stone, entry.food))
                return "hud.n.train.cost";
            queue.Add(kind);
            return null;
        }

        void Update()
        {
            if (!def || !Finished || !Alive)
                return;
            float dt = Time.deltaTime;
            if (queue.Count > 0)
            {
                var entry = UnitCatalog.I ? UnitCatalog.I.Find(queue[0], owner) : null;
                trainTimer += dt;
                if (entry == null || trainTimer >= entry.seconds)
                {
                    trainTimer = 0;
                    var kind = queue[0];
                    queue.RemoveAt(0);
                    if (entry != null)
                    {
                        var u = WorldBuilder.SpawnUnit(kind, owner, Exit, entry.title);
                        u.Move(Exit + transform.rotation * Vector3.back * 3 + new Vector3(UnityEngine.Random.Range(-2f, 2f), 0, 0));
                        if (owner == Faction.Player)
                        {
                            GameSession.I.stats.recruited++;
                            GameSession.I.Notify(Loc.F("n.trained", Loc.Name(entry.title)), false, Exit);
                        }
                    }
                }
            }
            if (def.produceAmount > 0)
            {
                produceTimer += dt;
                if (produceTimer >= def.produceSeconds)
                {
                    produceTimer = 0;
                    var store = ResourceStore.Main(owner);
                    if (store)
                    {
                        store.Add(def.produces, def.produceAmount);
                        if (owner == Faction.Player)
                            GameSession.I.stats.harvested += def.produceAmount;
                    }
                }
            }
            if (def.Shoots && Time.time >= nextShot)
            {
                nextShot = Time.time + .4f;
                Unit best = null;
                float near = def.range;
                foreach (var u in Unit.All)
                {
                    if (!u || u.faction == owner || u.faction == Faction.Neutral || owner == Faction.Neutral)
                        continue;
                    float d = Vector3.Distance(u.transform.position, transform.position);
                    if (d < near)
                    {
                        near = d;
                        best = u;
                    }
                }
                if (best)
                {
                    nextShot = Time.time + def.interval;
                    Projectile.Shoot(transform.position + Vector3.up * top * .85f, best, null, def.damage);
                }
            }
        }
    }
}
