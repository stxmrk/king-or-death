using UnityEngine;

namespace StrategyEnv
{
    /// <summary>Игровая зона карты: за её границей — тёмная кайма (EdgeFade), строить и ходить нельзя.</summary>
    public class MapBounds : MonoBehaviour
    {
        public Vector2 worldMin = Vector2.zero;
        public Vector2 worldMax = new Vector2(512f, 512f);
        [Tooltip("Отступ внутрь от края карты, где уже нельзя строить, м")]
        public float buildMargin = 56f;
        [Tooltip("Отступ для камеры, м")]
        public float cameraMargin = 20f;

        public bool InsideBuildable(float x, float z)
        {
            return x > worldMin.x + buildMargin && x < worldMax.x - buildMargin &&
                   z > worldMin.y + buildMargin && z < worldMax.y - buildMargin;
        }

        public Vector3 ClampCamera(Vector3 p)
        {
            p.x = Mathf.Clamp(p.x, worldMin.x + cameraMargin, worldMax.x - cameraMargin);
            p.z = Mathf.Clamp(p.z, worldMin.y + cameraMargin, worldMax.y - cameraMargin);
            return p;
        }
    }
}
