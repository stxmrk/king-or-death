using System.Collections.Generic;
using UnityEngine;

namespace StrategyMapEnv
{
    /// Повесь на любой объект сцены (например, на камеру). Каждый кадр передаёт шейдерам кустов до 8 ближайших к камере «толкателей» (юниты).
    [DefaultExecutionOrder(100)]
    public class VegetationPush : MonoBehaviour
    {
        public Camera cam;
        static readonly Vector4[] data = new Vector4[8];
        static readonly float[] dist = new float[8];

        void LateUpdate()
        {
            if (cam == null) cam = Camera.main;
            Vector3 c = cam != null ? cam.transform.position : Vector3.zero;
            int n = 0;
            var list = VegetationPusher.All;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i]; if (p == null) continue;
                Vector3 pos = p.transform.position; float d = (pos - c).sqrMagnitude;
                int slot = -1;
                if (n < 8) slot = n++;
                else { int worst = 0; for (int k = 1; k < 8; k++) if (dist[k] > dist[worst]) worst = k; if (d < dist[worst]) slot = worst; }
                if (slot >= 0) { data[slot] = new Vector4(pos.x, pos.y, pos.z, p.radius); dist[slot] = d; }
            }
            for (int k = n; k < 8; k++) data[k] = Vector4.zero;
            Shader.SetGlobalVectorArray("_VegPush", data);
            Shader.SetGlobalFloat("_VegPushCount", n);
        }
    }

    /// Повесь на юнитов/животных: кусты рядом будут раздвигаться.
    public class VegetationPusher : MonoBehaviour
    {
        public static readonly List<VegetationPusher> All = new List<VegetationPusher>();
        public float radius = 1.6f;
        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }
    }
}
