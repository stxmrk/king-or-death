using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath
{
    // An Ashen town run by the computer, on its hall (which carries the town's ResourceStore). Every couple of
    // seconds it puts idle workers on wood, stone and food, lays the next building of its plan when it can pay,
    // trains workers at the hall and soldiers at its barracks, defends its ground, and once the army is big enough
    // (and the first attack is due) marches it at the player's keep. Units belong to the brain whose hall is nearest.
    // shortcut: every bot is Faction.Enemy, so bots share one treasury and housing; give each its own faction
    // when bots should fight each other or keep separate stocks.
    [RequireComponent(typeof(Building))]
    public class BotBrain : MonoBehaviour
    {
        public static readonly List<BotBrain> All = new List<BotBrain>();

        [Tooltip("Match time of the first attack, s; 0: never attacks, only defends.")]
        public float firstAttack = 240;
        public float interval = 150;

        [Tooltip("Soldiers at home needed for the first attack; each later one needs `growth` more.")]
        public int attackSize = 4,
            growth = 2,
            maxWorkers = 9;
        public int attacks;
        public float nextAttack;

        // Build order; a step is done when the town has as many of that building as the plan lists so far.
        static readonly string[] Plan = { "house", "farm", "barracks", "house", "farm", "tower", "house", "barracks", "farm", "house", "tower", "house", "farm" };
        const float Home = 40,
            Think = 1.5f;

        bool forced;
        Building hall,
            site;
        ResourceStore store;
        float next;

        void OnEnable() => All.Add(this);

        void OnDisable() => All.Remove(this);

        void Start()
        {
            hall = GetComponent<Building>();
            store = GetComponent<ResourceStore>();
            var g = GameSession.I;
            // a loaded match gives the player a breather instead of an instant attack
            nextAttack = Mathf.Max(firstAttack, g.Loaded ? g.playTime + interval / 2 : 0);
            next = Time.time + Random.Range(0, Think);
        }

        // The brain a unit at p answers to: the nearest standing hall.
        public static BotBrain Owner(Vector3 p)
        {
            BotBrain best = null;
            float near = float.MaxValue;
            foreach (var b in All)
            {
                if (!b.hall || !b.hall.Alive)
                    continue;
                float d = (b.transform.position - p).sqrMagnitude;
                if (d < near)
                {
                    near = d;
                    best = b;
                }
            }
            return best;
        }

        void Update()
        {
            var g = GameSession.I;
            if (!hall || !hall.Alive || !store)
            {
                enabled = false; // razed: its people fight on without orders
                return;
            }
            if (Time.time < next || g.outcome != Outcome.Playing)
                return;
            next = Time.time + Think;
            var workers = new List<WorkerAgent>();
            var army = new List<Unit>();
            Unit intruder = null;
            float closest = Home * Home;
            foreach (var u in Unit.All)
            {
                if (!u)
                    continue;
                if (u.faction == Faction.Player)
                {
                    float d = (u.transform.position - transform.position).sqrMagnitude;
                    if (d < closest)
                    {
                        closest = d;
                        intruder = u;
                    }
                    continue;
                }
                if (u.faction != Faction.Enemy || Owner(u.transform.position) != this)
                    continue;
                var w = u.GetComponent<WorkerAgent>();
                if (w)
                    workers.Add(w);
                else if (u.Soldier && (u.transform.position - transform.position).sqrMagnitude < Home * Home)
                    army.Add(u);
            }
            Defend(army, intruder);
            var step = NextStep();
            Construct(step, workers);
            Gather(workers);
            Train(workers.Count, step);
            Attack(army, intruder);
        }

        static bool Idle(WorkerAgent w) => !w.node && !w.building && !w.corpse && w.carried == 0;

        // Home soldiers answer anyone of the player's who comes near the hall.
        void Defend(List<Unit> army, Unit intruder)
        {
            if (!intruder)
                return;
            foreach (var u in army)
            {
                var fighter = u.GetComponent<CombatAgent>();
                if (fighter && !fighter.target)
                    fighter.Attack(intruder);
            }
        }

        // Idle workers go where the town is short: about 40% food, 40% wood, 20% stone, less of what is piling up.
        void Gather(List<WorkerAgent> workers)
        {
            var on = new Dictionary<ResourceKind, int> { [ResourceKind.Wood] = 0, [ResourceKind.Stone] = 0, [ResourceKind.Food] = 0 };
            foreach (var w in workers)
                if (w.node)
                    on[w.node.resource]++;
            foreach (var w in workers)
            {
                if (!Idle(w))
                    continue;
                int n = workers.Count;
                float food = store.Amount(ResourceKind.Food) > 400 ? .1f : .4f,
                    stone = store.Amount(ResourceKind.Stone) > 300 ? .1f : .2f;
                var order = new List<(ResourceKind kind, float lack)>
                {
                    (ResourceKind.Food, n * food - on[ResourceKind.Food]),
                    (ResourceKind.Wood, n * (1 - food - stone) - on[ResourceKind.Wood]),
                    (ResourceKind.Stone, n * stone - on[ResourceKind.Stone]),
                };
                order.Sort((a, b) => b.lack.CompareTo(a.lack));
                foreach (var (kind, _) in order)
                {
                    // spread the woodcutters over the nearby forest instead of one tree
                    var spread = kind == ResourceKind.Wood ? Random.insideUnitCircle * 18 : Vector2.zero;
                    var from = transform.position + new Vector3(spread.x, 0, spread.y);
                    var node = ResourceNode.Near(from, kind, 85);
                    if (!node)
                        continue;
                    w.Gather(node);
                    on[kind]++;
                    break;
                }
            }
        }

        BuildingDef Def(string id)
        {
            if (Level.I == null || Level.I.buildings == null)
                return null;
            foreach (var d in Level.I.buildings)
                if (d && d.id == id)
                    return d;
            return null;
        }

        int Count(string id)
        {
            int n = 0;
            foreach (var b in Building.All)
                if (b && b.def && b.def.id == id && b.owner == Faction.Enemy && b.Alive && (b.transform.position - transform.position).sqrMagnitude < 60 * 60)
                    n++;
            return n;
        }

        // The first building of the plan the town lacks; a house first when the town is out of room.
        BuildingDef NextStep()
        {
            if (Building.Population(Faction.Enemy) >= Building.Housing(Faction.Enemy) - 1)
                return Def("house");
            var wanted = new Dictionary<string, int>();
            foreach (var id in Plan)
            {
                wanted[id] = wanted.TryGetValue(id, out var k) ? k + 1 : 1;
                if (Count(id) < wanted[id])
                    return Def(id);
            }
            return null;
        }

        void Construct(BuildingDef step, List<WorkerAgent> workers)
        {
            if (site && site.Alive && !site.Finished)
            {
                // two hands on the site at all times
                int on = 0;
                foreach (var w in workers)
                    on += w.building == site ? 1 : 0;
                foreach (var w in Nearest(workers, site.transform.position))
                {
                    if (on >= 2)
                        break;
                    if (w.building)
                        continue;
                    w.Build(site);
                    on++;
                }
                return;
            }
            site = null;
            if (!step || workers.Count == 0 || store.Amount(ResourceKind.Wood) < step.wood || store.Amount(ResourceKind.Stone) < step.stone || store.Amount(ResourceKind.Food) < step.food)
                return;
            if (!Spot(step, out var p, out var pay))
                return;
            if (!pay.Spend(step.wood, step.stone, step.food))
                return;
            site = BuildingPlacement.Found(step, p, Faction.Enemy);
            int sent = 0;
            foreach (var w in Nearest(workers, p))
            {
                w.Build(site);
                if (++sent == 2)
                    break;
            }
        }

        List<WorkerAgent> Nearest(List<WorkerAgent> workers, Vector3 p)
        {
            var list = new List<WorkerAgent>(workers);
            list.Sort((a, b) => (a.transform.position - p).sqrMagnitude.CompareTo((b.transform.position - p).sqrMagnitude));
            return list;
        }

        // A free spot on rings round the hall, on the 2 m build grid; a few dozen tries per think.
        bool Spot(BuildingDef def, out Vector3 p, out ResourceStore pay)
        {
            float turn = Random.Range(0, 360f);
            for (float r = 14; r <= 34; r += 4)
                for (int a = 0; a < 8; a++)
                {
                    var dir = Quaternion.Euler(0, turn + a * 45 + r * 7, 0) * Vector3.forward;
                    p = transform.position + dir * (r + Mathf.Max(def.footprint.x, def.footprint.y) / 2);
                    p.x = Mathf.Round(p.x / 2) * 2;
                    p.z = Mathf.Round(p.z / 2) * 2;
                    p = Level.Ground(p);
                    if (TerritorySystem.Valid(p, def, out pay, out _, Faction.Enemy))
                        return true;
                }
            p = default;
            pay = null;
            return false;
        }

        // Workers at the hall up to the cap; soldiers at every barracks, while the next building stays affordable.
        void Train(int workers, BuildingDef step)
        {
            if (workers < maxWorkers && hall.queue.Count == 0)
                hall.Train(UnitKind.Worker);
            foreach (var b in Building.All)
            {
                if (!b || !b.def || b.def.id != "barracks" || b.owner != Faction.Enemy || !b.Finished || b.queue.Count >= 2)
                    continue;
                if (Owner(b.transform.position) != this)
                    continue;
                var kind = Random.value < .33f ? UnitKind.Archer : UnitKind.Swordsman;
                var cost = UnitCatalog.I.Find(kind, Faction.Enemy);
                if (cost == null)
                    continue;
                bool spare = !step || store.Amount(ResourceKind.Wood) - cost.wood >= step.wood && store.Amount(ResourceKind.Stone) - cost.stone >= step.stone;
                if (spare)
                    b.Train(kind);
            }
        }

        // A map trigger: the whole home army marches at the next think, whatever the timer or its size.
        public void AttackNow() => forced = true;

        void Attack(List<Unit> army, Unit intruder)
        {
            var g = GameSession.I;
            int need = Mathf.Min(14, attackSize + growth * attacks);
            if (forced && army.Count > 0)
            {
                forced = false;
                need = army.Count;
            }
            else if (firstAttack <= 0 || intruder || g.playTime < nextAttack || army.Count < need)
                return;
            Vector3 target;
            if (g.keep)
                target = g.keep.transform.position;
            else
            {
                var b = Nearest(Faction.Player);
                if (!b)
                    return;
                target = b.transform.position;
            }
            // the scenario's size marches; the rest keep guarding the hall
            for (int i = 0; i < need; i++)
                army[i].Move(target + new Vector3((i % 4 - 1.5f) * 2, 0, (i / 4) * 2), true);
            attacks++;
            nextAttack = g.playTime + interval;
            g.Notify(Loc.F("n.wave", need), true, transform.position);
            g.Announce("ann.raid", Loc.T("ann.wave.sub"), "unit_ashen");
        }

        Building Nearest(Faction f)
        {
            Building best = null;
            float near = float.MaxValue;
            foreach (var b in Building.All)
            {
                if (!b || !b.def || b.owner != f || !b.Alive)
                    continue;
                float d = (b.transform.position - transform.position).sqrMagnitude;
                if (d < near)
                {
                    near = d;
                    best = b;
                }
            }
            return best;
        }
    }
}
