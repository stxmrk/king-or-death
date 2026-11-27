using UnityEngine;

namespace KingOrDeath
{
    // Build mode: a green or red ghost follows the cursor on a 2 m grid; a left click pays and lays the foundation,
    // and the selected workers (or the nearest idle one) go to build it. Without a def it places the tutorial's
    // ready-made house.
    public class BuildingPlacement : MonoBehaviour
    {
        public const string HouseName = "Frontier house";

        public bool active;
        public string reason;
        public BuildingDef def;
        GameObject ghost;
        LineRenderer[] rings;

        public void Begin() => Begin(null);

        public void Begin(BuildingDef what)
        {
            Cancel();
            active = true;
            def = what;
            // only the model, so the ghost has no Building or store that would count as real
            var model = def && def.prefab ? def.prefab.transform.Find("Model") : null;
            ghost = model ? Instantiate(model.gameObject) : ModelFactory.House("Placement preview", Vector3.zero);
            ghost.name = "Placement preview";
            if (model)
            {
                ghost.transform.localScale = model.lossyScale;
                ghost.transform.rotation = model.rotation;
            }
            foreach (var c in ghost.GetComponentsInChildren<Collider>())
                Destroy(c);
            var stores = FindObjectsByType<ResourceStore>();
            rings = new LineRenderer[stores.Length];
            for (int i = 0; i < stores.Length; i++)
                if (stores[i].owner == Faction.Player && stores[i].isActiveAndEnabled)
                    rings[i] = ModelFactory.Ring(
                        "Build radius",
                        stores[i].transform.position + Vector3.up * .3f,
                        stores[i].radius,
                        new Color(.6f, .8f, .55f)
                    );
        }

        public void Cancel()
        {
            active = false;
            if (ghost)
                Destroy(ghost);
            if (rings != null)
                foreach (var r in rings)
                    if (r)
                        Destroy(r.gameObject);
        }

        public static void CreateHouse(Vector3 p) => ModelFactory.House(HouseName, p).AddComponent<Building>();

        // Lays a foundation of def at p for the player; builders are the given workers or the nearest idle one.
        public static Building Found(BuildingDef def, Vector3 p, Faction owner = Faction.Player)
        {
            var b = Instantiate(def.prefab, Level.Ground(p), Quaternion.identity).GetComponent<Building>();
            b.name = def.prefab.name;
            b.owner = owner;
            b.StartConstruction();
            NavGrid.I.Rebuild();
            return b;
        }

        static void SendBuilders(Building b)
        {
            int sent = 0;
            foreach (var u in SelectionController.I.selected)
            {
                var w = u ? u.GetComponent<WorkerAgent>() : null;
                if (w)
                {
                    w.Build(b);
                    sent++;
                }
            }
            if (sent > 0)
                return;
            WorkerAgent best = null;
            float near = float.MaxValue;
            foreach (var u in Unit.All)
            {
                var w = u && u.faction == b.owner ? u.GetComponent<WorkerAgent>() : null;
                if (!w || w.node || w.corpse || w.building)
                    continue;
                float d = Vector3.Distance(u.transform.position, b.transform.position);
                if (d < near)
                {
                    near = d;
                    best = w;
                }
            }
            if (best)
                best.Build(b);
        }

        void Update()
        {
            if (!active || PauseMenu.IsOpen)
                return;
            // Esc is routed through PauseMenu so one press never both cancels and opens the menu.
            if (Input.GetMouseButtonDown(1))
            {
                Cancel();
                return;
            }
            if (Hud.OverUI())
                return;
            if (!SelectionController.GroundPoint(out var p))
                return;
            p.x = Mathf.Round(p.x / 2) * 2;
            p.z = Mathf.Round(p.z / 2) * 2;
            p = Level.Ground(p);
            ghost.transform.position = p;
            bool valid = TerritorySystem.Valid(p, def, out var store, out reason);
            foreach (var r in ghost.GetComponentsInChildren<Renderer>())
                r.sharedMaterial = ModelFactory.Material(
                    valid ? new Color(.25f, .8f, .4f) : new Color(.9f, .2f, .15f)
                );
            if (!Input.GetMouseButtonDown(0) || !valid)
                return;
            if (!store.Spend(def ? def.wood : 50, def ? def.stone : 20, def ? def.food : 0))
                return;
            if (def)
            {
                var b = Found(def, p);
                SendBuilders(b);
                UiAudio.Play("ui_confirm");
                GameSession.I.Notify(Loc.F("n.bld.laid", Loc.T("bld." + def.id)), false, p);
            }
            else
            {
                CreateHouse(p);
                UiAudio.Play("sting_build");
                NavGrid.I.Rebuild();
                GameSession.I.Mark("build");
                GameSession.I.stats.built++;
                GameSession.I.Notify(Loc.F("n.built", Loc.Name(store.title)), false, p);
            }
            Cancel();
        }
    }
}
