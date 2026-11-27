using System;
using UnityEngine;

namespace KingOrDeath
{
    // Prefab, cost and training time per unit kind and faction (Resources/UnitCatalog.asset). Level scenes spawn
    // units from these prefabs; the tutorial keeps its procedural models.
    [CreateAssetMenu(menuName = "KING OR DEATH/Unit catalog")]
    public class UnitCatalog : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public UnitKind kind;
            public Faction faction = Faction.Player;
            public GameObject prefab;

            [Tooltip("Name id for Loc.Name (name.<title>).")]
            public string title = "Crown swordsman";

            [Tooltip("HUD portrait class icon-<icon>.")]
            public string icon = "unit_swordsman";
            public int wood,
                stone,
                food;
            public float seconds = 12;
        }

        public Entry[] entries = new Entry[0];

        static UnitCatalog loaded;

        public static UnitCatalog I => loaded ? loaded : loaded = Resources.Load<UnitCatalog>("UnitCatalog");

        public Entry Find(UnitKind kind, Faction faction) =>
            Array.Find(entries, e => e.kind == kind && e.faction == faction);
    }
}
