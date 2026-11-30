using System;
using UnityEngine;

namespace KingOrDeath.Mapping {
    public sealed class RuntimeMapCatalog : ScriptableObject {
        [Serializable] public sealed class Item {
            public string id, title;
            [Tooltip("castle, buildings, trees, resources, props, bushes or rocks (MapEditorText names them).")]
            public string category;
            [Tooltip("Inert visual the editor places: no game scripts.")]
            public GameObject prefab;
            [Tooltip("The game prefab a match places; trees become terrain trees (Forest) instead.")]
            public GameObject source;
            public Texture2D thumbnail;
            public Vector2 footprint;
            public bool building, castle, tree;
        }
        public Item[] items;
        public TerrainLayer[] layers;
        [Tooltip("New maps start with the first N layers: the game's hand-painted set.")]
        public int starterLayers = 9;
        public Material terrainMaterial;
        [Tooltip("A bot's start in a match: the Ashen hall, run by a war camp.")]
        public GameObject enemyCastle;
        [Tooltip("The game's water material, for the editor preview.")]
        public Material water;
        public Item Find(string id) => Array.Find(items, item => item.id == id);
    }
}
