using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace KingOrDeath.Mapping {
    // A random but playable map: rolling hills (fBm noise), lakes up to the chosen share of the land, ground painted
    // by height and slope, forests, stone and berries near every start, a wolf den deep in the woods, rocks on the
    // steeps, and level ground under the player's and the bots' castles. The same seed gives the same map.
    public static class MapGenerator {
        [Serializable] public struct Options {
            public int seed, bots;
            [Range(0, 1)] public float hills, water, forest;
        }

        public static Options Default => new Options { seed = 1, bots = 1, hills = .5f, water = .35f, forest = .5f };

        public static MapDocument Generate(RuntimeMapCatalog catalog, int metres, Options o) {
            var rng = new System.Random(o.seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            Vector2 seedOffset = new Vector2(R(0, 5000), R(0, 5000));
            int res = MapDocument.HeightResolutionFor(metres), ares = res - 1;
            int layers = Mathf.Min(catalog.starterLayers, catalog.layers.Length);
            var ids = catalog.layers.Take(layers).Select(l => l.name).ToArray();
            var doc = new MapDocument {
                size = new Vector3(metres, 128, metres),
                heightResolution = res,
                alphaResolution = ares,
                layerIds = ids,
                title = Loc.F("ed.gen.title", o.seed),
            };
            float cell = metres / (float)(res - 1);

            float Noise(float x, float z, float frequency, int octaves) {
                float sum = 0, amplitude = 1, norm = 0;
                for (int i = 0; i < octaves; i++) {
                    sum += amplitude * Mathf.PerlinNoise(seedOffset.x + x * frequency, seedOffset.y + z * frequency);
                    norm += amplitude;
                    amplitude *= .5f;
                    frequency *= 2;
                }
                return sum / norm;
            }

            // heights in metres
            var h = new float[res * res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++) {
                    float wx = x * cell, wz = z * cell;
                    float rolling = Noise(wx, wz, 1 / 90f, 4), broad = Noise(wx + 777, wz + 333, 1 / 320f, 2);
                    h[z * res + x] = 12 + o.hills * ((rolling - .5f) * 30 + (broad - .5f) * 26);
                }

            // starts on a ring round the centre, the player first
            int count = 1 + Mathf.Clamp(o.bots, 0, 7);
            float turn = R(0, 360), ring = metres * .33f;
            var starts = new List<Vector3>();
            for (int i = 0; i < count; i++) {
                float a = (turn + i * 360f / count + R(-12, 12)) * Mathf.Deg2Rad;
                starts.Add(new Vector3(metres / 2 + Mathf.Cos(a) * ring, 0, metres / 2 + Mathf.Sin(a) * ring));
            }

            // water: the lowest share of the land
            var sorted = (float[])h.Clone();
            Array.Sort(sorted);
            float water = o.water <= .01f ? 0 : sorted[Mathf.Clamp((int)(sorted.Length * o.water * .3f), 0, sorted.Length - 1)];
            doc.waterLevel = Mathf.Max(0, water);

            // level, dry ground for each castle
            foreach (var s in starts) {
                float sum = 0;
                int n = 0;
                ForCells(s, 18, (x, z) => { sum += h[z * res + x]; n++; });
                float level = Mathf.Max(n > 0 ? sum / n : 12, doc.waterLevel + 2.5f);
                ForCells(s, 34, (x, z) => {
                    float d = Vector2.Distance(new Vector2(x * cell, z * cell), new Vector2(s.x, s.z));
                    float w = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(18, 34, d));
                    h[z * res + x] = Mathf.Lerp(h[z * res + x], level, w);
                });
            }
            void ForCells(Vector3 c, float radius, Action<int, int> each) {
                int x0 = Mathf.Max(0, Mathf.FloorToInt((c.x - radius) / cell)), x1 = Mathf.Min(res - 1, Mathf.CeilToInt((c.x + radius) / cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((c.z - radius) / cell)), z1 = Mathf.Min(res - 1, Mathf.CeilToInt((c.z + radius) / cell));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        if (Vector2.Distance(new Vector2(x * cell, z * cell), new Vector2(c.x, c.z)) <= radius) each(x, z);
            }

            float Height(float wx, float wz) {
                int x = Mathf.Clamp(Mathf.RoundToInt(wx / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt(wz / cell), 0, res - 1);
                return h[z * res + x];
            }
            float Slope(float wx, float wz) {
                float dx = Height(wx + cell, wz) - Height(wx - cell, wz), dz = Height(wx, wz + cell) - Height(wx, wz - cell);
                return Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) / (2 * cell)) * Mathf.Rad2Deg;
            }
            float Forest(float wx, float wz) => Mathf.InverseLerp(.62f - o.forest * .28f, .7f - o.forest * .2f, Noise(wx + 1500, wz - 900, 1 / 70f, 3));
            float FromStarts(float wx, float wz) => starts.Min(s => Vector2.Distance(new Vector2(wx, wz), new Vector2(s.x, s.z)));

            // ground
            int Layer(string name, int fallback) {
                int i = Array.IndexOf(ids, name);
                return i >= 0 ? i : fallback;
            }
            int grass = Layer("grass", 0), meadow = Layer("meadow", grass), flowers = Layer("flowers", meadow), dirt = Layer("dirt", grass),
                rock = Layer("rock", dirt), sand = Layer("sand", dirt), forestFloor = Layer("forest", grass), field = Layer("field", meadow);
            doc.splats = new float[ares * ares * layers];
            var w = new float[layers];
            for (int z = 0; z < ares; z++)
                for (int x = 0; x < ares; x++) {
                    float wx = (x + .5f) * metres / ares, wz = (z + .5f) * metres / ares;
                    float height = Height(wx, wz), slope = Slope(wx, wz), near = FromStarts(wx, wz);
                    Array.Clear(w, 0, layers);
                    float mead = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, .7f, Noise(wx, wz, 1 / 40f, 2)));
                    w[grass] += 1 - mead;
                    w[meadow] += mead;
                    w[flowers] += Mathf.InverseLerp(.72f, .8f, Noise(wx + 400, wz + 90, 1 / 25f, 2)) * .8f;
                    w[forestFloor] += Forest(wx, wz) * 1.6f;
                    w[dirt] += Mathf.InverseLerp(26, 14, near) * 1.2f;
                    w[field] += Mathf.InverseLerp(46, 36, near) * Mathf.InverseLerp(26, 32, near) * Mathf.InverseLerp(.4f, .6f, Noise(wx - 50, wz + 50, 1 / 18f, 1)) * 2;
                    w[sand] += Mathf.InverseLerp(doc.waterLevel + 1.6f, doc.waterLevel + .3f, height) * 4;
                    w[rock] += Mathf.InverseLerp(20, 32, slope) * 6;
                    float sum = w.Sum();
                    for (int l = 0; l < layers; l++) doc.splats[(z * ares + x) * layers + l] = w[l] / sum;
                }

            // objects
            var objects = new List<MapObjectData>();
            RuntimeMapCatalog.Item Item(string title) => catalog.items.FirstOrDefault(i => i.title == title);
            void Add(RuntimeMapCatalog.Item item, float wx, float wz, float scale = 1, int slot = -1, CastleOccupant who = CastleOccupant.Player) {
                if (item == null || wx < 2 || wz < 2 || wx > metres - 2 || wz > metres - 2) return;
                objects.Add(new MapObjectData {
                    instanceId = Guid.NewGuid().ToString("N"), assetId = item.id, position = new Vector3(wx, Height(wx, wz), wz),
                    yaw = R(0, 360), scale = scale, castleSlot = slot, occupant = who,
                });
            }
            bool Dry(float wx, float wz, float margin = 1.2f) => Height(wx, wz) > doc.waterLevel + margin;

            var keep = catalog.items.First(i => i.castle);
            for (int i = 0; i < starts.Count; i++) {
                Add(keep, starts[i].x, starts[i].z, 1, i, i == 0 ? CastleOccupant.Player : CastleOccupant.Bot);
                objects[objects.Count - 1].yaw = 0;
            }

            // forests: a jittered grid, thinner on big maps so the object count stays sane
            float step = 4.5f * Mathf.Max(1, metres / 384f);
            var pine = Item("Pine");
            var oak = Item("Oak");
            var dead = Item("DeadTree");
            for (float z = step / 2; z < metres; z += step)
                for (float x = step / 2; x < metres; x += step) {
                    float wx = x + R(-step * .4f, step * .4f), wz = z + R(-step * .4f, step * .4f);
                    float forest = Forest(wx, wz);
                    bool lone = R(0, 1) < .012f;
                    if (!lone && R(0, 1) > forest) continue;
                    if (!Dry(wx, wz) || Slope(wx, wz) > 26 || FromStarts(wx, wz) < 36) continue;
                    float pick = R(0, 1);
                    Add(pick < .6f ? pine : pick < .9f ? oak : dead, wx, wz, R(.85f, 1.25f));
                }

            // each start: stone and berries a short walk away
            var stone = Item("StoneDeposit");
            var berry = Item("BerryBush");
            foreach (var s in starts) {
                for (int i = 0; i < 2; i++) {
                    for (int tries = 0; tries < 20; tries++) {
                        float a = R(0, Mathf.PI * 2), d = R(28, 40);
                        float wx = s.x + Mathf.Cos(a) * d, wz = s.z + Mathf.Sin(a) * d;
                        if (!Dry(wx, wz, 1.5f) || Slope(wx, wz) > 18) continue;
                        Add(stone, wx, wz);
                        break;
                    }
                }
                float ba = R(0, Mathf.PI * 2);
                for (int i = 0; i < 3; i++) {
                    float wx = s.x + Mathf.Cos(ba) * 24 + R(-3, 3), wz = s.z + Mathf.Sin(ba) * 24 + R(-3, 3);
                    if (Dry(wx, wz)) Add(berry, wx, wz);
                }
            }

            // a wolf den in the deepest forest, far from every start
            var den = Item("WolfDen");
            if (o.forest > .1f && den != null) {
                Vector2 best = default;
                float score = -1;
                for (int i = 0; i < 300; i++) {
                    float wx = R(16, metres - 16), wz = R(16, metres - 16);
                    float sc = Forest(wx, wz) * Mathf.Min(1, FromStarts(wx, wz) / 90);
                    if (sc > score && Dry(wx, wz, 2) && Slope(wx, wz) < 15) {
                        score = sc;
                        best = new Vector2(wx, wz);
                    }
                }
                if (score > .2f) {
                    objects.RemoveAll(ob => !catalog.Find(ob.assetId).castle && Vector2.Distance(new Vector2(ob.position.x, ob.position.z), best) < 9);
                    Add(den, best.x, best.y);
                }
            }

            // rocks on the steeps, bushes along forest edges
            var rocks = catalog.items.Where(i => i.category == "rocks").ToArray();
            var bushes = catalog.items.Where(i => i.category == "bushes").ToArray();
            int rockCount = Mathf.RoundToInt(metres * metres / 6000f * (.3f + o.hills));
            for (int i = 0, tries = 0; i < rockCount && tries < rockCount * 20 && rocks.Length > 0; tries++) {
                float wx = R(4, metres - 4), wz = R(4, metres - 4);
                // outcrops on the steeper ground, or in the woods on gentle maps
                if ((Slope(wx, wz) < 7 && Forest(wx, wz) < .5f) || !Dry(wx, wz) || FromStarts(wx, wz) < 40) continue;
                Add(rocks[rng.Next(rocks.Length)], wx, wz, R(.7f, 1.4f));
                i++;
            }
            int bushCount = Mathf.RoundToInt(metres * metres / 900f * (.2f + o.forest * .5f));
            for (int i = 0, tries = 0; i < bushCount && tries < bushCount * 10 && bushes.Length > 0; tries++) {
                float wx = R(4, metres - 4), wz = R(4, metres - 4), f = Forest(wx, wz);
                if (f < .05f || f > .7f || !Dry(wx, wz) || FromStarts(wx, wz) < 30) continue;
                Add(bushes[rng.Next(bushes.Length)], wx, wz, R(.8f, 1.2f));
                i++;
            }

            doc.objects = objects.Take(11000).ToArray();
            doc.heights = h.Select(v => Mathf.Clamp01(v / 128)).ToArray();
            doc.settings.description = "";
            return doc;
        }
    }
}
