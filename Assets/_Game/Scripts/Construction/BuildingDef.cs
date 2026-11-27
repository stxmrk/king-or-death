using UnityEngine;

namespace KingOrDeath
{
    // One kind of building, edited as an asset: what it costs, how long it takes, what it gives.
    // Loc keys: bld.<id> (name), bld.<id>.desc (tooltip). Save files refer to it by id.
    [CreateAssetMenu(menuName = "KING OR DEATH/Building")]
    public class BuildingDef : ScriptableObject
    {
        public string id = "house";

        [Tooltip("HUD icon class icon-<icon> (Shell.uss).")]
        public string icon = "bld_house";
        public KeyCode hotkey = KeyCode.Z;
        public GameObject prefab;
        public Vector2 footprint = new Vector2(6, 6);
        public int wood,
            stone,
            food;
        public float buildSeconds = 20;
        public float health = 600;

        [Header("Gives")]
        [Tooltip("Population room.")]
        public int housing;

        [Tooltip("Becomes a drop-off store; its radius is where you may build. 0: not a store.")]
        public float territory;

        [Tooltip("A store that takes only this resource (lumber camp, quarry). Off: takes everything.")]
        public bool onlyOne;
        public ResourceKind accepts;

        [Tooltip("Passive income into the town stock while finished.")]
        public int produceAmount;
        public ResourceKind produces = ResourceKind.Food;
        public float produceSeconds = 20;

        [Tooltip("Units it trains, in card order.")]
        public UnitKind[] trains = new UnitKind[0];

        [Header("Defends")]
        [Tooltip("Shoots the nearest enemy in range. 0: does not shoot.")]
        public float range;
        public float damage = 10,
            interval = 1.5f;

        public bool Shoots => range > 0;
    }
}
