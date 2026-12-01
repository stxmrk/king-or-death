using System;
using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath.Mapping {
    public enum PathKind { Road, River, Wall }

    // The Paths tool: click points, then Enter (or a double click) lays a road or carves a river along a smooth
    // curve through them. A road levels the ground along its course and paints the road layer; a river cuts a bed
    // below the water level with sloping sandy banks. One undo step each.
    public sealed partial class RuntimeMapEditor {
        PathKind pathKind;
        readonly List<Vector3> pathPoints = new List<Vector3>();
        float roadWidth = 6, roadFlatten = .85f, riverWidth = 10, riverDepth = 2.5f, lastPathClick;

        public IReadOnlyList<Vector3> PathPoints => pathPoints;
        public PathKind CurrentPath => pathKind;
        public Vector3 Cursor => hit;
        public bool CursorOnMap => hasHit;

        void PathClick(Vector3 p) {
            // a second click on the same spot finishes the path
            if (pathPoints.Count >= 2 && Time.unscaledTime - lastPathClick < .35f && (pathPoints[pathPoints.Count - 1] - p).sqrMagnitude < 4) {
                ApplyPath();
                return;
            }
            lastPathClick = Time.unscaledTime;
            pathPoints.Add(p);
            Refresh();
        }

        public void UndoPathPoint() {
            if (pathPoints.Count == 0) return;
            pathPoints.RemoveAt(pathPoints.Count - 1);
            Refresh();
        }

        public void ClearPath() {
            pathPoints.Clear();
            Refresh();
        }

        public void ApplyPath() {
            if (pathPoints.Count < 2) {
                Toast(T("ed.r.path"), true);
                return;
            }
            Remember();
            var path = Curve(pathPoints, .5f);
            if (pathKind == PathKind.Road) Road(path);
            else if (pathKind == PathKind.River) River(path);
            // the path clears its lane of scenery; starting castles stay (and get a warning)
            float lane = pathKind == PathKind.Wall ? 1.6f : (pathKind == PathKind.Road ? roadWidth : riverWidth) / 2 + 1;
            bool castleHit = false;
            foreach (var o in placed.ToArray()) {
                if (!o) continue;
                var at = new Vector2(o.transform.position.x, o.transform.position.z);
                bool inLane = false;
                foreach (var q in path)
                    if ((new Vector2(q.x, q.z) - at).sqrMagnitude < lane * lane) {
                        inLane = true;
                        break;
                    }
                if (!inLane) continue;
                if (o.data.castleSlot >= 0) castleHit = true;
                else Remove(o);
            }
            int pieces = pathKind == PathKind.Wall ? Walls(path) : 0;
            pathPoints.Clear();
            terrain.terrainData.SyncHeightmap();
            FollowTerrain();
            MarkMinimap();
            Toast(castleHit ? T("ed.n.pathcastle") : pathKind == PathKind.Wall ? T("ed.n.wall", pieces) : T(pathKind == PathKind.Road ? "ed.n.road" : "ed.n.river"), castleHit);
            Refresh();
        }

        // A palisade along the course: one piece per 2 m cell it crosses (on cell centres, as the game lays them),
        // each running the way the course goes; pieces on water or over other objects are skipped.
        int Walls(List<Vector3> path) {
            var item = Array.Find(catalog.items, i => i.title == "wall");
            if (item == null) return 0;
            var done = new HashSet<Vector2Int>();
            int laid = 0;
            for (int k = 0; k < path.Count; k++) {
                var cell = new Vector2Int(Mathf.FloorToInt(path[k].x / 2), Mathf.FloorToInt(path[k].z / 2));
                if (!done.Add(cell)) continue;
                var p = new Vector3(cell.x * 2 + 1, 0, cell.y * 2 + 1);
                p.y = terrain.SampleHeight(p);
                var d = path[Mathf.Min(path.Count - 1, k + 2)] - path[Mathf.Max(0, k - 2)];
                float yaw = Mathf.Round(-Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg / 45) * 45;
                if (placed.Count >= 12000 || !Placement(p, item, 0, 1, null, -1, CastleOccupant.Player, out _)) continue;
                Spawn(new MapObjectData { instanceId = Guid.NewGuid().ToString("N"), assetId = item.id, position = p, yaw = yaw });
                laid++;
            }
            return laid;
        }

        // Catmull-Rom through the points, one sample every step metres, on the ground.
        public List<Vector3> Curve(IReadOnlyList<Vector3> points, float step) {
            var result = new List<Vector3>();
            for (int i = 0; i < points.Count - 1; i++) {
                Vector3 p0 = points[Mathf.Max(0, i - 1)], p1 = points[i], p2 = points[i + 1], p3 = points[Mathf.Min(points.Count - 1, i + 2)];
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(p1, p2) / step));
                for (int k = 0; k < n; k++) {
                    float t = k / (float)n, t2 = t * t, t3 = t2 * t;
                    var q = .5f * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (3 * p1 - p0 - 3 * p2 + p3) * t3);
                    q.y = terrain.SampleHeight(q);
                    result.Add(q);
                }
            }
            var last = points[points.Count - 1];
            last.y = terrain.SampleHeight(last);
            result.Add(last);
            return result;
        }

        // For every grid cell within reach of the path: its distance to the path and the nearest sample.
        // texels: alphamap cells (centred) instead of heightmap vertices.
        static void Nearest(List<Vector3> path, Vector3 size, int res, bool texels, float reach, float[] best, int[] which) {
            float cell = texels ? size.x / res : size.x / (res - 1), offset = texels ? .5f : 0;
            for (int i = 0; i < best.Length; i++) best[i] = float.MaxValue;
            for (int s = 0; s < path.Count; s++) {
                var c = path[s];
                int x0 = Mathf.Clamp(Mathf.FloorToInt((c.x - reach) / cell), 0, res - 1), x1 = Mathf.Clamp(Mathf.CeilToInt((c.x + reach) / cell), 0, res - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((c.z - reach) / cell), 0, res - 1), z1 = Mathf.Clamp(Mathf.CeilToInt((c.z + reach) / cell), 0, res - 1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++) {
                        float dx = (x + offset) * cell - c.x, dz = (z + offset) * cell - c.z, d = Mathf.Sqrt(dx * dx + dz * dz);
                        int i = z * res + x;
                        if (d < best[i]) {
                            best[i] = d;
                            which[i] = s;
                        }
                    }
            }
        }

        int LayerIndex(params string[] names) {
            var layers = terrain.terrainData.terrainLayers;
            foreach (var n in names) {
                int i = Array.FindIndex(layers, l => l.name == n);
                if (i >= 0) return i;
            }
            return Mathf.Clamp(paintLayer, 0, layers.Length - 1);
        }

        // Blend the alphamap toward one layer by weight(distance).
        void PaintAlong(List<Vector3> path, int layer, float reach, Func<float, float> weight) {
            var data = terrain.terrainData;
            int res = data.alphamapResolution, n = data.alphamapLayers;
            var best = new float[res * res];
            var which = new int[res * res];
            Nearest(path, data.size, res, true, reach, best, which);
            var maps = data.GetAlphamaps(0, 0, res, res);
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++) {
                    float d = best[z * res + x];
                    if (d > reach) continue;
                    float w = Mathf.Clamp01(weight(d));
                    for (int l = 0; l < n; l++) maps[z, x, l] = Mathf.Lerp(maps[z, x, l], l == layer ? 1 : 0, w);
                }
            data.SetAlphamaps(0, 0, maps);
        }

        void Road(List<Vector3> path) {
            var data = terrain.terrainData;
            int res = data.heightmapResolution;
            float half = roadWidth / 2, fall = roadWidth * .75f + 2;
            // the road follows the land, evened out over ~12 m so it has no bumps
            var level = new float[path.Count];
            for (int i = 0; i < path.Count; i++) {
                float sum = 0;
                int count = 0;
                for (int k = Mathf.Max(0, i - 12); k <= Mathf.Min(path.Count - 1, i + 12); k++, count++) sum += path[k].y;
                level[i] = sum / count;
            }
            var best = new float[res * res];
            var which = new int[res * res];
            Nearest(path, data.size, res, false, half + fall, best, which);
            var heights = data.GetHeights(0, 0, res, res);
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++) {
                    int i = z * res + x;
                    float d = best[i];
                    if (d > half + fall) continue;
                    float w = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(half, half + fall, d));
                    heights[z, x] = Mathf.Lerp(heights[z, x], level[which[i]] / data.size.y, w * roadFlatten);
                }
            data.SetHeights(0, 0, heights);
            PaintAlong(path, LayerIndex("road", "path_trodden", "cobblestone", "dirt"), half + 1.5f, d => 1 - Mathf.InverseLerp(half - .5f, half + 1.5f, d));
        }

        void River(List<Vector3> path) {
            var data = terrain.terrainData;
            int res = data.heightmapResolution;
            float half = riverWidth / 2, bank = riverWidth * .6f + 3;
            float bed = Mathf.Max(.2f, document.waterLevel - riverDepth);
            var best = new float[res * res];
            var which = new int[res * res];
            Nearest(path, data.size, res, false, half + bank, best, which);
            var heights = data.GetHeights(0, 0, res, res);
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++) {
                    float d = best[z * res + x];
                    if (d > half + bank) continue;
                    float h = heights[z, x] * data.size.y;
                    float carved = Mathf.Lerp(bed, h, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(half * .5f, half + bank, d)));
                    heights[z, x] = Mathf.Min(h, carved) / data.size.y; // only ever cuts
                }
            data.SetHeights(0, 0, heights);
            PaintAlong(path, LayerIndex("sand", "sand_wet", "sand_dry"), half + bank * .7f, d => 1 - Mathf.InverseLerp(half, half + bank * .7f, d));
        }
    }
}
