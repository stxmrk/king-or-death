using System;
using UnityEngine;
namespace KingOrDeath.Mapping {
    public sealed class RockOverlayCatalog:ScriptableObject {
        [Serializable] public class Placement { public string scene;public GameObject prefab;public Vector3 position;public float yaw,scale=1; }
        public Placement[] placements=Array.Empty<Placement>();
    }
}
