using UnityEngine;

namespace StrategyEnv
{
    /// <summary>Двигает карту нормалей воды — дешёвое «течение». Для реки вдоль V, для озера — медленный дрейф.</summary>
    public class WaterScroller : MonoBehaviour
    {
        public Vector2 speed = new Vector2(0.01f, 0.06f);
        Material mat;
        Vector2 offset;

        void Start()
        {
            var r = GetComponent<Renderer>();
            if (r != null) mat = r.material;
        }

        void Update()
        {
            if (mat == null) return;
            offset += speed * Time.deltaTime;
            mat.SetTextureOffset("_BumpMap", offset);
        }
    }
}
