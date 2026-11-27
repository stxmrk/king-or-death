using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath
{
    // Terrain trees are wood: paint them with the terrain tools and every one can be felled. A worker sent to a tree
    // gets a stand-in ResourceNode at its trunk; when that runs dry the tree leaves the terrain. Felling edits a
    // runtime copy of the TerrainData, never the asset.
    [DefaultExecutionOrder(-90)]
    public class Forest : MonoBehaviour
    {
        public static Forest I { get; private set; }
        public Terrain terrain;
        public int woodPerTree = 60;

        // Felled trunks, kept for saves.
        [System.NonSerialized]
        public readonly List<Vector3> felled = new List<Vector3>();
        readonly Dictionary<Vector2Int, ResourceNode> stands = new Dictionary<Vector2Int, ResourceNode>();
        TerrainData data;

        void Awake()
        {
            I = this;
            if (!terrain)
                terrain = Terrain.activeTerrain;
            if (!terrain)
                return;
            data = Instantiate(terrain.terrainData);
            terrain.terrainData = data;
            var collider = terrain.GetComponent<TerrainCollider>();
            if (collider)
                collider.terrainData = data;
        }

        void OnDestroy()
        {
            if (I == this)
                I = null;
        }

        Vector3 World(TreeInstance t) => terrain.transform.position + Vector3.Scale(t.position, data.size);

        // Trunk of the tree nearest to p within radius.
        public bool Nearest(Vector3 p, float radius, out Vector3 trunk)
        {
            trunk = default;
            if (!data)
                return false;
            float best = radius * radius;
            bool found = false;
            foreach (var t in data.treeInstances)
            {
                var w = World(t);
                float d = (w.x - p.x) * (w.x - p.x) + (w.z - p.z) * (w.z - p.z);
                if (d < best)
                {
                    best = d;
                    trunk = w;
                    found = true;
                }
            }
            return found;
        }

        // The stand-in node of the tree nearest to p, made on first use.
        public ResourceNode Stand(Vector3 p, float radius)
        {
            if (!Nearest(p, radius, out var trunk))
                return null;
            var cell = NavGrid.CellAt(trunk);
            if (stands.TryGetValue(cell, out var node) && node)
                return node;
            var go = new GameObject("Tree");
            go.transform.SetParent(transform, true);
            go.transform.position = trunk;
            node = go.AddComponent<ResourceNode>();
            node.resource = ResourceKind.Wood;
            node.remaining = woodPerTree;
            node.tree = true;
            stands[cell] = node;
            return node;
        }

        // Takes the tree at p off the terrain and frees its cell.
        public void Fell(Vector3 p)
        {
            if (!data)
                return;
            var trees = new List<TreeInstance>(data.treeInstances);
            int index = trees.FindIndex(t => (World(t) - p).sqrMagnitude < .25f);
            if (index < 0)
                return;
            trees.RemoveAt(index);
            data.SetTreeInstances(trees.ToArray(), false);
            terrain.Flush();
            felled.Add(new Vector3(p.x, 0, p.z));
            stands.Remove(NavGrid.CellAt(p));
            if (NavGrid.I)
                NavGrid.I.Rebuild();
        }
    }
}
