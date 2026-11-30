using UnityEngine;
namespace KingOrDeath.Mapping {
    // Limits the editor eraser to authored objects, never template scenery or game systems.
    public sealed class MapPlacedObject:MonoBehaviour { public string sourceAsset; }
}
