using UnityEngine;

namespace KingOrDeath
{
    // Slowly slides the water texture so rivers read as flowing. Works on an instance of the material, so the
    // asset is never changed by play.
    public class WaterFlow : MonoBehaviour
    {
        public Vector2 speed = new Vector2(.004f, -.012f);
        Material water;

        void Start() => water = GetComponent<Renderer>().material;

        void Update() => water.SetTextureOffset("_BaseMap", speed * Time.time);
    }
}
