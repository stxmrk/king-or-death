using System;
using UnityEngine;
namespace KingOrDeath.Mapping {
    public sealed class VegetationCatalog:ScriptableObject {
        public RockOverlayCatalog.Placement[] placements=Array.Empty<RockOverlayCatalog.Placement>();
    }
}
