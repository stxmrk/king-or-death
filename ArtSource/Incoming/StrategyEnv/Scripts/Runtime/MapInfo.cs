using System;

namespace StrategyEnv
{
    // Структуры для JsonUtility (Map01_info.json). Вложенные массивы JsonUtility не умеет, поэтому точки лежат плоскими списками x,z,x,z...
    [Serializable] public class RockEntry { public string p; public float x, z, y, r, s, sink; }
    [Serializable] public class RiverData { public float[] points; public float[] level; public float[] halfWidth; }
    [Serializable] public class LakeData { public float[] center; public float radius; public float level; }
    [Serializable] public class SpotEntry { public string name; public float x, z; }
    [Serializable] public class LayerEntry { public string name; public float tile; }
    [Serializable] public class EdgeFadeData { public float startFraction; public float[] color; }

    [Serializable]
    public class MapInfo
    {
        public string name;
        public float worldSize;
        public int heightRes;
        public float heightMax;
        public int alphaRes;
        public int waterRes;
        public LayerEntry[] layers;
        public RiverData river;
        public LakeData lake;
        public SpotEntry[] spots;
        public SpotEntry[] spawns;
        public float[] treeClusters;   // x, z, radius, x, z, radius ...
        public EdgeFadeData edgeFade;
        public RockEntry[] rocks;
    }
}
