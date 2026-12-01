using UnityEngine;

namespace KingOrDeath
{
    // Build mode: a green or red ghost follows the cursor on a 2 m grid; a left click pays and lays the foundation,
    // and the selected workers (or the nearest idle one) go to build it. Without a def it places the tutorial's
    // ready-made house. Walls (def.line) are dragged out cell by cell and the mode stays on for the next stretch;
    // a gate turns to run along the walls beside it.
    public class BuildingPlacement : MonoBehaviour
    {
        public const string HouseName = "Frontier house";

        public bool active;
        public string reason;
        public BuildingDef def;
        GameObject ghost;
        LineRenderer[] rings;
        readonly System.Collections.Generic.List<GameObject> pieces = new System.Collections.Generic.List<GameObject>();
        bool dragging;
        Vector3 lineStart;
        const int MaxPieces = 40;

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
            dragging = false;
            foreach (var g in pieces)
                if (g)
                    Destroy(g);
            pieces.Clear();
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

        // The cells of a wall from a to b, a straight run of cell centres (diagonals step like a staircase).
        public static System.Collections.Generic.List<Vector3> Line(Vector3 a, Vector3 b)
        {
            var cells = new System.Collections.Generic.List<Vector3>();
            var from = NavGrid.CellAt(a);
            var to = NavGrid.CellAt(b);
            int n = Mathf.Max(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y));
            for (int i = 0; i <= n && cells.Count < MaxPieces; i++)
            {
                float t = n == 0 ? 0 : i / (float)n;
                var c = new Vector2Int(Mathf.RoundToInt(Mathf.Lerp(from.x, to.x, t)), Mathf.RoundToInt(Mathf.Lerp(from.y, to.y, t)));
                var p = NavGrid.Center(c);
                if (cells.Count == 0 || cells[cells.Count - 1] != p)
                    cells.Add(p);
            }
            return cells;
        }

        // Which way a wall piece runs: along the drag, in 45 degree steps (the model's length lies along X).
        public static float Yaw(Vector3 a, Vector3 b)
        {
            var d = b - a;
            if (Mathf.Abs(d.x) + Mathf.Abs(d.z) < .01f)
                return 0;
            return Mathf.Round(-Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg / 45) * 45;
        }

        // A gate runs along the walls beside it: across the wall that has neighbours east and west, or north and south.
        static float GateYaw(Vector3 p)
        {
            bool Wall(Vector3 at)
            {
                foreach (var b in Building.All)
                    if (b && b.def && b.def.fortification && (b.transform.position - at).sqrMagnitude < 1)
                        return true;
                return false;
            }
            float c = NavGrid.Cell;
            return Wall(p + new Vector3(0, 0, c)) || Wall(p - new Vector3(0, 0, c)) ? 90 : 0;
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

        // Wall mode: press to start a stretch, drag to see it piece by piece, release to lay every piece the town
        // can pay for. Red pieces (outside the territory, on water, in the way) are skipped.
        void Wall(Vector3 p)
        {
            if (Input.GetMouseButtonDown(0))
            {
                dragging = true;
                lineStart = p;
            }
            var cells = dragging ? Line(lineStart, p) : new System.Collections.Generic.List<Vector3> { p };
            float yaw = Yaw(lineStart, p);
            var model = def.prefab.transform.Find("Model");
            while (pieces.Count < cells.Count)
            {
                var g = Instantiate(model.gameObject);
                g.name = "Wall preview";
                foreach (var c in g.GetComponentsInChildren<Collider>())
                    Destroy(c);
                pieces.Add(g);
            }
            ghost.SetActive(false);
            var valid = new bool[cells.Count];
            for (int i = 0; i < pieces.Count; i++)
            {
                pieces[i].SetActive(i < cells.Count);
                if (i >= cells.Count)
                    continue;
                pieces[i].transform.SetPositionAndRotation(cells[i], Quaternion.Euler(0, dragging ? yaw : 0, 0));
                pieces[i].transform.localScale = model.lossyScale;
                valid[i] = TerritorySystem.Valid(cells[i], def, out _, out reason);
                foreach (var r in pieces[i].GetComponentsInChildren<Renderer>())
                    r.sharedMaterial = ModelFactory.Material(valid[i] ? new Color(.25f, .8f, .4f) : new Color(.9f, .2f, .15f));
            }
            if (!dragging || !Input.GetMouseButtonUp(0))
                return;
            dragging = false;
            Building first = null;
            int laid = 0;
            for (int i = 0; i < cells.Count; i++)
            {
                // checked again: each piece laid changes the room and the stock for the next
                if (!valid[i] || !TerritorySystem.Valid(cells[i], def, out var store, out reason) || !store.Spend(def.wood, def.stone, def.food))
                    continue;
                var b = Found(def, cells[i]);
                b.Face(yaw);
                first = first ? first : b;
                laid++;
            }
            if (!first)
                return;
            SendBuilders(first); // builders walk on to the next unfinished piece by themselves
            UiAudio.Play("ui_confirm");
            GameSession.I.Notify(Loc.F("n.wall.laid", laid, Loc.T("bld." + def.id)), false, first.transform.position);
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
            if (def && def.fortification && def.footprint.x < NavGrid.Cell * 1.5f)
                p = NavGrid.Center(NavGrid.CellAt(p)); // one-cell pieces sit on a cell, not across four
            else
            {
                p.x = Mathf.Round(p.x / 2) * 2;
                p.z = Mathf.Round(p.z / 2) * 2;
            }
            p = Level.Ground(p);
            if (def && def.line)
            {
                Wall(p);
                return;
            }
            ghost.transform.position = p;
            if (def && def.gate)
                ghost.transform.rotation = Quaternion.Euler(0, GateYaw(p), 0);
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
                if (def.gate)
                    b.Face(GateYaw(p));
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
