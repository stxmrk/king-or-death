using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath
{
    // Deterministic 2 m grid over Level.Bounds with 8-way A* that never cuts blocked corners. Blocked: deep water and
    // steep ground (or the tutorial's river), terrain trees, building and obstacle footprints. Construction bumps
    // the revision so active paths rebuild.
    public class NavGrid : MonoBehaviour
    {
        public static NavGrid I;
        public const float Cell = 2;
        public static int Width { get; private set; } = 64;
        public static int Height { get; private set; } = 48;
        static Vector2 origin = Level.Legacy.min;
        public int revision;
        bool[] blocked = new bool[64 * 48];

        // The faction whose gate stands on a blocked cell (it walks through), -1 for none.
        sbyte[] gates = new sbyte[64 * 48];

        // Water and steep ground per cell, measured once per map: felling a tree or raising a wall only redoes
        // trees and footprints.
        bool[] ground;
        Rect groundFor;

        // A* scratch, reused between searches: a stamp marks the cells this search touched.
        float[] cost;
        int[] parent,
            stamp,
            closedAt;
        readonly List<int> heap = new List<int>();
        readonly List<float> keys = new List<float>();
        int search;

        void Awake()
        {
            I = this;
            Rebuild();
        }

        public static Vector2Int CellAt(Vector3 p) =>
            new Vector2Int(Mathf.FloorToInt((p.x - origin.x) / Cell), Mathf.FloorToInt((p.z - origin.y) / Cell));

        public static Vector3 Center(Vector2Int c)
        {
            var p = new Vector3(origin.x + (c.x + .5f) * Cell, 0, origin.y + (c.y + .5f) * Cell);
            p.y = Level.Height(p);
            return p;
        }

        public static bool InBounds(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < Width && c.y < Height;

        public bool Walkable(Vector2Int c) => InBounds(c) && !blocked[c.x + c.y * Width];

        public bool Walkable(Vector3 p) => Walkable(CellAt(p));

        // For units of faction f: open ground, or a gate of theirs.
        public bool Walkable(Vector2Int c, Faction f) => InBounds(c) && (!blocked[c.x + c.y * Width] || gates[c.x + c.y * Width] == (sbyte)f);

        public bool Walkable(Vector3 p, Faction f) => Walkable(CellAt(p), f);

        // The tutorial map's river, crossable only at the bridge.
        public static bool River(Vector3 p) => p.x > 5 && p.x < 13 && Mathf.Abs(p.z + 5) > 4;

        public void Rebuild()
        {
            var b = Level.Bounds;
            origin = b.min;
            Width = Mathf.CeilToInt(b.width / Cell);
            Height = Mathf.CeilToInt(b.height / Cell);
            int n = Width * Height;
            if (blocked.Length != n)
            {
                blocked = new bool[n];
                gates = new sbyte[n];
                cost = null;
            }
            for (int i = 0; i < n; i++)
                gates[i] = -1;
            var level = Level.I;
            if (ground == null || ground.Length != n || groundFor != b)
            {
                ground = new bool[n];
                groundFor = b;
                for (int x = 0; x < Width; x++)
                for (int z = 0; z < Height; z++)
                {
                    var c = Center(new Vector2Int(x, z));
                    ground[x + z * Width] = level ? level.Water(c) || level.Steep(c) : River(c);
                }
            }
            System.Array.Copy(ground, blocked, n);
            foreach (var bridge in Bridge.All)
                for (int i = 0; i < n; i++)
                    if (blocked[i] && bridge.Covers(Center(new Vector2Int(i % Width, i / Width))))
                        blocked[i] = false;
            if (level && level.terrain)
            {
                var data = level.terrain.terrainData;
                var at = level.terrain.transform.position;
                foreach (var tree in data.treeInstances)
                {
                    var cell = CellAt(at + Vector3.Scale(tree.position, data.size));
                    if (InBounds(cell))
                        blocked[cell.x + cell.y * Width] = true;
                }
            }
            foreach (var building in FindObjectsByType<Building>())
                if (building.isActiveAndEnabled)
                {
                    // a finished gate lets its owner through; a gate site blocks everyone
                    var gate = building.def && building.def.gate && building.Finished ? building.owner : (Faction?)null;
                    Block(building.transform.position, building.footprint, building.transform.eulerAngles.y, gate);
                }
            revision++;
        }

        // Blocks the footprint size (x across, y along) turned by yaw degrees; every cell it touches. A gate's
        // cells stay open to its owner.
        public void Block(Vector3 p, Vector2 size, float yaw = 0, Faction? gate = null)
        {
            var turn = Quaternion.Euler(0, yaw, 0);
            float c = Mathf.Abs(Mathf.Cos(yaw * Mathf.Deg2Rad)),
                s = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad));
            var extent = new Vector3(c * size.x + s * size.y, 0, s * size.x + c * size.y) / 2;
            var a = CellAt(p - extent);
            var b = CellAt(p + extent);
            bool square = s < .01f;
            for (int x = a.x; x <= b.x; x++)
            for (int z = a.y; z <= b.y; z++)
            {
                if (!InBounds(new Vector2Int(x, z)))
                    continue;
                if (!square)
                {
                    // a cell is touched when its centre lies within half a cell of the turned rectangle
                    var l = Quaternion.Inverse(turn) * (Center(new Vector2Int(x, z)) - p);
                    if (Mathf.Abs(l.x) > size.x / 2 + Cell / 2 || Mathf.Abs(l.z) > size.y / 2 + Cell / 2)
                        continue;
                }
                blocked[x + z * Width] = true;
                gates[x + z * Width] = gate.HasValue ? (sbyte)gate.Value : (sbyte)-1;
            }
        }

        // Straight walk from a to b stays on walkable cells (sampled every half cell); units use it to skip
        // the grid's zigzag.
        public bool Clear(Vector3 a, Vector3 b, Faction f = Faction.Neutral)
        {
            a.y = b.y = 0;
            float length = Vector3.Distance(a, b);
            int steps = Mathf.CeilToInt(length / (Cell * .25f));
            for (int i = 1; i <= steps; i++)
                if (!Walkable(Vector3.Lerp(a, b, i / (float)steps), f))
                    return false;
            return true;
        }

        // A path for a unit of faction f (through its own gates). partial: when `to` cannot be reached, the path
        // to the reachable cell nearest it instead of none (a unit walks up to the wall in its way).
        public List<Vector3> Path(Vector3 from, Vector3 to, Faction f = Faction.Neutral, bool partial = false)
        {
            var start = CellAt(from);
            var end = CellAt(to);
            if (!Walkable(start, f))
                start = Nearest(start, from, f);
            if (!Walkable(end, f))
                end = Nearest(end, to, f);
            if (!Walkable(start, f) || !Walkable(end, f) && !partial)
                return null;
            int n = Width * Height;
            if (cost == null || cost.Length != n)
            {
                cost = new float[n];
                parent = new int[n];
                stamp = new int[n];
                closedAt = new int[n];
                search = 0;
            }
            search++;
            int s = start.x + start.y * Width,
                e = end.x + end.y * Width;
            heap.Clear();
            keys.Clear();
            Touch(s, 0, -1);
            Push(s, Heuristic(s, e));
            int best = s;
            float bestH = Heuristic(s, e);
            while (heap.Count > 0)
            {
                int current = Pop();
                if (current == e)
                    return Trace(s, e, start);
                float h = Heuristic(current, e);
                if (h < bestH)
                {
                    best = current;
                    bestH = h;
                }
                if (closedAt[current] == search)
                    continue;
                closedAt[current] = search;
                int cx = current % Width,
                    cz = current / Width;
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0)
                        continue;
                    var next = new Vector2Int(cx + dx, cz + dz);
                    if (!Walkable(next, f))
                        continue;
                    if (dx != 0 && dz != 0 && (!Walkable(new Vector2Int(cx + dx, cz), f) || !Walkable(new Vector2Int(cx, cz + dz), f)))
                        continue;
                    int i = next.x + next.y * Width;
                    if (closedAt[i] == search)
                        continue;
                    float g = cost[current] + (dx == 0 || dz == 0 ? 1 : 1.414214f);
                    if (stamp[i] != search || g < cost[i])
                    {
                        Touch(i, g, current);
                        Push(i, g + Heuristic(i, e));
                    }
                }
            }
            return partial && best != s ? Trace(s, best, start) : null;
        }

        List<Vector3> Trace(int s, int e, Vector2Int start)
        {
            var result = new List<Vector3>();
            for (int c = e; c != s; c = parent[c])
                result.Add(Center(new Vector2Int(c % Width, c / Width)));
            result.Add(Center(start));
            result.Reverse();
            return result;
        }

        void Touch(int i, float g, int from)
        {
            stamp[i] = search;
            cost[i] = g;
            parent[i] = from;
        }

        // Octile distance between cells.
        float Heuristic(int a, int b)
        {
            int dx = Mathf.Abs(a % Width - b % Width),
                dz = Mathf.Abs(a / Width - b / Width);
            return Mathf.Max(dx, dz) + .414214f * Mathf.Min(dx, dz);
        }

        // Binary min-heap keyed by f = g + h. A cell may be pushed again with a better f; the stale entry is
        // skipped when popped because the cell is closed by then.
        void Push(int cell, float f)
        {
            heap.Add(cell);
            keys.Add(f);
            int i = heap.Count - 1;
            while (i > 0)
            {
                int up = (i - 1) / 2;
                if (keys[up] <= keys[i])
                    break;
                (heap[up], heap[i]) = (heap[i], heap[up]);
                (keys[up], keys[i]) = (keys[i], keys[up]);
                i = up;
            }
        }

        int Pop()
        {
            int top = heap[0],
                last = heap.Count - 1;
            heap[0] = heap[last];
            keys[0] = keys[last];
            heap.RemoveAt(last);
            keys.RemoveAt(last);
            int i = 0,
                count = heap.Count;
            while (true)
            {
                int l = i * 2 + 1,
                    r = l + 1,
                    m = i;
                if (l < count && keys[l] < keys[m])
                    m = l;
                if (r < count && keys[r] < keys[m])
                    m = r;
                if (m == i)
                    return top;
                (heap[m], heap[i]) = (heap[i], heap[m]);
                (keys[m], keys[i]) = (keys[i], keys[m]);
                i = m;
            }
        }

        // The open cell closest to the point p in blocked cell c (a tree, a deposit): searched ring by ring, and
        // within a ring the one nearest p, so a worker stands right beside the trunk, not at a far corner.
        Vector2Int Nearest(Vector2Int c, Vector3 p, Faction f)
        {
            for (int r = 1; r < 8; r++)
            {
                var best = c;
                float closest = float.MaxValue;
                for (int x = -r; x <= r; x++)
                for (int z = -r; z <= r; z++)
                {
                    var n = c + new Vector2Int(x, z);
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) != r || !Walkable(n, f))
                        continue;
                    float dx = origin.x + (n.x + .5f) * Cell - p.x,
                        dz = origin.y + (n.y + .5f) * Cell - p.z,
                        d = dx * dx + dz * dz;
                    if (d < closest)
                    {
                        closest = d;
                        best = n;
                    }
                }
                if (closest < float.MaxValue)
                    return best;
            }
            return c;
        }
    }
}
