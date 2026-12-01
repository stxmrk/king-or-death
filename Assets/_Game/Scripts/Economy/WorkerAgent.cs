using UnityEngine;

namespace KingOrDeath
{
    public class WorkerAgent : MonoBehaviour
    {
        public ResourceNode node;
        public ResourceStore store;
        public int carried;
        public ResourceKind cargo;
        public Corpse corpse;
        public CorpseAction cleanup = CorpseAction.Bury;
        public string state = "ws.Idle"; // Loc key: {0} carried, {1} cargo, {2} node resource
        public Building building; // construction job
        Unit unit;
        float timer;
        bool delivering;

        // Last source, so a worker whose tree fell or deposit ran dry moves to the next one nearby.
        Vector3 spot;
        ResourceKind kind;
        bool hadNode;

        void Awake()
        {
            unit = GetComponent<Unit>();
        }

        public void Cancel()
        {
            DropBody();
            if (corpse)
                corpse.claimed = false;
            corpse = null;
            node = null;
            building = null;
            hadNode = false;
            state = "ws.Idle";
            timer = 0;
        }

        public void Build(Building b)
        {
            Cancel();
            building = b;
            state = "ws.Build";
            unit.Motor.Go(b.Edge(transform.position));
        }

        // An unfinished building of ours near p, for a builder whose site is done.
        Building NearestSite(Vector3 p, float radius)
        {
            Building best = null;
            foreach (var b in Building.All)
                if (b && b.def && b.owner == unit.faction && !b.Finished && b.Alive)
                {
                    float d = Vector3.Distance(b.transform.position, p);
                    if (d < radius)
                    {
                        radius = d;
                        best = b;
                    }
                }
            return best;
        }

        void BuildStep()
        {
            if (!building.Alive || building.Finished)
            {
                var next = NearestSite(transform.position, 25);
                building = null;
                state = "ws.Idle";
                if (next)
                    Build(next);
                return;
            }
            var flat = transform.position - building.transform.position;
            flat.y = 0;
            if (flat.magnitude <= building.Reach + 3)
            {
                state = "ws.Building";
                building.Build(Time.deltaTime);
            }
            else if (unit.Motor.Arrived && !unit.Motor.blocked)
                unit.Motor.Go(building.Edge(transform.position));
        }

        public void Gather(ResourceNode n)
        {
            Cancel();
            node = n;
            hadNode = true;
            delivering = carried > 0;
            store = ResourceStore.NearestOwned(n.transform.position, unit.faction, delivering ? cargo : n.resource);
            state = "ws.ToResource";
            unit.Motor.Go(delivering && store ? store.Dock : n.transform.position);
        }

        public void Clean(Corpse c, CorpseAction action)
        {
            if (c.claimed)
                return;
            Cancel();
            corpse = c;
            c.claimed = true;
            cleanup = action;
            state = "ws." + action;
            unit.Motor.Go(c.transform.position);
        }

        void Update()
        {
            if (corpse)
            {
                if (cleanup == CorpseAction.Carry && corpse.state == RemainsState.Carried)
                {
                    corpse.Hold(transform);
                    return;
                }
                if (Vector3.Distance(transform.position, corpse.transform.position) < 3)
                {
                    timer += Time.deltaTime;
                    if (timer >= GameSession.I.config.cleanupSeconds)
                    {
                        corpse.Apply(cleanup);
                        if (cleanup != CorpseAction.Carry)
                            corpse = null;
                        timer = 0;
                        GameSession.I.Mark("cleanup");
                        if (cleanup != CorpseAction.Carry)
                            GameSession.I.stats.remainsCleared++;
                    }
                }
                return;
            }
            if (building)
            {
                BuildStep();
                return;
            }
            if (!node)
            {
                if (hadNode)
                {
                    hadNode = false;
                    var next = ResourceNode.Near(spot, kind, 20);
                    if (next)
                    {
                        Gather(next);
                        return;
                    }
                    state = "ws.Exhausted";
                }
                if (carried > 0)
                    DeliverLeftovers();
                return;
            }
            spot = node.transform.position;
            kind = node.resource;
            var want = delivering ? cargo : node.resource;
            if (!store || store.owner != unit.faction || !store.isActiveAndEnabled || !store.Accepts(want))
            {
                store = ResourceStore.NearestOwned(transform.position, unit.faction, want);
                if (!store)
                {
                    state = "ws.NoStore";
                    return;
                }
                delivering = carried > 0;
                unit.Motor.Go(delivering ? store.Dock : node.transform.position);
            }
            if (delivering)
            {
                state = "ws.Delivering";
                if (Vector3.Distance(transform.position, store.Dock) < 3)
                {
                    store.Add(cargo, carried);
                    if (unit.faction == Faction.Player)
                    {
                        GameSession.I.stats.harvested += carried;
                        GameSession.I.Mark("harvest");
                    }
                    carried = 0;
                    delivering = false;
                    unit.Motor.Go(node.transform.position);
                }
            }
            else if (Reached(node))
            {
                state = "ws.Gathering";
                timer += Time.deltaTime;
                if (timer >= GameSession.I.config.harvestSeconds)
                {
                    timer = 0;
                    cargo = node.resource;
                    carried = node.Harvest(GameSession.I.config.workerCapacity);
                    if (carried == 0)
                    {
                        var next = ResourceNode.Near(spot, kind, 14, node);
                        Cancel();
                        if (next)
                            Gather(next);
                        else
                            state = "ws.Exhausted";
                        return;
                    }
                    delivering = true;
                    store = ResourceStore.NearestOwned(transform.position, unit.faction, cargo);
                    if (store)
                        unit.Motor.Go(store.Dock);
                }
            }
        }

        // The source is gone and nothing else is near: the load still goes home before the worker idles.
        void DeliverLeftovers()
        {
            if (!store || !store.isActiveAndEnabled || !store.Accepts(cargo))
                store = ResourceStore.NearestOwned(transform.position, unit.faction, cargo);
            if (!store)
                return;
            if (Vector3.Distance(transform.position, store.Dock) < 3)
            {
                store.Add(cargo, carried);
                if (unit.faction == Faction.Player)
                    GameSession.I.stats.harvested += carried;
                carried = 0;
                state = "ws.Exhausted";
                return;
            }
            state = "ws.Delivering";
            if (unit.Motor.Arrived && !unit.Motor.blocked)
                unit.Motor.Go(store.Dock);
        }

        // Close enough to work the node, or as close as the grid lets it get: a trunk's own cell is blocked and the
        // nearest open cell can be a diagonal step away.
        bool Reached(ResourceNode n)
        {
            float d = Vector3.Distance(transform.position, n.transform.position);
            return d < n.reach + 2 || unit.Motor.Arrived && d < n.reach + NavGrid.Cell * 2.2f;
        }

        public void DropBody()
        {
            if (!corpse || corpse.state != RemainsState.Carried)
                return;
            corpse.transform.position = Level.Ground(transform.position + transform.right * 1.5f);
            corpse.state = RemainsState.Exposed;
            corpse.claimed = false;
            corpse = null;
            state = "ws.Idle";
        }

        void OnDisable()
        {
            if (corpse)
            {
                corpse.claimed = false;
                if (corpse.state == RemainsState.Carried)
                {
                    corpse.state = RemainsState.Exposed;
                    corpse.transform.position = Level.Ground(transform.position);
                }
            }
        }
    }
}
