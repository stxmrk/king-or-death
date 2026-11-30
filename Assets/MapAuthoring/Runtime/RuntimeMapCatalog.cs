using System;
using UnityEngine;

namespace KingOrDeath.Mapping {
    public sealed class RuntimeMapCatalog : ScriptableObject {
        [Serializable] public sealed class Item {
            public string id, title, category;
            public GameObject prefab;
            public Texture2D thumbnail;
            public Vector2 footprint;
            public bool building, castle;
        }
        public Item[] items;
        public TerrainLayer[] layers;
        public Material terrainMaterial;
        public Item Find(string id) => Array.Find(items, item => item.id == id);
    }
}
